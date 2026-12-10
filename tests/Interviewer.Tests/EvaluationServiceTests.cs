using System.Text.Json.Nodes;
using Interviewer.Core;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public sealed class EvaluationServiceTests : IDisposable
{
    private readonly SessionKit _kit = new(minQuestions: 2, maxQuestions: 4);

    public void Dispose() => _kit.Dispose();

    private SubmitResult Submit(string id, TurnPhase phase, JsonNode json, bool dryRun = false, bool force = false) =>
        _kit.Evaluations.Submit(id, phase, json.ToJsonString(), dryRun, force);

    private string EvalFile(string id, TurnPhase phase) => _kit.Store.FilePath(id, SessionStore.EvaluationFileName(phase));

    // ---------- pitch ----------

    [Fact]
    public void Pitch_submit_saves_scores_and_moves_to_awaiting_jd()
    {
        var s = _kit.PitchAnswered();

        var result = Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id, 7, 6, 8, 5, 7, 4, 9));

        Assert.True(result.Ok);
        Assert.False(result.DryRun);
        Assert.Equal(67, result.Score!.Total);
        var stored = _kit.Service.Get(s.Id);
        Assert.Equal(SessionPhase.AwaitingJd, stored.Phase);
        Assert.Equal(new SessionScores(67, null, null), stored.Scores);
        Assert.Null(stored.CompletedAt);
        Assert.Equal(stored.Scores, result.Session.Scores);
        Assert.Equal(stored.Phase, result.Session.Phase);
        var evaluation = _kit.Store.LoadEvaluation(s.Id, TurnPhase.Pitch);
        Assert.NotNull(evaluation);
        Assert.Equal(EvalFixtures.PitchIds, evaluation.Criteria.Select(c => c.Id));
        Assert.Empty(Directory.GetFiles(_kit.Store.Dir(s.Id), "*.tmp"));
    }

    [Fact]
    public void Saved_evaluation_is_reserialized_in_canonical_form()
    {
        var s = _kit.PitchAnswered();
        var json = EvalFixtures.Pitch(s.Id);
        json.Remove("inconsistencies");

        Submit(s.Id, TurnPhase.Pitch, json);

        var text = File.ReadAllText(EvalFile(s.Id, TurnPhase.Pitch));
        Assert.Contains("\"inconsistencies\": []", text, StringComparison.Ordinal);
        Assert.Contains("\"perQuestion\": []", text, StringComparison.Ordinal);
        Assert.Contains("\"source\": \"answer\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("total", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Pitch_dry_run_scores_but_writes_nothing()
    {
        var s = _kit.PitchAnswered();
        var before = _kit.Snapshot();

        var result = Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id), dryRun: true);

        Assert.True(result.Ok);
        Assert.True(result.DryRun);
        Assert.Equal(70, result.Score!.Total);
        Assert.Equal(SessionPhase.AwaitingJd, result.Session.Phase);
        Assert.Equal(before, _kit.Snapshot());
        Assert.Equal(SessionPhase.Pitch, _kit.Service.Get(s.Id).Phase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Invalid_evaluation_returns_issues_and_writes_nothing(bool dryRun)
    {
        var s = _kit.PitchAnswered();
        var json = EvalFixtures.Pitch(s.Id);
        json["total"] = 99;
        var before = _kit.Snapshot();

        var result = Submit(s.Id, TurnPhase.Pitch, json, dryRun);

        Assert.False(result.Ok);
        Assert.Null(result.Score);
        Assert.Contains(result.Issues, i => i.Path == "total");
        Assert.Equal(before, _kit.Snapshot());
    }

    [Fact]
    public void Pitch_not_asked_or_not_answered_is_blocked()
    {
        var s = _kit.NewSession();
        _kit.AssertBlocked(() => Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id)), "must be asked and answered");

        _kit.Service.Ask(s.Id, new AskRequest(TurnPhase.Pitch, SessionKit.PitchQuestion));
        _kit.AssertBlocked(() => Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id), dryRun: true), "must be asked and answered");
    }

    [Fact]
    public void Pitch_already_evaluated_needs_force_and_force_replaces()
    {
        var s = _kit.PitchAnswered();
        Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id));

        _kit.AssertBlocked(() => Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id, 10)), "already evaluated; use --force to replace");

        var result = Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id, 10, 10, 10, 10, 10, 10, 10), force: true);
        Assert.True(result.Ok);
        var stored = _kit.Service.Get(s.Id);
        Assert.Equal(100, stored.Scores.Pitch);
        Assert.Equal(SessionPhase.AwaitingJd, stored.Phase);
    }

    [Fact]
    public void Pitch_in_a_later_phase_needs_force_and_keeps_the_phase()
    {
        var s = EvalFixtures.InterviewAnswered(_kit);

        _kit.AssertBlocked(() => Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id)), "pass --force");

        Assert.True(Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id), force: true).Ok);
        Assert.Equal(SessionPhase.Interview, _kit.Service.Get(s.Id).Phase);
        Assert.Equal(70, _kit.Service.Get(s.Id).Scores.Pitch);
    }

    [Fact]
    public void Leftover_evaluation_file_from_a_crash_does_not_block_a_rerun()
    {
        // Crash between the two writes: the evaluation file exists but session.json has no score yet.
        var s = _kit.PitchAnswered();
        File.WriteAllText(EvalFile(s.Id, TurnPhase.Pitch), "{ \"partial\": true }");

        var result = Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id));

        Assert.True(result.Ok);
        Assert.NotNull(_kit.Store.LoadEvaluation(s.Id, TurnPhase.Pitch));
        Assert.Equal(SessionPhase.AwaitingJd, _kit.Service.Get(s.Id).Phase);
    }

    [Fact]
    public void Unknown_session_is_error_1_and_bad_id_is_usage()
    {
        Assert.Equal(ExitCodes.Error, Assert.Throws<InterviewerException>(() => Submit("20261209-0000", TurnPhase.Pitch, new JsonObject())).ExitCode);
        Assert.Throws<UsageException>(() => Submit("../x", TurnPhase.Pitch, new JsonObject()));
    }

    // ---------- interview ----------

    [Fact]
    public void Interview_submit_completes_the_session_and_computes_combined()
    {
        var s = EvalFixtures.InterviewAnswered(_kit, evaluatePitch: true, 7, 6, 8, 5, 7, 4, 9);
        _kit.Clock.Advance(TimeSpan.FromMinutes(3));

        var result = Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id));

        Assert.True(result.Ok);
        var stored = _kit.Service.Get(s.Id);
        Assert.Equal(SessionPhase.Done, stored.Phase);
        Assert.Equal(_kit.Clock.GetUtcNow(), stored.CompletedAt);
        Assert.Equal(new SessionScores(67, 60, 61), stored.Scores);
        Assert.Null(_kit.Service.Current());
        var evaluation = _kit.Store.LoadEvaluation(s.Id, TurnPhase.Interview)!;
        Assert.Equal(["q1", "q2", "q3"], evaluation.PerQuestion.Select(q => q.TurnId));
    }

    [Fact]
    public void Interview_without_pitch_score_has_no_combined()
    {
        var s = EvalFixtures.InterviewAnswered(_kit);

        Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id));

        Assert.Equal(new SessionScores(null, 60, null), _kit.Service.Get(s.Id).Scores);
    }

    [Fact]
    public void Interview_closes_an_open_pause()
    {
        var s = EvalFixtures.InterviewAnswered(_kit);
        _kit.Service.Pause(s.Id);
        var pausedAt = _kit.Clock.GetUtcNow();
        _kit.Clock.Advance(TimeSpan.FromMinutes(2));

        Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id));

        var stored = _kit.Service.Get(s.Id);
        Assert.Null(stored.PausedAt);
        Assert.Equal(new Pause(pausedAt, _kit.Clock.GetUtcNow()), stored.Pauses[^1]);
    }

    [Theory]
    [InlineData(SessionPhase.Pitch)]
    [InlineData(SessionPhase.AwaitingJd)]
    public void Interview_before_phase_interview_is_blocked_even_with_force(SessionPhase phase)
    {
        var s = EvalFixtures.InterviewAnswered(_kit);
        _kit.SetPhase(s.Id, phase);

        _kit.AssertBlocked(() => Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id), force: true), "evaluated in phase interview");
    }

    [Fact]
    public void Interview_without_questions_is_blocked()
    {
        var s = _kit.InterviewReady();

        _kit.AssertBlocked(() => Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id)), "no interview questions were asked");
    }

    [Fact]
    public void Interview_without_plan_is_blocked()
    {
        var s = EvalFixtures.InterviewAnswered(_kit);
        File.Delete(_kit.Store.FilePath(s.Id, SessionStore.PlanFileName));

        _kit.AssertBlocked(() => Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id)), "no interview plan");
    }

    [Fact]
    public void Interview_with_open_turn_is_blocked_naming_it()
    {
        var s = EvalFixtures.InterviewAnswered(_kit);
        _kit.AskQ(s.Id, "sql");

        var ex = _kit.AssertBlocked(() => Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id), dryRun: true), "turn q4 is still open");
        Assert.Contains($"turn answer {s.Id} q4", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Interview_already_evaluated_needs_force_and_force_keeps_completion()
    {
        var s = EvalFixtures.InterviewAnswered(_kit, evaluatePitch: true);
        Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id));
        var completedAt = _kit.Service.Get(s.Id).CompletedAt;
        _kit.Clock.Advance(TimeSpan.FromHours(1));

        _kit.AssertBlocked(() => Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id)), "already evaluated; use --force to replace");

        var result = Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id, 10, 10, 10, 10, 10, 10, 10), force: true);
        Assert.True(result.Ok);
        var stored = _kit.Service.Get(s.Id);
        Assert.Equal(SessionPhase.Done, stored.Phase);
        Assert.Equal(completedAt, stored.CompletedAt);
        Assert.Equal(new SessionScores(70, 100, 94), stored.Scores); // 14 + 80
    }

    [Fact]
    public void Abandoned_session_needs_force_and_stays_abandoned()
    {
        var s = EvalFixtures.InterviewAnswered(_kit);
        _kit.Service.Abandon(s.Id);

        _kit.AssertBlocked(() => Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id)), "is abandoned; pass --force");

        Assert.True(Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id), force: true).Ok);
        Assert.Equal(SessionPhase.Abandoned, _kit.Service.Get(s.Id).Phase);
        Assert.Equal(60, _kit.Service.Get(s.Id).Scores.Interview);
    }

    [Fact]
    public void Full_phase_sequence_pitch_awaiting_jd_interview_done()
    {
        var s = _kit.PitchAnswered();
        Assert.Equal(SessionPhase.Pitch, s.Phase);

        Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id));
        Assert.Equal(SessionPhase.AwaitingJd, _kit.Service.Get(s.Id).Phase);

        _kit.Service.SetJd(s.Id, Fixtures.JdText);
        Assert.Equal(SessionPhase.Interview, _kit.Service.Get(s.Id).Phase);

        _kit.Service.SetPlan(s.Id, Fixtures.PlanJson());
        _kit.AskQ(s.Id, "kafka");
        _kit.Service.Answer(s.Id, "q1", EvalFixtures.Q1Answer, skip: false);
        _kit.AskQ(s.Id, "k8s");
        _kit.Service.Answer(s.Id, "q2", null, skip: true);
        _kit.AskQ(s.Id, "kafka", TurnKind.Trap, 3);
        _kit.Service.Answer(s.Id, "q3", EvalFixtures.Q3Answer, skip: false);

        Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id));
        Assert.Equal(SessionPhase.Done, _kit.Service.Get(s.Id).Phase);
        Assert.Equal(new SessionScores(70, 60, 62), _kit.Service.Get(s.Id).Scores); // 14 + 48
    }
}
