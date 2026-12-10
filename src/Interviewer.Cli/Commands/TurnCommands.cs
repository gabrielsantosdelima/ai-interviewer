using Interviewer.Core;
using Interviewer.Core.Budget;
using Interviewer.Core.Reports;
using Interviewer.Core.Sessions;

namespace Interviewer.Cli.Commands;

public static class TurnCommands
{
    private static readonly OptionSpec Json = new("json", "machine-readable output");

    private static readonly string[] Kinds = [.. Enum.GetValues<TurnKind>().Select(WireNames.Of)];

    private static readonly string[] Phases = [.. Enum.GetValues<TurnPhase>().Select(WireNames.Of)];

    public static IEnumerable<CommandSpec> Specs =>
    [
        new CommandSpec(
            "turn ask",
            "Record a question before showing it (text from file or '-' for stdin).",
            [new PositionalSpec("id"), new PositionalSpec("file")],
            [
                new OptionSpec("phase", "pitch or interview", "pitch|interview", Required: true, Choices: Phases),
                new OptionSpec("kind", "interview question kind", "kind", Choices: Kinds),
                new OptionSpec("topic", "plan topic id (interview)", "topicId"),
                new OptionSpec("difficulty", "1-5 (interview)", "n"),
                new OptionSpec("follow-up-of", "question being followed up (kind follow_up)", "qid"),
                Json,
            ],
            Ask),
        new CommandSpec(
            "turn answer",
            "Record the candidate's answer verbatim (file or '-' for stdin), or skip the question.",
            [new PositionalSpec("id"), new PositionalSpec("turnId"), new PositionalSpec("file", Required: false)],
            [new OptionSpec("skip", "skip the question (score 0); no answer text allowed"), Json],
            Answer),
        new CommandSpec(
            "budget",
            "Time and question budget with pace and verdict (exit 3 means stop: go to feedback).",
            [new PositionalSpec("id")],
            [Json],
            Budget),
        new CommandSpec(
            "transcript",
            "Print the questions and answers as markdown (or --json).",
            [new PositionalSpec("id")],
            [new OptionSpec("phase", "only this phase", "pitch|interview", Choices: Phases), Json],
            Transcript),
    ];

    private static TurnPhase ParsePhase(string value) =>
        Enum.GetValues<TurnPhase>().First(p => WireNames.Of(p) == value);

    internal static int Ask(ParsedArgs a, CliContext c)
    {
        var service = SessionCommands.Service(a, c);
        var kind = a.Option("kind") is { } k ? Enum.GetValues<TurnKind>().First(x => WireNames.Of(x) == k) : (TurnKind?)null;
        var difficulty = a.IntOption("difficulty", 1, 5);
        var (text, _) = InputReader.Read(a.Positional(1), c);
        var result = service.Ask(
            a.Positional(0),
            new AskRequest(ParsePhase(a.Option("phase")!), text, kind, a.Option("topic"), difficulty, a.Option("follow-up-of")));

        var o = new Output(c);
        if (a.Flag("json"))
        {
            o.Json(new AskReport(result.Turn.Id, result.Turn.Phase, result.Number, result.Max));
        }
        else if (result.Turn.Phase == TurnPhase.Pitch)
        {
            o.Ok($"Asked {result.Turn.Id}");
        }
        else
        {
            o.Ok($"Asked {result.Turn.Id} ({result.Number} of {result.Max})");
        }

        return ExitCodes.Ok;
    }

    internal static int Answer(ParsedArgs a, CliContext c)
    {
        var service = SessionCommands.Service(a, c);
        var skip = a.Flag("skip");
        var source = a.PositionalOrNull(2);
        if (skip && source is not null)
        {
            throw new UsageException("--skip and an answer source are mutually exclusive: pass the text (file or '-') or --skip, not both");
        }

        if (!skip && source is null)
        {
            throw new UsageException("missing answer: pass a file or '-' for stdin, or use --skip");
        }

        var text = source is null ? null : InputReader.Read(source, c).Text;
        var result = service.Answer(a.Positional(0), a.Positional(1), text, skip);

        // The answer is already stored; the budget (and so the exit code) reflects the state after it.
        var budget = result.Turn.Phase == TurnPhase.Interview ? service.Budget(result.Session.Id) : null;
        var o = new Output(c);
        if (a.Flag("json"))
        {
            o.Json(new AnswerReport(result.Turn.Id, result.Turn.Skipped, result.Words, result.Seconds, budget));
        }
        else
        {
            var detail = result.Turn.Skipped ? "skipped" : $"{result.Words} words";
            o.Ok($"Recorded {result.Turn.Id} ({detail}, {result.Seconds}s)");
            if (budget is not null)
            {
                WriteBudgetBlock(o, budget);
            }
        }

        return budget?.Verdict == BudgetVerdict.Stop ? ExitCodes.Review : ExitCodes.Ok;
    }

    internal static int Budget(ParsedArgs a, CliContext c)
    {
        var service = SessionCommands.Service(a, c);
        var status = service.Budget(a.Positional(0));
        var o = new Output(c);
        if (a.Flag("json"))
        {
            o.Json(status);
        }
        else
        {
            WriteBudgetBlock(o, status);
        }

        return status.Verdict == BudgetVerdict.Stop ? ExitCodes.Review : ExitCodes.Ok;
    }

    /// <summary>The text block of spec 6.4 (also used by `turn answer` and `session show`).</summary>
    internal static void WriteBudgetBlock(Output o, BudgetStatus s)
    {
        o.Line(
            $"elapsed {Clock(s.ElapsedSeconds)} / target {Clock(s.TotalSeconds)} ({Clock(s.ReserveSeconds)} reserved for feedback)"
            + $" · remaining {Clock(Math.Max(0, s.RemainingSeconds))} · over target {Clock(s.OverTargetSeconds)}");
        o.Line(
            $"questions {s.QuestionsAsked} asked (min {s.MinQuestions}, max {s.MaxQuestions}) · avg {s.AvgSecondsPerQuestion}s"
            + $" · fit {s.QuestionsThatFit} more → projected {s.ProjectedTotal}");
        var line = $"verdict: {WireNames.Of(s.Verdict)} · pace: {WireNames.Of(s.Pace)}";
        if (s.Verdict == BudgetVerdict.Stop)
        {
            o.Warn(line);
            o.Warn("stop: go to feedback (`workflows/feedback.md`); no more questions");
        }
        else
        {
            o.Line(line);
        }

        o.Line($"uncovered: {(s.UncoveredTopics.Count == 0 ? "none" : string.Join(", ", s.UncoveredTopics))}");
        o.Line($"kinds: {(s.KindCounts.Count == 0 ? "none" : string.Join(", ", s.KindCounts.Select(k => $"{k.Key} {k.Value}")))}");
    }

    /// <summary>m:ss, with minutes unbounded (90 minutes is 90:00).</summary>
    private static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

    internal static int Transcript(ParsedArgs a, CliContext c)
    {
        var service = SessionCommands.Service(a, c);
        var session = service.Get(a.Positional(0));
        var phase = a.Option("phase") is { } p ? ParsePhase(p) : (TurnPhase?)null;
        var turns = TranscriptRenderer.Select(service.Store.LoadTranscript(session.Id), phase);
        var o = new Output(c);
        if (a.Flag("json"))
        {
            o.Json(turns);
        }
        else
        {
            c.Out.Write(TranscriptRenderer.Render(session, turns, phase));
        }

        return ExitCodes.Ok;
    }
}
