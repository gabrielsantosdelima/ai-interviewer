using System.Globalization;
using Interviewer.Core;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Reports;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;

namespace Interviewer.Cli.Commands;

public static class EvalCommands
{
    private static readonly string[] Phases = [.. Enum.GetValues<TurnPhase>().Select(WireNames.Of)];

    public static IEnumerable<CommandSpec> Specs =>
    [
        new CommandSpec(
            "eval submit",
            "Validate an evaluation draft (file or '-' for stdin), compute the score and save it. Exit 4 lists every issue.",
            [new PositionalSpec("id"), new PositionalSpec("file")],
            [
                new OptionSpec("phase", "the phase evaluated", "pitch|interview", Required: true, Choices: Phases),
                new OptionSpec("dry-run", "validate and score only; nothing is saved"),
                new OptionSpec("force", "replace an existing evaluation"),
                new OptionSpec("json", "machine-readable output"),
            ],
            Submit),
        new CommandSpec(
            "report",
            "Write me/sessions/<id>/report.md from the saved evaluations (exit 4 until one exists).",
            [new PositionalSpec("id")],
            [new OptionSpec("print", "print the report instead of its path")],
            Report),
        new CommandSpec(
            "history",
            "Write me/HISTORY.md: scores of every attempt and their trend.",
            [],
            [new OptionSpec("print", "print the markdown instead of the path"), new OptionSpec("json", "the entries as JSON")],
            History),
    ];

    internal static int Report(ParsedArgs a, CliContext c)
    {
        var id = a.Positional(0);
        var service = new ReportService(WorkspaceCommands.Paths(a, c), c.Clock);
        service.ReportPath(id); // A malformed id is a usage error (exit 2).
        var result = service.Generate(id);
        if (a.Flag("print"))
        {
            c.Out.Write(result.Content);
        }
        else
        {
            new Output(c).Ok(result.Path);
        }

        return ExitCodes.Ok;
    }

    internal static int History(ParsedArgs a, CliContext c)
    {
        var paths = WorkspaceCommands.Paths(a, c);
        var language = File.Exists(paths.ConfigFile) ? ConfigLoader.Load(paths).Language : "en";
        var unreadable = new List<string>();
        var data = new HistoryService(paths).Build(unreadable);
        foreach (var problem in unreadable)
        {
            c.Err.WriteLine($"warning: skipped unreadable session: {problem}");
        }

        var markdown = HistoryService.Render(data, language, c.Clock.LocalTimeZone);
        Interviewer.Core.Json.AtomicFile.WriteAllText(paths.HistoryFile, markdown);
        var o = new Output(c);
        if (a.Flag("json"))
        {
            o.Json(data.Entries);
        }
        else if (a.Flag("print"))
        {
            c.Out.Write(markdown);
        }
        else
        {
            o.Ok(paths.HistoryFile);
        }

        return ExitCodes.Ok;
    }

    internal static int Submit(ParsedArgs a, CliContext c)
    {
        var id = a.Positional(0);
        var phase = Enum.GetValues<TurnPhase>().First(p => WireNames.Of(p) == a.Option("phase"));
        var service = new EvaluationService(WorkspaceCommands.Paths(a, c), c.Clock);
        service.Store.Dir(id); // A malformed id is a usage error (exit 2) before the draft is read.
        var (json, _) = InputReader.Read(a.Positional(1), c);
        var result = service.Submit(id, phase, json, a.Flag("dry-run"), a.Flag("force"));
        var o = new Output(c);

        if (a.Flag("json"))
        {
            o.Json(new EvalSubmitReport(
                id,
                phase,
                result.Ok,
                result.DryRun,
                result.Score?.Total,
                result.Score?.Criteria ?? [],
                result.Issues,
                result.Ok ? result.Session.Scores : null,
                result.Ok ? result.Session.Phase : null));
            return result.Ok ? ExitCodes.Ok : ExitCodes.Blocked;
        }

        if (!result.Ok)
        {
            throw new BlockedException(
                $"evaluation rejected: {result.Issues.Count} issue(s); fix them and submit again (format: `interviewer schema evaluation`)",
                [.. result.Issues.Select(i => i.ToString())]);
        }

        var score = result.Score!;
        o.Ok($"{(phase == TurnPhase.Pitch ? "Pitch" : "Interview")}: {score.Total}/100");
        foreach (var p in score.Criteria)
        {
            o.Line($"  {p.Id,-22} {p.Score,2}/10 × {p.Weight,3} = {p.Points.ToString("0.0", CultureInfo.InvariantCulture),5} pts");
        }

        var scores = result.Session.Scores;
        if (scores.Combined is { } combined)
        {
            var w = result.Session.ScoreWeights;
            o.Line($"Overall: {combined}/100 (pitch {scores.Pitch} × {w.Pitch}% + interview {scores.Interview} × {w.Interview}%)");
        }

        if (result.DryRun)
        {
            o.Warn("dry run: nothing saved");
            return ExitCodes.Ok;
        }

        o.Line($"Saved {service.Store.FilePath(id, SessionStore.EvaluationFileName(phase))}");
        o.Line($"Session phase: {WireNames.Of(result.Session.Phase)}");
        o.Line(result.Session.Phase == SessionPhase.AwaitingJd
            ? $"Next: report {id}, then the job description (session jd {id} <file|->)"
            : $"Next: report {id}");
        return ExitCodes.Ok;
    }
}
