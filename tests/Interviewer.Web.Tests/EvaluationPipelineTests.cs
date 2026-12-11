using System.Net;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Interviewer.Web.Jobs;
using Interviewer.Web.Tests.Support;

namespace Interviewer.Web.Tests;

public sealed class EvaluationPipelineTests
{
    private const string Pitch = """{ "phase": "pitch" }""";

    [Fact]
    public async Task Valid_pitch_draft_is_submitted_by_the_host_and_reported()
    {
        var (host, _, evaluator) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await host.PitchAnswered();
        evaluator.Draft(s => EvalFixtures.Pitch(s, 8, 6, 7, 5).ToJsonString());

        var job = await InterviewJobsTests.RunAsync(host, await host.Post($"/api/sessions/{id}/evaluate", Pitch));

        Assert.Equal(JobState.Succeeded, job.State);
        var session = host.Sessions.Get(id);
        Assert.Equal(SessionPhase.AwaitingJd, session.Phase);
        var result = InterviewJobsTests.Data(job, "result");
        Assert.Equal(session.Scores.Pitch, result.GetProperty("score").GetInt32());
        Assert.True(File.Exists(Path.Combine(host.Paths.SessionDir(id), "report.md")));
        Assert.Null(Assert.Single(evaluator.Launches));
    }

    [Fact]
    public async Task Valid_interview_draft_writes_the_report_and_the_history()
    {
        var (host, agent, evaluator) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await InterviewAnswered(host);
        evaluator.Draft(s => EvalFixtures.Interview(s).ToJsonString());

        var job = await InterviewJobsTests.RunAsync(host, await host.Post($"/api/sessions/{id}/evaluate", """{ "phase": "interview" }"""));

        Assert.Equal(JobState.Succeeded, job.State);
        var session = host.Sessions.Get(id);
        Assert.Equal(SessionPhase.Done, session.Phase);
        Assert.Equal(session.Scores.Combined, InterviewJobsTests.Data(job, "result").GetProperty("combined").GetInt32());
        Assert.True(File.Exists(host.Paths.HistoryFile));
        Assert.True(File.Exists(Path.Combine(host.Paths.SessionDir(id), "report.md")));
        Assert.Contains(id, agent.Ended);
    }

    [Fact]
    public async Task Invalid_draft_relaunches_the_evaluator_with_the_issue_lines_verbatim()
    {
        var (host, _, evaluator) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await host.PitchAnswered();
        var bad = BadPitch(id);
        var expected = host.Service<EvaluationService>().Submit(id, TurnPhase.Pitch, bad, dryRun: true, force: false).Issues.Select(i => i.ToString()).ToList();
        evaluator.Draft(_ => bad).Draft(s => EvalFixtures.Pitch(s).ToJsonString());

        var job = await InterviewJobsTests.RunAsync(host, await host.Post($"/api/sessions/{id}/evaluate", Pitch));

        Assert.Equal(JobState.Succeeded, job.State);
        Assert.NotEmpty(expected);
        Assert.Equal(2, evaluator.Launches.Count);
        Assert.Equal(expected, evaluator.Launches[1]);
    }

    [Fact]
    public async Task Still_invalid_after_two_extra_rounds_fails_and_keeps_the_phase()
    {
        var (host, _, evaluator) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await host.PitchAnswered();
        evaluator.Draft(BadPitch).Draft(BadPitch).Draft(BadPitch);

        var job = await InterviewJobsTests.RunAsync(host, await host.Post($"/api/sessions/{id}/evaluate", Pitch));

        Assert.Equal(JobState.Failed, job.State);
        Assert.Equal(3, evaluator.Launches.Count);
        Assert.Equal(SessionPhase.Pitch, host.Sessions.Get(id).Phase);
        Assert.Null(host.Sessions.Get(id).Scores.Pitch);
        Assert.NotEqual(0, InterviewJobsTests.Data(job, "error").GetProperty("issues").GetArrayLength());
    }

    [Fact]
    public async Task Open_turn_is_409_before_any_evaluator_runs()
    {
        var (host, _, evaluator) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await host.NewSession();
        Assert.True((await host.Post($"/api/sessions/{id}/pitch/question")).IsSuccessStatusCode);

        var response = await host.Post($"/api/sessions/{id}/evaluate", Pitch);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(evaluator.Launches);
    }

    [Fact]
    public async Task Evaluator_that_changes_session_files_fails_the_job_and_nothing_is_submitted()
    {
        var (host, _, evaluator) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await host.PitchAnswered();
        evaluator.Draft(s =>
        {
            var transcript = Path.Combine(host.Paths.SessionDir(s), "transcript.json");
            File.WriteAllText(transcript, File.ReadAllText(transcript).Replace("eight years", "twelve years", StringComparison.Ordinal));
            return EvalFixtures.Pitch(s).ToJsonString();
        });

        var job = await InterviewJobsTests.RunAsync(host, await host.Post($"/api/sessions/{id}/evaluate", Pitch));

        Assert.Equal(JobState.Failed, job.State);
        Assert.Contains("changed files", InterviewJobsTests.Data(job, "error").GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Null(host.Sessions.Get(id).Scores.Pitch);
        Assert.Single(evaluator.Launches);
    }

    [Fact]
    public async Task A_stale_draft_from_an_earlier_run_is_never_submitted()
    {
        var (host, _, evaluator) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await host.PitchAnswered();
        File.WriteAllText(Path.Combine(host.Paths.SessionDir(id), EvaluationPipelineDraft), EvalFixtures.Pitch(id).ToJsonString());

        // The evaluator writes nothing in any round.
        var job = await InterviewJobsTests.RunAsync(host, await host.Post($"/api/sessions/{id}/evaluate", Pitch));

        Assert.Equal(JobState.Failed, job.State);
        Assert.Null(host.Sessions.Get(id).Scores.Pitch);
    }

    private const string EvaluationPipelineDraft = "evaluation.pitch.draft.json";

    private static string BadPitch(string id)
    {
        var draft = EvalFixtures.Pitch(id);
        draft["strengths"]![0]!["evidence"]![0]!["quote"] = "a sentence the candidate never said at all";
        return draft.ToJsonString();
    }

    /// <summary>EvalFixtures.InterviewAnswered over the web host: pitch evaluated, q1 answered, q2 skipped, q3 answered.</summary>
    private static async Task<string> InterviewAnswered(WebTestHost host)
    {
        var id = await host.PitchAnswered();
        var pitch = host.Service<EvaluationService>().Submit(id, TurnPhase.Pitch, EvalFixtures.Pitch(id).ToJsonString(), dryRun: false, force: false);
        Assert.True(pitch.Ok);
        var sessions = host.Sessions;
        sessions.SetJd(id, Fixtures.JdText);
        sessions.SetPlan(id, Fixtures.PlanJson());
        sessions.Ask(id, new AskRequest(TurnPhase.Interview, "Question about kafka?", TurnKind.Concept, "kafka", 2));
        sessions.Answer(id, "q1", EvalFixtures.Q1Answer, skip: false);
        sessions.Ask(id, new AskRequest(TurnPhase.Interview, "Question about k8s?", TurnKind.Concept, "k8s", 2));
        sessions.Answer(id, "q2", null, skip: true);
        sessions.Ask(id, new AskRequest(TurnPhase.Interview, "Question about kafka?", TurnKind.Trap, "kafka", 3));
        sessions.Answer(id, "q3", EvalFixtures.Q3Answer, skip: false);
        return id;
    }
}
