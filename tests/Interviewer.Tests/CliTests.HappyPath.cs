using System.Text.Json;
using System.Text.Json.Nodes;
using Interviewer.Core;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

/// <summary>End-to-end happy-path flows through App.Run with a FakeClock (spec 9: init to history).</summary>
public partial class CliTests
{
    private const string SessionId = "20261209-1430-acme";

    private sealed class Flow : IDisposable
    {
        public Flow(int? minQuestions = null, int? maxQuestions = null)
        {
            Ws = new TempWorkspace(init: false);
            Clock = new FakeClock();
            Assert.Equal(ExitCodes.Ok, Run(null, "init").Exit);
            if (minQuestions is { } min && maxQuestions is { } max)
            {
                File.WriteAllText(
                    Ws.Paths.ConfigFile,
                    $$"""{ "schemaVersion": 1, "language": "en", "budget": { "minQuestions": {{min}}, "maxQuestions": {{max}} } }""");
            }

            var cv = Path.Combine(Ws.Root, "cv.md");
            File.WriteAllText(cv, Fixtures.CvText);
            Assert.Equal(ExitCodes.Ok, Run(null, "cv", "import", cv).Exit);
        }

        public TempWorkspace Ws { get; }

        public FakeClock Clock { get; }

        public string SessionPath(string file) => Path.Combine(Ws.Paths.SessionsDir, SessionId, file);

        public CliResult Run(string? stdin, params string[] args) => CliRunner.Run(Ws.Home, Clock, stdin, args);

        public void Dispose() => Ws.Dispose();

        /// <summary>session new, pitch ask/answer, dry-run and real pitch evaluation, jd and plan.</summary>
        public void PitchAndPlan()
        {
            var created = Run(null, "session", "new", "--label", "acme");
            Assert.Equal(ExitCodes.Ok, created.Exit);
            Assert.Contains(SessionId, created.Out, StringComparison.Ordinal);

            Assert.Equal(ExitCodes.Ok, Run(SessionKit.PitchQuestion, "turn", "ask", SessionId, "--phase", "pitch", "-").Exit);
            Assert.Equal(ExitCodes.Ok, Run(SessionKit.PitchAnswer, "turn", "answer", SessionId, "p1", "-").Exit);

            var draft = EvalFixtures.Pitch(SessionId).ToJsonString();
            var dry = Run(draft, "eval", "submit", SessionId, "-", "--phase", "pitch", "--dry-run", "--json");
            Assert.Equal(ExitCodes.Ok, dry.Exit);
            Assert.Equal(70, Parse(dry.Out).GetProperty("total").GetInt32());
            Assert.False(File.Exists(SessionPath("evaluation.pitch.json")));

            var real = Run(draft, "eval", "submit", SessionId, "-", "--phase", "pitch");
            Assert.Equal(ExitCodes.Ok, real.Exit);
            Assert.Contains("Pitch: 70/100", real.Out, StringComparison.Ordinal);
            Assert.True(File.Exists(SessionPath("evaluation.pitch.json")));

            var pitchReport = Run(null, "report", SessionId);
            Assert.Equal(ExitCodes.Ok, pitchReport.Exit);
            var pitchOnly = File.ReadAllText(SessionPath("report.md"));
            Assert.Contains("## Pitch — 70/100", pitchOnly, StringComparison.Ordinal);
            Assert.DoesNotContain("## Technical interview", pitchOnly, StringComparison.Ordinal);
            Assert.DoesNotContain("## Overall", pitchOnly, StringComparison.Ordinal);

            Assert.Equal(ExitCodes.Ok, Run(Fixtures.JdText, "session", "jd", SessionId, "-").Exit);
            Assert.Equal(ExitCodes.Ok, Run(Fixtures.PlanJson(), "plan", "set", SessionId, "-").Exit);
        }

        /// <summary>Asks question <paramref name="n"/> and, after <paramref name="thinkSeconds"/>, answers it. Returns the answer result.</summary>
        public CliResult AskAndAnswer(int n, int thinkSeconds, bool skip = false, params string[] extra)
        {
            var id = $"q{n}";
            var topic = (n % 3) switch { 1 => "kafka", 2 => "k8s", _ => "sql" };
            var ask = Run($"Question number {n} about {topic}?", "turn", "ask", SessionId, "--phase", "interview", "--kind", n == 3 ? "trap" : "concept", "--topic", topic, "--difficulty", "2", "-");
            Assert.Equal(ExitCodes.Ok, ask.Exit);
            Clock.Advance(TimeSpan.FromSeconds(thinkSeconds));
            return Answer(id, n, skip, extra);
        }

        public CliResult Answer(string id, int n, bool skip, params string[] extra)
        {
            string[] args = skip
                ? ["turn", "answer", SessionId, id, "--skip", .. extra]
                : ["turn", "answer", SessionId, id, "-", .. extra];
            var text = n switch
            {
                1 => EvalFixtures.Q1Answer,
                3 => EvalFixtures.Q3Answer,
                _ => $"My answer to question {n} is a short but concrete one, with details.",
            };
            return Run(skip ? null : text, args);
        }

        /// <summary>An interview evaluation draft with one perQuestion item per asked question (q2 skipped scores 0).</summary>
        public string InterviewDraft(int questions)
        {
            var draft = EvalFixtures.Interview(SessionId);
            var perQuestion = new JsonArray();
            for (var n = 1; n <= questions; n++)
            {
                perQuestion.Add(EvalFixtures.Question($"q{n}", n == 2 ? 0 : 6));
            }

            draft["perQuestion"] = perQuestion;
            return draft.ToJsonString();
        }
    }

    private static JsonElement Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    [Fact]
    public void Happy_path_with_default_budget_runs_20_plus_questions_to_a_time_stop()
    {
        using var flow = new Flow();
        flow.PitchAndPlan();

        for (var n = 1; n <= 20; n++)
        {
            var answered = flow.AskAndAnswer(n, thinkSeconds: 40, skip: n == 2);
            Assert.Equal(ExitCodes.Ok, answered.Exit);
        }

        // The 21st answer lands 15 minutes after the target: time is up and the minimum was reached, so stop.
        flow.Run("Question number 21 about kafka?", "turn", "ask", SessionId, "--phase", "interview", "--kind", "concept", "--topic", "kafka", "--difficulty", "2", "-");
        flow.Clock.Advance(TimeSpan.FromMinutes(15));
        var stop = flow.Answer("q21", 21, skip: false);
        Assert.Equal(ExitCodes.Review, stop.Exit);
        Assert.Contains("verdict: stop", stop.Out, StringComparison.Ordinal);

        var budget = flow.Run(null, "budget", SessionId, "--json");
        Assert.Equal(ExitCodes.Review, budget.Exit);
        Assert.Equal(21, Parse(budget.Out).GetProperty("questionsAsked").GetInt32());

        var late = flow.Run("One more?", "turn", "ask", SessionId, "--phase", "interview", "--kind", "concept", "--topic", "kafka", "--difficulty", "2", "-");
        Assert.Equal(ExitCodes.Blocked, late.Exit);

        var interview = flow.Run(flow.InterviewDraft(21), "eval", "submit", SessionId, "-", "--phase", "interview");
        Assert.Equal(ExitCodes.Ok, interview.Exit);
        Assert.Contains("Interview: 60/100", interview.Out, StringComparison.Ordinal);
        Assert.Contains("Overall: 62/100", interview.Out, StringComparison.Ordinal);

        var session = Parse(File.ReadAllText(flow.SessionPath("session.json")));
        Assert.Equal("done", session.GetProperty("phase").GetString());
        Assert.Equal(70, session.GetProperty("scores").GetProperty("pitch").GetInt32());
        Assert.Equal(60, session.GetProperty("scores").GetProperty("interview").GetInt32());
        Assert.Equal(62, session.GetProperty("scores").GetProperty("combined").GetInt32());

        var report = flow.Run(null, "report", SessionId);
        Assert.Equal(ExitCodes.Ok, report.Exit);
        Assert.Contains("report.md", report.Out, StringComparison.Ordinal);
        var markdown = File.ReadAllText(flow.SessionPath("report.md"));
        Assert.StartsWith($"# Attempt {SessionId} — acme", markdown, StringComparison.Ordinal);
        Assert.Contains("## Overall — 62/100", markdown, StringComparison.Ordinal);
        Assert.Contains("pitch 70 × 20% + interview 60 × 80%", markdown, StringComparison.Ordinal);
        Assert.Contains("active 28:20 / target 30:00 · +1:20 over target · questions 21 (20–30)", markdown, StringComparison.Ordinal);
        Assert.Contains("First attempt", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("below minimum", markdown, StringComparison.Ordinal);

        var printed = flow.Run(null, "report", SessionId, "--print");
        Assert.Equal(markdown, printed.Out);

        var history = flow.Run(null, "history");
        Assert.Equal(ExitCodes.Ok, history.Exit);
        var historyMd = File.ReadAllText(flow.Ws.Paths.HistoryFile);
        Assert.Contains(SessionId, historyMd, StringComparison.Ordinal);
        Assert.Contains("| 62 | — | 70 | — | 60 | — | 21 | 20 |", historyMd, StringComparison.Ordinal);
        Assert.Contains("Overall: 62", historyMd, StringComparison.Ordinal);

        var json = Parse(flow.Run(null, "history", "--json").Out);
        Assert.Equal(1, json.GetArrayLength());
        Assert.Equal(62, json[0].GetProperty("combinedScore").GetInt32());
        Assert.Equal("done", json[0].GetProperty("phase").GetString());
        Assert.Equal(21, json[0].GetProperty("questionsAsked").GetInt32());

        Assert.Empty(Directory.EnumerateFiles(flow.Ws.Home, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void Happy_path_with_small_budget_goes_over_time_below_the_minimum_then_stops()
    {
        using var flow = new Flow(minQuestions: 3, maxQuestions: 5);
        flow.PitchAndPlan();

        Assert.Equal(ExitCodes.Ok, flow.AskAndAnswer(1, 30).Exit);
        flow.Run("Question number 2 about k8s?", "turn", "ask", SessionId, "--phase", "interview", "--kind", "concept", "--topic", "k8s", "--difficulty", "2", "-");
        flow.Clock.Advance(TimeSpan.FromMinutes(30));
        var overTime = flow.Answer("q2", 2, skip: false, "--json");
        Assert.Equal(ExitCodes.Ok, overTime.Exit);
        Assert.Equal("over_time", Parse(overTime.Out).GetProperty("budget").GetProperty("pace").GetString());

        var third = flow.AskAndAnswer(3, 10);
        Assert.Equal(ExitCodes.Review, third.Exit);
        Assert.Equal(ExitCodes.Blocked, flow.Run("More?", "turn", "ask", SessionId, "--phase", "interview", "--kind", "concept", "--topic", "kafka", "--difficulty", "2", "-").Exit);

        Assert.Equal(ExitCodes.Ok, flow.Run(flow.InterviewDraft(3), "eval", "submit", SessionId, "-", "--phase", "interview").Exit);
        Assert.Equal(ExitCodes.Ok, flow.Run(null, "report", SessionId).Exit);
        var markdown = File.ReadAllText(flow.SessionPath("report.md"));
        Assert.Contains("over target", markdown, StringComparison.Ordinal);
        Assert.Contains("questions 3 (3–5)", markdown, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Ok, flow.Run(null, "history", "--print").Exit);
        Assert.True(File.Exists(flow.Ws.Paths.HistoryFile));
    }

    [Fact]
    public void Report_is_blocked_without_an_evaluation_and_usage_with_a_bad_id()
    {
        using var flow = new Flow();
        Assert.Equal(ExitCodes.Ok, flow.Run(null, "session", "new", "--label", "acme").Exit);

        var blocked = flow.Run(null, "report", SessionId);
        Assert.Equal(ExitCodes.Blocked, blocked.Exit);
        Assert.StartsWith("error:", blocked.Err, StringComparison.Ordinal);
        Assert.False(File.Exists(flow.SessionPath("report.md")));
        Assert.Equal(ExitCodes.Usage, flow.Run(null, "report", "../x").Exit);
        Assert.Equal(ExitCodes.Error, flow.Run(null, "report", "20200101-0000").Exit);
    }

    [Fact]
    public void History_without_a_config_file_falls_back_to_english()
    {
        using var flow = new Flow();
        File.Delete(flow.Ws.Paths.ConfigFile);

        var r = flow.Run(null, "history", "--print");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Contains("No attempts yet.", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void History_without_attempts_writes_an_empty_page()
    {
        using var flow = new Flow();

        var r = flow.Run(null, "history", "--print");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Contains("No attempts yet.", r.Out, StringComparison.Ordinal);
    }
}
