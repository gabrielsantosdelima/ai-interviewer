using Interviewer.Core.Budget;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public class BudgetCalculatorTests
{
    // Spec defaults: target 30 min, 3 min reserved (27:00 = 1620s of interview), min 20, max 30, 50s per question.
    private const int Target = 1620;

    private static readonly DateTimeOffset T0 = new FakeClock().GetUtcNow();

    private static DateTimeOffset At(int seconds) => T0.AddSeconds(seconds);

    private static Session NewSession(int min = 20, int max = 30, int total = 30, int reserve = 3, int defaultSeconds = 50, SessionPhase phase = SessionPhase.Interview)
    {
        using var kit = new SessionKit();
        var s = kit.NewSession();
        var budget = new BudgetConfig
        {
            TotalMinutes = total,
            FeedbackReserveMinutes = reserve,
            MinQuestions = min,
            MaxQuestions = max,
            DefaultSecondsPerQuestion = defaultSeconds,
        };
        return s with { Budget = budget, Phase = phase, CreatedAt = T0 };
    }

    private static Turn Q(int n, string topic = "kafka", TurnKind kind = TurnKind.Concept, int? answeredAt = null, bool skipped = false, int askedAt = 0) =>
        new(
            $"q{n}",
            TurnPhase.Interview,
            n + 1,
            kind,
            "Q?",
            topic,
            2,
            null,
            At(askedAt),
            skipped || answeredAt is null ? null : "A",
            answeredAt is null ? null : At(answeredAt.Value),
            skipped);

    /// <summary>n answered questions (no timing detail), topic kafka.</summary>
    private static List<Turn> Answered(int n, int answeredAt = 0) => [.. Enumerable.Range(1, n).Select(i => Q(i, answeredAt: answeredAt))];

    private static BudgetStatus Compute(Session s, IReadOnlyList<Turn> turns, int nowSeconds, InterviewPlan? plan = null) =>
        BudgetCalculator.Compute(s, turns, plan, At(nowSeconds));

    // ---------- start of the interview ----------

    [Fact]
    public void Start_uses_default_pace_and_floor_of_remaining_over_avg()
    {
        var s = NewSession(max: 60, defaultSeconds: 50);

        var st = Compute(s, [], 0);

        Assert.Equal(Target, st.RemainingSeconds);
        Assert.Equal(50, st.AvgSecondsPerQuestion);
        Assert.Equal(32, st.QuestionsThatFit); // floor(1620 / 50)
        Assert.Equal(32, st.ProjectedTotal);
        Assert.Equal(BudgetVerdict.Continue, st.Verdict);
        Assert.Equal(BudgetPace.Ok, st.Pace);
        Assert.Equal(1800, st.TotalSeconds);
        Assert.Equal(180, st.ReserveSeconds);
        Assert.Equal(0, st.ElapsedSeconds);
        Assert.Equal(0, st.OverTargetSeconds);
    }

    [Fact]
    public void Fit_is_clamped_to_the_questions_left_to_max()
    {
        var st = Compute(NewSession(), [], 0);

        Assert.Equal(30, st.QuestionsThatFit); // floor(1620/50) = 32 but max - asked = 30
        Assert.Equal(30, st.ProjectedTotal);
    }

    [Fact]
    public void Projected_total_is_never_below_min()
    {
        // 600s of interview left at 50s = 12 fit, 12 < min 20: projection is raised to the minimum.
        var st = Compute(NewSession(), [], Target - 600);

        Assert.Equal(12, st.QuestionsThatFit);
        Assert.Equal(20, st.ProjectedTotal);
    }

    [Theory]
    [InlineData(0, 3, 50)] // fewer than 3 answers: default pace even though time passed
    [InlineData(1, 100, 50)]
    [InlineData(2, 400, 50)]
    public void Fewer_than_three_answers_use_the_default_pace(int answered, int nowSeconds, int expectedAvg)
    {
        var s = NewSession() with { InterviewStartedAt = At(0) };

        var st = Compute(s, Answered(answered, nowSeconds), nowSeconds);

        Assert.Equal(expectedAvg, st.AvgSecondsPerQuestion);
    }

    [Fact]
    public void Three_answers_switch_to_the_measured_pace()
    {
        var s = NewSession() with { InterviewStartedAt = At(60) };

        var st = Compute(s, Answered(3, 240), 240);

        Assert.Equal(60, st.AvgSecondsPerQuestion); // (240 - 60) / 3
        Assert.Equal((Target - 240) / 60, st.QuestionsThatFit);
    }

    [Fact]
    public void Measured_pace_is_an_integer_of_at_least_one_second()
    {
        var s = NewSession() with { InterviewStartedAt = At(100) };

        var fast = Compute(s, Answered(4, 100), 100);
        var odd = Compute(s, Answered(3, 110), 110); // 10 / 3 = 3 (integer division)

        Assert.Equal(1, fast.AvgSecondsPerQuestion);
        Assert.Equal(3, odd.AvgSecondsPerQuestion);
    }

    [Fact]
    public void Three_answers_without_a_start_time_still_use_the_default_pace()
    {
        var st = Compute(NewSession(), Answered(3, 120), 120);

        Assert.Equal(50, st.AvgSecondsPerQuestion);
    }

    [Fact]
    public void Counts_asked_answered_and_skipped_including_the_open_question()
    {
        List<Turn> turns = [Q(1, answeredAt: 10), Q(2, answeredAt: 20, skipped: true), Q(3)];

        var st = Compute(NewSession(), turns, 30);

        Assert.Equal(3, st.QuestionsAsked);
        Assert.Equal(2, st.QuestionsAnswered);
        Assert.Equal(1, st.QuestionsSkipped);
    }

    [Fact]
    public void Pitch_turns_are_not_counted_as_questions()
    {
        var pitch = new Turn("p1", TurnPhase.Pitch, 1, TurnKind.Pitch, "Tell me", null, null, null, At(0), "Hi", At(5), false);

        var st = Compute(NewSession(), [pitch, Q(1)], 10);

        Assert.Equal(1, st.QuestionsAsked);
        Assert.Equal(0, st.QuestionsAnswered);
    }

    // ---------- time: pauses, skew, freezing ----------

    [Fact]
    public void Recorded_pauses_are_excluded_from_elapsed_and_remaining()
    {
        var s = NewSession() with { Pauses = [new Pause(At(100), At(700))] };

        var st = Compute(s, [], 800);

        Assert.Equal(200, st.ElapsedSeconds);
        Assert.Equal(Target - 200, st.RemainingSeconds);
        Assert.False(st.Paused);
    }

    [Fact]
    public void An_open_pause_stops_the_clock_and_is_reported()
    {
        var s = NewSession() with { PausedAt = At(300) };

        var a = Compute(s, [], 900);
        var b = Compute(s, [], 5000);

        Assert.True(a.Paused);
        Assert.Equal(300, a.ElapsedSeconds);
        Assert.Equal(300, b.ElapsedSeconds);
    }

    [Fact]
    public void A_pause_cannot_make_the_target_pass()
    {
        // Target passed only counting paused time: the active time is far below it.
        var s = NewSession() with { Pauses = [new Pause(At(60), At(60 + 7200))] };

        var st = Compute(s, Answered(20), 60 + 7200 + 60);

        Assert.Equal(120, st.ElapsedSeconds);
        Assert.Equal(0, st.OverTargetSeconds);
        Assert.NotEqual(BudgetVerdict.Stop, st.Verdict);
    }

    [Fact]
    public void Clock_going_backwards_gives_zero_elapsed()
    {
        var st = Compute(NewSession(), [], -500);

        Assert.Equal(0, st.ElapsedSeconds);
        Assert.Equal(Target, st.RemainingSeconds);
    }

    [Fact]
    public void A_finished_session_is_frozen_at_completed_at()
    {
        var s = NewSession(phase: SessionPhase.Done) with { CompletedAt = At(1000) };

        var st = Compute(s, Answered(3, 900), 99_999);

        Assert.Equal(1000, st.ElapsedSeconds);
        Assert.Equal(SessionPhase.Done, st.Phase);
    }

    [Fact]
    public void A_finished_session_without_completed_at_falls_back_to_now()
    {
        var s = NewSession(phase: SessionPhase.Abandoned) with { CompletedAt = null };

        Assert.Equal(400, Compute(s, [], 400).ElapsedSeconds);
    }

    [Fact]
    public void Target_and_reserve_come_from_the_session_budget()
    {
        var s = NewSession(total: 45, reserve: 5);

        var st = Compute(s, [], 600);

        Assert.Equal(2700, st.TotalSeconds);
        Assert.Equal(300, st.ReserveSeconds);
        Assert.Equal(2700 - 300 - 600, st.RemainingSeconds);
    }

    // ---------- verdict boundaries ----------

    [Theory]
    [InlineData(29, false)]
    [InlineData(30, true)] // exactly max
    public void Max_questions_stops_regardless_of_time(int asked, bool stop)
    {
        var st = Compute(NewSession(), Answered(asked), 10);

        Assert.Equal(stop ? BudgetVerdict.Stop : BudgetVerdict.WrapUp, st.Verdict);
    }

    [Theory]
    [InlineData(Target - 1, false)] // one second left
    [InlineData(Target, true)] // exactly the target second
    [InlineData(Target + 1, true)]
    public void Target_passed_with_exactly_min_questions_stops_at_the_target_second(int nowSeconds, bool stop)
    {
        var st = Compute(NewSession(), Answered(20), nowSeconds);

        Assert.Equal(stop, st.Verdict == BudgetVerdict.Stop);
    }

    [Theory]
    [InlineData(Target)]
    [InlineData(Target + 600)]
    public void Target_passed_below_min_never_stops_and_is_over_time(int nowSeconds)
    {
        var st = Compute(NewSession(), Answered(19), nowSeconds);

        Assert.NotEqual(BudgetVerdict.Stop, st.Verdict);
        Assert.Equal(BudgetPace.OverTime, st.Pace);
    }

    [Fact]
    public void Over_target_seconds_are_counted_after_the_target_and_zero_before()
    {
        var before = Compute(NewSession(), Answered(5), Target - 1);
        var at = Compute(NewSession(), Answered(5), Target);
        var after = Compute(NewSession(), Answered(5), Target + 95);

        Assert.Equal(0, before.OverTargetSeconds);
        Assert.Equal(0, at.OverTargetSeconds);
        Assert.Equal(95, after.OverTargetSeconds);
        Assert.Equal(-95, after.RemainingSeconds);
    }

    [Fact]
    public void Over_target_after_a_pause_uses_active_time_only()
    {
        var s = NewSession() with { Pauses = [new Pause(At(100), At(1100))] };

        var st = Compute(s, Answered(5), Target + 1000 + 40);

        Assert.Equal(Target + 40, st.ElapsedSeconds);
        Assert.Equal(40, st.OverTargetSeconds);
    }

    [Theory]
    [InlineData(26, BudgetVerdict.Continue)] // 4 left in the projection
    [InlineData(27, BudgetVerdict.Continue)] // 3 left
    [InlineData(28, BudgetVerdict.WrapUp)] // 2 left
    [InlineData(29, BudgetVerdict.WrapUp)] // 1 left
    public void Wrap_up_when_at_most_two_questions_remain_in_the_projection(int asked, BudgetVerdict expected)
    {
        var st = Compute(NewSession(), Answered(asked), 10);

        Assert.Equal(expected, st.Verdict);
    }

    [Fact]
    public void Wrap_up_when_time_is_nearly_gone_even_with_few_questions_left_to_min()
    {
        // 22 asked, 100s left: fit 2, projected 24, 2 left -> wrap up.
        var st = Compute(NewSession(), Answered(22), Target - 100);

        Assert.Equal(2, st.QuestionsThatFit);
        Assert.Equal(24, st.ProjectedTotal);
        Assert.Equal(BudgetVerdict.WrapUp, st.Verdict);
    }

    [Fact]
    public void Wrap_up_when_the_minimum_is_the_projection_and_close()
    {
        // 18 asked, time over: projected = min = 20 (2 left) -> wrap up, pace over_time.
        var st = Compute(NewSession(), Answered(18), Target + 10);

        Assert.Equal(20, st.ProjectedTotal);
        Assert.Equal(BudgetVerdict.WrapUp, st.Verdict);
        Assert.Equal(BudgetPace.OverTime, st.Pace);
    }

    [Fact]
    public void Continue_when_many_questions_remain_in_the_projection()
    {
        var st = Compute(NewSession(), Answered(5), 100);

        Assert.Equal(BudgetVerdict.Continue, st.Verdict);
    }

    [Theory]
    [InlineData(SessionPhase.Pitch)]
    [InlineData(SessionPhase.AwaitingJd)]
    public void Pitch_and_awaiting_jd_phases_never_stop(SessionPhase phase)
    {
        var s = NewSession(phase: phase);

        var late = Compute(s, [], 100_000);
        var full = Compute(s, Answered(30), 100_000);

        Assert.NotEqual(BudgetVerdict.Stop, late.Verdict);
        Assert.NotEqual(BudgetVerdict.Stop, full.Verdict);
        Assert.Equal(0, Compute(s, [], 0).QuestionsAsked);
    }

    // ---------- pace ----------

    [Theory]
    [InlineData(10, 500, BudgetPace.Ok)] // fit 10 -> 20 == min
    [InlineData(10, 499, BudgetPace.SpeedUp)] // fit 9 -> 19 < min
    [InlineData(0, 1620, BudgetPace.Ok)]
    [InlineData(5, 300, BudgetPace.SpeedUp)] // 5 + 6 < 20
    public void Pace_compares_asked_plus_fit_with_min(int asked, int remainingSeconds, BudgetPace expected)
    {
        var st = Compute(NewSession(), Answered(asked), Target - remainingSeconds);

        Assert.Equal(expected, st.Pace);
    }

    [Fact]
    public void Pace_over_time_needs_the_target_passed_and_fewer_than_min()
    {
        var atTarget = Compute(NewSession(), Answered(19), Target);
        var justBefore = Compute(NewSession(), Answered(19), Target - 1);
        var enough = Compute(NewSession(), Answered(20), Target);

        Assert.Equal(BudgetPace.OverTime, atTarget.Pace);
        Assert.Equal(BudgetPace.SpeedUp, justBefore.Pace); // 19 + 0 fit < 20, time not over yet
        Assert.Equal(BudgetPace.Ok, enough.Pace); // stop verdict, nothing left to speed up
    }

    [Fact]
    public void Fit_never_goes_negative_when_time_is_over()
    {
        var st = Compute(NewSession(), Answered(3), Target + 500);

        Assert.Equal(0, st.QuestionsThatFit);
        Assert.Equal(20, st.ProjectedTotal);
    }

    // ---------- uncovered topics and kinds ----------

    private static InterviewPlan Plan() => PlanValidator.Validate(Fixtures.PlanJson(withExtras: true), 30, true, []).Plan!;

    [Fact]
    public void Uncovered_topics_follow_plan_order_and_required_counts()
    {
        // kafka p1 (2), k8s p2 (1), sql p3 (0), outbox p3 (0), ddd extras (1).
        var none = Compute(NewSession(), [], 0, Plan());
        List<Turn> turns = [Q(1, "kafka"), Q(2, "k8s"), Q(3, "sql")];
        var some = Compute(NewSession(), turns, 0, Plan());
        List<Turn> more = [.. turns, Q(4, "kafka", TurnKind.FollowUp)];
        var rest = Compute(NewSession(), more, 0, Plan());

        Assert.Equal(["kafka", "k8s", "ddd"], none.UncoveredTopics);
        Assert.Equal(["kafka", "ddd"], some.UncoveredTopics);
        Assert.Equal(["ddd"], rest.UncoveredTopics);
    }

    [Fact]
    public void Open_questions_count_as_coverage_and_all_covered_is_empty()
    {
        List<Turn> turns = [Q(1, "kafka"), Q(2, "kafka"), Q(3, "k8s"), Q(4, "ddd")];

        var st = Compute(NewSession(), turns, 0, Plan());

        Assert.Empty(st.UncoveredTopics);
    }

    [Fact]
    public void Without_a_plan_nothing_is_uncovered() =>
        Assert.Empty(Compute(NewSession(), [], 0).UncoveredTopics);

    [Fact]
    public void Kind_counts_use_wire_names_and_skip_zero_kinds()
    {
        List<Turn> turns =
        [
            Q(1, kind: TurnKind.Concept),
            Q(2, kind: TurnKind.Concept),
            Q(3, kind: TurnKind.FollowUp),
            Q(4, kind: TurnKind.Trap),
        ];

        var st = Compute(NewSession(), turns, 0);

        Assert.Equal(new Dictionary<string, int> { ["concept"] = 2, ["trap"] = 1, ["follow_up"] = 1 }, st.KindCounts);
        Assert.Equal(["concept", "trap", "follow_up"], [.. st.KindCounts.Keys]);
    }

    [Fact]
    public void Identity_fields_come_from_the_session()
    {
        var s = NewSession();

        var st = Compute(s, [], 0);

        Assert.Equal(s.Id, st.SessionId);
        Assert.Equal(SessionPhase.Interview, st.Phase);
        Assert.Equal(20, st.MinQuestions);
        Assert.Equal(30, st.MaxQuestions);
    }
}
