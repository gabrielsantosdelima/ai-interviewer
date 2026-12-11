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
    TimeProvider clock)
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
        IReadOnlyList<string>? issueLines = null;
        for (var round = 0; round <= MaxExtraRounds; round++)
        {
            job.Status(round == 0 ? "evaluating" : "retrying", round == 0 ? "The evaluator is scoring the answers" : $"Fixing the evaluation ({round} of {MaxExtraRounds})");
            await runner.RunAsync(id, phase, issueLines, cancellationToken);

            job.Status("validating", "Checking every quote and score");
            var draftPath = evaluations.Store.FilePath(id, DraftFileName(phase));
            if (!File.Exists(draftPath))
            {
                issueLines = [$"draft: the evaluator did not write me/sessions/{id}/{DraftFileName(phase)}"];
                continue;
            }

            SubmitResult result;
            using (await locks.AcquireAsync(id, cancellationToken))
            {
                result = evaluations.Submit(id, phase, await File.ReadAllTextAsync(draftPath, cancellationToken), dryRun: false, force: false);
                if (result.Ok)
                {
                    job.Status("reporting", "Writing the report");
                    reports.Generate(id);
                    if (phase == TurnPhase.Interview)
                    {
                        WriteHistory();
                    }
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

    /// <summary>What `interviewer history` writes: me/HISTORY.md in the configured language.</summary>
    private void WriteHistory()
    {
        var language = File.Exists(paths.ConfigFile) ? ConfigLoader.Load(paths).Language : "en";
        var markdown = HistoryService.Render(history.Build(), language, clock.LocalTimeZone);
        AtomicFile.WriteAllText(paths.HistoryFile, markdown);
    }
}
