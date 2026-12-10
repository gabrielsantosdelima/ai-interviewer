using System.Text.Json;
using Interviewer.Cli;
using Interviewer.Core;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public class BudgetCommandTests
{
    // Kit default budget: target 30 min with 3 min reserved, so the interview target is 27:00.
    private static readonly TimeSpan Target = TimeSpan.FromMinutes(27);

    private static CliResult Run(SessionKit kit, string? stdin, params string[] args) =>
        CliRunner.Run(kit.Ws.Home, kit.Clock, stdin, args);

    private static string Lf(string text) => text.ReplaceLineEndings("\n");

    private static JsonElement Json(string text)
    {
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    private static void AskAnswer(SessionKit kit, string id, int n, string topic = "kafka")
    {
        kit.AskQ(id, topic);
        kit.Service.Answer(id, $"q{n}", "An answer.", skip: false);
    }

    // ---------- Ask guard (service) ----------

    [Fact]
    public void Ask_after_target_with_min_reached_is_blocked_and_files_unchanged()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 4);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        AskAnswer(kit, s.Id, 2, "k8s");
        kit.Clock.Advance(TimeSpan.FromHours(1));

        kit.AssertBlocked(() => kit.AskQ(s.Id, "sql"), "interview complete");
    }

    [Fact]
    public void Ask_is_allowed_one_second_before_the_target_and_blocked_at_the_target_second()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 4);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        AskAnswer(kit, s.Id, 2, "k8s");
        kit.Clock.Advance(Target - TimeSpan.FromSeconds(1));

        Assert.Equal("q3", kit.AskQ(s.Id, "sql").Id);
        kit.Service.Answer(s.Id, "q3", "An answer.", skip: false);
        kit.Clock.Advance(TimeSpan.FromSeconds(1)); // exactly 27:00 of active time

        kit.AssertBlocked(() => kit.AskQ(s.Id, "outbox"), "interview complete");
    }

    [Fact]
    public void Paused_time_does_not_bring_the_target_closer()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 4);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        AskAnswer(kit, s.Id, 2, "k8s");
        kit.Service.Pause(s.Id);
        kit.Clock.Advance(TimeSpan.FromHours(3));
        kit.Service.Resume(s.Id);
        kit.Clock.Advance(Target - TimeSpan.FromSeconds(1));

        Assert.Equal("q3", kit.AskQ(s.Id, "sql").Id);
        kit.Service.Answer(s.Id, "q3", "An answer.", skip: false);
        kit.Clock.Advance(TimeSpan.FromSeconds(1));

        kit.AssertBlocked(() => kit.AskQ(s.Id, "outbox"), "interview complete");
    }

    [Fact]
    public void Ask_at_exactly_min_minus_one_after_target_is_allowed_and_at_min_blocked()
    {
        using var kit = new SessionKit(minQuestions: 3, maxQuestions: 5);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        AskAnswer(kit, s.Id, 2, "k8s");
        kit.Clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal("q3", kit.AskQ(s.Id, "sql").Id); // 2 asked < min 3: allowed past the target
        kit.Service.Answer(s.Id, "q3", "An answer.", skip: false);

        kit.AssertBlocked(() => kit.AskQ(s.Id, "outbox"), "interview complete"); // 3 asked == min
    }

    [Fact]
    public void Ask_is_blocked_at_max_questions_even_with_time_left()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 3);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        AskAnswer(kit, s.Id, 2, "k8s");
        AskAnswer(kit, s.Id, 3, "sql");

        kit.AssertBlocked(() => kit.AskQ(s.Id, "outbox"), "interview complete");
    }

    [Fact]
    public void Budget_service_reads_the_injected_clock()
    {
        using var kit = new SessionKit();
        var s = kit.InterviewReady();
        kit.Clock.Advance(TimeSpan.FromSeconds(90));

        var st = kit.Service.Budget(s.Id);

        Assert.Equal(90, st.ElapsedSeconds);
        Assert.Equal(27 * 60 - 90, st.RemainingSeconds);
    }

    // ---------- budget command ----------

    [Fact]
    public void Budget_text_block_has_the_spec_format()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 4);
        var s = kit.InterviewReady();

        var r = Run(kit, null, "budget", s.Id);

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Equal(
            "elapsed 0:00 / target 30:00 (3:00 reserved for feedback) · remaining 27:00 · over target 0:00\n"
            + "questions 0 asked (min 2, max 4) · avg 50s · fit 4 more → projected 4\n"
            + "verdict: continue · pace: ok\n"
            + "uncovered: kafka, k8s\n"
            + "kinds: none\n",
            Lf(r.Out));
    }

    [Fact]
    public void Budget_text_shows_kinds_uncovered_and_over_target()
    {
        using var kit = new SessionKit(minQuestions: 3, maxQuestions: 6);
        var s = kit.InterviewReady();
        kit.AskQ(s.Id, "kafka", TurnKind.Concept);
        kit.Service.Answer(s.Id, "q1", "A.", skip: false);
        kit.AskQ(s.Id, "kafka", TurnKind.FollowUp, followUpOf: "q1");
        kit.Clock.Advance(Target + TimeSpan.FromSeconds(75));

        var r = Run(kit, null, "budget", s.Id);

        Assert.Equal(ExitCodes.Ok, r.Exit);
        var text = Lf(r.Out);
        Assert.Contains("elapsed 28:15 / target 30:00 (3:00 reserved for feedback) · remaining 0:00 · over target 1:15\n", text, StringComparison.Ordinal);
        Assert.Contains("questions 2 asked (min 3, max 6)", text, StringComparison.Ordinal);
        Assert.Contains("pace: over_time", text, StringComparison.Ordinal);
        Assert.Contains("uncovered: k8s\n", text, StringComparison.Ordinal);
        Assert.Contains("kinds: concept 1, follow_up 1\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Budget_json_has_every_field_with_wire_names()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 4);
        var s = kit.InterviewReady();
        kit.AskQ(s.Id, "kafka");

        var r = Run(kit, null, "budget", s.Id, "--json");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        var root = Json(r.Out);
        string[] names =
        [
            "sessionId", "phase", "paused", "elapsedSeconds", "totalSeconds", "reserveSeconds", "remainingSeconds",
            "overTargetSeconds", "questionsAsked", "questionsAnswered", "questionsSkipped", "avgSecondsPerQuestion",
            "questionsThatFit", "projectedTotal", "minQuestions", "maxQuestions", "verdict", "pace", "uncoveredTopics", "kindCounts",
        ];
        Assert.Equal(names.Order(), root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(s.Id, root.GetProperty("sessionId").GetString());
        Assert.Equal("interview", root.GetProperty("phase").GetString());
        Assert.Equal(1, root.GetProperty("questionsAsked").GetInt32());
        Assert.Equal(0, root.GetProperty("questionsAnswered").GetInt32());
        Assert.Equal(1800, root.GetProperty("totalSeconds").GetInt32());
        Assert.Equal("continue", root.GetProperty("verdict").GetString());
        Assert.Equal("ok", root.GetProperty("pace").GetString());
        Assert.Equal(["kafka", "k8s"], root.GetProperty("uncoveredTopics").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(1, root.GetProperty("kindCounts").GetProperty("concept").GetInt32());
    }

    [Fact]
    public void Budget_wrap_up_exits_0()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 4);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        AskAnswer(kit, s.Id, 2, "k8s");

        var r = Run(kit, null, "budget", s.Id, "--json");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Equal("wrap_up", Json(r.Out).GetProperty("verdict").GetString());
    }

    [Fact]
    public void Budget_stop_exits_3_at_max_and_after_target()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 3);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        AskAnswer(kit, s.Id, 2, "k8s");
        kit.Clock.Advance(Target);
        var afterTarget = Run(kit, null, "budget", s.Id, "--json");
        kit.Clock.Advance(-Target);
        AskAnswer(kit, s.Id, 3, "sql");
        var atMax = Run(kit, null, "budget", s.Id);

        Assert.Equal(ExitCodes.Review, afterTarget.Exit);
        Assert.Equal("stop", Json(afterTarget.Out).GetProperty("verdict").GetString());
        Assert.Equal(ExitCodes.Review, atMax.Exit);
        Assert.Contains("verdict: stop · pace: ok", Lf(atMax.Out), StringComparison.Ordinal);
    }

    [Fact]
    public void Budget_after_target_below_min_exits_0_with_over_time_and_over_target()
    {
        using var kit = new SessionKit(minQuestions: 3, maxQuestions: 5);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        kit.Clock.Advance(Target + TimeSpan.FromSeconds(30));

        var r = Run(kit, null, "budget", s.Id, "--json");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        var root = Json(r.Out);
        Assert.Equal("over_time", root.GetProperty("pace").GetString());
        Assert.Equal(30, root.GetProperty("overTargetSeconds").GetInt32());
        Assert.Equal(-30, root.GetProperty("remainingSeconds").GetInt32());
    }

    [Fact]
    public void Budget_speed_up_pace_is_reported()
    {
        using var kit = new SessionKit(minQuestions: 30, maxQuestions: 40);
        var s = kit.InterviewReady();

        var r = Run(kit, null, "budget", s.Id, "--json");

        // 1620s at 50s = 32 questions fit (>= min 30): ok. After 5 minutes 1320s fit only 26 (< 30): speed_up.
        Assert.Equal("ok", Json(r.Out).GetProperty("pace").GetString());
        kit.Clock.Advance(TimeSpan.FromMinutes(5));
        var slower = Run(kit, null, "budget", s.Id, "--json");
        Assert.Equal(ExitCodes.Ok, slower.Exit);
        Assert.Equal("speed_up", Json(slower.Out).GetProperty("pace").GetString());
    }

    [Fact]
    public void Budget_before_the_interview_is_never_stop_and_has_no_questions()
    {
        using var kit = new SessionKit();
        var s = kit.NewSession();
        kit.Clock.Advance(TimeSpan.FromHours(2));

        var r = Run(kit, null, "budget", s.Id, "--json");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        var root = Json(r.Out);
        Assert.Equal("pitch", root.GetProperty("phase").GetString());
        Assert.NotEqual("stop", root.GetProperty("verdict").GetString());
        Assert.Equal(0, root.GetProperty("questionsAsked").GetInt32());
        Assert.Empty(root.GetProperty("uncoveredTopics").EnumerateArray());
    }

    [Fact]
    public void Budget_reports_paused_and_excludes_paused_time()
    {
        using var kit = new SessionKit();
        var s = kit.InterviewReady();
        kit.Clock.Advance(TimeSpan.FromMinutes(2));
        kit.Service.Pause(s.Id);
        kit.Clock.Advance(TimeSpan.FromHours(5));

        var root = Json(Run(kit, null, "budget", s.Id, "--json").Out);

        Assert.True(root.GetProperty("paused").GetBoolean());
        Assert.Equal(120, root.GetProperty("elapsedSeconds").GetInt32());
    }

    [Fact]
    public void Budget_errors_unknown_malformed_and_missing_id()
    {
        using var kit = new SessionKit();

        var unknown = Run(kit, null, "budget", "20261209-1430-ghost");
        var bad = Run(kit, null, "budget", "..\\..\\x");
        var missing = Run(kit, null, "budget");

        Assert.Equal(ExitCodes.Error, unknown.Exit);
        Assert.Equal(ExitCodes.Usage, bad.Exit);
        Assert.Equal(ExitCodes.Usage, missing.Exit);
    }

    [Fact]
    public void Budget_does_not_write_anything()
    {
        using var kit = new SessionKit();
        var s = kit.InterviewReady();
        kit.AskQ(s.Id);
        var before = kit.Snapshot();

        Run(kit, null, "budget", s.Id);
        Run(kit, null, "budget", s.Id, "--json");
        Run(kit, null, "session", "show", s.Id, "--json");

        Assert.Equal(before, kit.Snapshot());
    }

    [Fact]
    public void Budget_for_a_done_session_is_frozen_at_completed_at()
    {
        using var kit = new SessionKit();
        var s = kit.InterviewReady();
        kit.Clock.Advance(TimeSpan.FromMinutes(10));
        var done = kit.Store.Load(s.Id) with { Phase = SessionPhase.Done, CompletedAt = kit.Clock.GetUtcNow() };
        kit.Store.Save(done);
        kit.Clock.Advance(TimeSpan.FromHours(4));

        var root = Json(Run(kit, null, "budget", s.Id, "--json").Out);

        Assert.Equal(600, root.GetProperty("elapsedSeconds").GetInt32());
        Assert.Equal("done", root.GetProperty("phase").GetString());
    }

    // ---------- turn answer ----------

    [Fact]
    public void Turn_answer_continue_prints_the_block_and_exits_0()
    {
        using var kit = new SessionKit(minQuestions: 3, maxQuestions: 6);
        var s = kit.InterviewReady();
        kit.AskQ(s.Id);
        kit.Clock.Advance(TimeSpan.FromSeconds(48));

        var r = Run(kit, "Some answer here.\n", "turn", "answer", s.Id, "q1", "-");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        var text = Lf(r.Out);
        Assert.StartsWith("Recorded q1 (3 words, 48s)\nelapsed 0:48 / target 30:00", text, StringComparison.Ordinal);
        Assert.Contains("questions 1 asked (min 3, max 6)", text, StringComparison.Ordinal);
        Assert.Contains("verdict: continue · pace: ok", text, StringComparison.Ordinal);
        Assert.Contains("kinds: concept 1\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Turn_answer_wrap_up_exits_0()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 4);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        kit.AskQ(s.Id, "k8s");

        var r = Run(kit, "Two.", "turn", "answer", s.Id, "q2", "-");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Contains("verdict: wrap_up", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Turn_answer_at_max_exits_3_records_the_answer_and_blocks_the_next_ask()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 3);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        AskAnswer(kit, s.Id, 2, "k8s");
        kit.AskQ(s.Id, "sql");

        var r = Run(kit, "Final one.", "turn", "answer", s.Id, "q3", "-");
        var ask = Run(kit, "Another?", "turn", "ask", s.Id, "-", "--phase", "interview", "--kind", "concept", "--topic", "kafka", "--difficulty", "2");

        Assert.Equal(ExitCodes.Review, r.Exit);
        Assert.Contains("verdict: stop", r.Out, StringComparison.Ordinal);
        Assert.Equal("Final one.", kit.Store.LoadTranscript(s.Id).Single(t => t.Id == "q3").Answer);
        Assert.Equal(ExitCodes.Blocked, ask.Exit);
        Assert.Contains("interview complete", ask.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void Turn_answer_skip_that_reaches_stop_also_exits_3()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 3);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        AskAnswer(kit, s.Id, 2, "k8s");
        kit.AskQ(s.Id, "sql");

        var r = Run(kit, null, "turn", "answer", s.Id, "q3", "--skip");

        Assert.Equal(ExitCodes.Review, r.Exit);
        Assert.True(kit.Store.LoadTranscript(s.Id).Single(t => t.Id == "q3").Skipped);
    }

    [Fact]
    public void Turn_answer_exactly_at_the_target_second_exits_3_and_one_second_earlier_exits_0()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 4);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        kit.AskQ(s.Id, "k8s");
        kit.Clock.Advance(Target - TimeSpan.FromSeconds(1));
        var early = Run(kit, "Almost.", "turn", "answer", s.Id, "q2", "-");
        kit.AskQ(s.Id, "sql");
        kit.Clock.Advance(TimeSpan.FromSeconds(1));
        var onTime = Run(kit, "Now.", "turn", "answer", s.Id, "q3", "-");

        Assert.Equal(ExitCodes.Ok, early.Exit);
        Assert.Equal(ExitCodes.Review, onTime.Exit);
    }

    [Fact]
    public void Turn_answer_json_has_budget_for_interview_and_null_for_pitch()
    {
        using var kit = new SessionKit(minQuestions: 2, maxQuestions: 6);
        var s = kit.NewSession();
        kit.Service.Ask(s.Id, new AskRequest(TurnPhase.Pitch, "Tell me about yourself."));
        var pitch = Run(kit, "I build backends.", "turn", "answer", s.Id, "p1", "-", "--json");
        kit.SetPhase(s.Id, SessionPhase.AwaitingJd);
        kit.Service.SetJd(s.Id, Fixtures.JdText);
        kit.Service.SetPlan(s.Id, Fixtures.PlanJson());
        kit.AskQ(s.Id);
        var interview = Run(kit, "Short answer.", "turn", "answer", s.Id, "q1", "-", "--json");

        Assert.Equal(ExitCodes.Ok, pitch.Exit);
        Assert.Equal(JsonValueKind.Null, Json(pitch.Out).GetProperty("budget").ValueKind);
        Assert.Equal(ExitCodes.Ok, interview.Exit);
        var root = Json(interview.Out);
        Assert.Equal("q1", root.GetProperty("turnId").GetString());
        Assert.Equal(2, root.GetProperty("words").GetInt32());
        var budget = root.GetProperty("budget");
        Assert.Equal(1, budget.GetProperty("questionsAnswered").GetInt32());
        Assert.Equal("continue", budget.GetProperty("verdict").GetString());
    }

    [Fact]
    public void Turn_answer_json_at_stop_still_prints_json_and_exits_3()
    {
        using var kit = new SessionKit(minQuestions: 1, maxQuestions: 3);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        AskAnswer(kit, s.Id, 2, "k8s");
        kit.AskQ(s.Id, "sql");

        var r = Run(kit, "Last.", "turn", "answer", s.Id, "q3", "-", "--json");

        Assert.Equal(ExitCodes.Review, r.Exit);
        Assert.Equal("stop", Json(r.Out).GetProperty("budget").GetProperty("verdict").GetString());
    }

    [Fact]
    public void Turn_answer_pitch_text_has_no_budget_block()
    {
        using var kit = new SessionKit();
        var s = kit.NewSession();
        Run(kit, "Pitch?", "turn", "ask", s.Id, "-", "--phase", "pitch");

        var r = Run(kit, "I build backends.", "turn", "answer", s.Id, "p1", "-");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Single(Lf(r.Out).TrimEnd('\n').Split('\n'));
        Assert.DoesNotContain("verdict", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Turn_answer_below_min_after_target_is_exit_0_with_over_time_in_the_block()
    {
        using var kit = new SessionKit(minQuestions: 3, maxQuestions: 5);
        var s = kit.InterviewReady();
        kit.AskQ(s.Id);
        kit.Clock.Advance(TimeSpan.FromMinutes(40));

        var r = Run(kit, "Slow.", "turn", "answer", s.Id, "q1", "-");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Contains("pace: over_time", r.Out, StringComparison.Ordinal);
        Assert.Contains("over target 13:00", r.Out, StringComparison.Ordinal);
    }

    // ---------- session show ----------

    [Fact]
    public void Session_show_json_has_a_sibling_budget()
    {
        using var kit = new SessionKit();
        var s = kit.InterviewReady();
        kit.AskQ(s.Id);
        kit.Clock.Advance(TimeSpan.FromSeconds(30));

        var r = Run(kit, null, "session", "show", s.Id, "--json");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        var root = Json(r.Out);
        Assert.Equal(["session", "budget"], root.EnumerateObject().Select(p => p.Name));
        Assert.Equal(s.Id, root.GetProperty("session").GetProperty("id").GetString());
        var budget = root.GetProperty("budget");
        Assert.Equal(s.Id, budget.GetProperty("sessionId").GetString());
        Assert.Equal(30, budget.GetProperty("elapsedSeconds").GetInt32());
        Assert.Equal(1, budget.GetProperty("questionsAsked").GetInt32());
    }

    [Fact]
    public void Session_show_json_exit_stays_0_even_when_the_verdict_is_stop()
    {
        using var kit = new SessionKit(minQuestions: 1, maxQuestions: 3);
        var s = kit.InterviewReady();
        AskAnswer(kit, s.Id, 1);
        AskAnswer(kit, s.Id, 2, "k8s");
        AskAnswer(kit, s.Id, 3, "sql");

        var r = Run(kit, null, "session", "show", s.Id, "--json");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Equal("stop", Json(r.Out).GetProperty("budget").GetProperty("verdict").GetString());
    }

    [Fact]
    public void Session_show_text_ends_with_the_budget_block()
    {
        using var kit = new SessionKit();
        var s = kit.InterviewReady();

        var r = Run(kit, null, "session", "show", s.Id);

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Contains("verdict: continue · pace: ok", r.Out, StringComparison.Ordinal);
    }
}
