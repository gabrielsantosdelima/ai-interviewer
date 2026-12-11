using System.Security.Cryptography;
using Interviewer.Core;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Json;
using Interviewer.Core.Reports;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Interviewer.Web.Dtos;
using Interviewer.Web.Errors;
using Interviewer.Web.Jobs;
using Interviewer.Web.Sessions;

namespace Interviewer.Web.Judgment;

/// <summary>
/// The host's evaluation loop (workflows/feedback.md steps 2-4): the evaluator writes a draft, the host submits it through
/// the Core, issues re-launch the evaluator with the issue lines verbatim (at most <see cref="MaxExtraRounds"/> extra
/// rounds), then the report (and, for the interview, HISTORY.md) is written. Scores come only from the Core.
/// </summary>
public sealed class EvaluationPipeline(
    WorkspacePaths paths,
    EvaluationService evaluations,
    ReportService reports,
    HistoryService history,
    IEvaluatorRunner runner,
    IInterviewerAgent interviewer,
    SessionLocks locks,
    TimeProvider clock,
    ILogger<EvaluationPipeline> logger)
{
    public const int MaxExtraRounds = 2;

    public static string DraftFileName(TurnPhase phase) => $"evaluation.{WireNames.Of(phase)}.draft.json";

    /// <summary>
    /// The Core's phase guards (open turn, wrong phase, already evaluated) before a job is created: a dry run of an empty
    /// draft throws them as 409 and otherwise only returns validation issues, which are ignored here.
    /// </summary>
    public void Check(string id, TurnPhase phase) => evaluations.Submit(id, phase, "{}", dryRun: true, force: false);

    public async Task RunAsync(Job job, string id, TurnPhase phase, CancellationToken cancellationToken)
    {
        var draftPath = evaluations.Store.FilePath(id, DraftFileName(phase));

        // A draft left by an earlier run must never be submitted as this run's work.
        File.Delete(draftPath);
        IReadOnlyList<string>? issueLines = null;
        for (var round = 0; round <= MaxExtraRounds; round++)
        {
            job.Status(round == 0 ? "evaluating" : "retrying", round == 0 ? "The evaluator is scoring the answers" : $"Fixing the evaluation ({round} of {MaxExtraRounds})");

            // A re-launch fixes the existing draft in place (the agent's contract), so it is kept, but its hash is taken:
            // an untouched draft is not submitted again.
            var draftBefore = Hash(draftPath);
            var before = SessionFiles(id, phase);
            await runner.RunAsync(id, phase, issueLines, cancellationToken);
            if (!SessionFiles(id, phase).SequenceEqual(before))
            {
                throw ApiException.JudgmentFailed(
                    $"the evaluator changed files of session {id} other than its draft; nothing was submitted. Check the session with `dotnet interviewer session show {id}` before retrying");
            }

            job.Status("validating", "Checking every quote and score");
            if (!File.Exists(draftPath))
            {
                issueLines = [$"draft: the evaluator did not write me/sessions/{id}/{DraftFileName(phase)}"];
                continue;
            }

            if (draftBefore is not null && Hash(draftPath) == draftBefore)
            {
                issueLines = [$"draft: me/sessions/{id}/{DraftFileName(phase)} was not changed; fix the issues listed", .. issueLines ?? []];
                continue;
            }

            SubmitResult result;
            using (await locks.AcquireAsync(id, cancellationToken))
            {
                result = evaluations.Submit(id, phase, await File.ReadAllTextAsync(draftPath, cancellationToken), dryRun: false, force: false);
                if (result.Ok)
                {
                    job.Status("reporting", "Writing the report");
                    WriteReport(id, phase);
                }
            }

            if (result.Ok)
            {
                if (phase == TurnPhase.Interview)
                {
                    await interviewer.EndAsync(id);
                }

                var scores = result.Session.Scores;
                job.Emit("result", new ResultEvent(WireNames.Of(phase), phase == TurnPhase.Pitch ? scores.Pitch : scores.Interview, scores.Combined));
                return;
            }

            issueLines = [.. result.Issues.Select(i => i.ToString())];
        }

        throw ApiException.JudgmentFailed(
            $"the {WireNames.Of(phase)} evaluation still has issues after {MaxExtraRounds} extra rounds; the session stays in its phase",
            ProblemMapper.ToIssues(issueLines ?? []));
    }

    /// <summary>
    /// Name and SHA-256 of every file of the session folder except this phase's draft: the evaluator may only write its
    /// draft. Saving is the host's job (a missing --dry-run, an edited transcript or session would show up here).
    /// </summary>
    internal IReadOnlyList<(string Name, string? Hash)> SessionFiles(string id, TurnPhase phase)
    {
        var dir = evaluations.Store.Dir(id);
        return Directory.Exists(dir)
            ? [.. Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Where(f => !string.Equals(Path.GetFileName(f), DraftFileName(phase), StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
                .Select(f => (Path.GetRelativePath(dir, f), Hash(f)))]
            : [];
    }

    private static string? Hash(string path) =>
        File.Exists(path) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) : null;

    /// <summary>The evaluation is saved at this point: a failing report or history is logged, never a failed job.</summary>
    private void WriteReport(string id, TurnPhase phase)
    {
        try
        {
            reports.Generate(id);
            if (phase == TurnPhase.Interview)
            {
                WriteHistory();
            }
        }
        catch (Exception ex) when (ex is InterviewerException or IOException or UnauthorizedAccessException)
        {
            logger.LogError("Report or history of session {Session} could not be written ({Type}); the evaluation is saved", id, ex.GetType().Name);
        }
    }

    /// <summary>What `interviewer history` writes: me/HISTORY.md in the configured language.</summary>
    private void WriteHistory()
    {
        var language = File.Exists(paths.ConfigFile) ? ConfigLoader.Load(paths).Language : "en";
        var markdown = HistoryService.Render(history.Build(), language, clock.LocalTimeZone);
        AtomicFile.WriteAllText(paths.HistoryFile, markdown);
    }
}
