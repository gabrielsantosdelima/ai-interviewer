using System.Net;
using System.Text.Json;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Interviewer.Web.Jobs;
using Interviewer.Web.Tests.Support;

namespace Interviewer.Web.Tests;

public sealed class InterviewJobsTests
{
    private const string BadPlan = """{"schemaVersion":1,"topics":[]}""";

    [Fact]
    public async Task Plan_job_records_the_plan_proposed_by_the_agent()
    {
        var (host, agent, _) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await JdSet(host);
        agent.Reply(FakeInterviewerAgent.Plan(Fixtures.PlanJson()));

        var job = await RunAsync(host, await host.Post($"/api/sessions/{id}/interview/plan"));

        Assert.Equal(JobState.Succeeded, job.State);
        Assert.Equal(4, host.Sessions.Store.LoadPlan(id)!.Topics.Count);
        var events = await Events(host, job.Id);
        Assert.Contains("event: plan\ndata: {\"topicsCount\":4}", events, StringComparison.Ordinal);
        Assert.DoesNotContain("kafka", events, StringComparison.Ordinal); // topics never leave the host
        Assert.Contains("<untrusted source=\"jd\">", agent.Received[0].Message, StringComparison.Ordinal);
        Assert.Contains("<untrusted source=\"cv\">", agent.Received[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Invalid_plan_gets_a_correction_with_the_issues_and_then_succeeds()
    {
        var (host, agent, _) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await JdSet(host);
        agent.Reply(FakeInterviewerAgent.Plan(BadPlan)).Reply(FakeInterviewerAgent.Plan(Fixtures.PlanJson()));

        var job = await RunAsync(host, await host.Post($"/api/sessions/{id}/interview/plan"));

        Assert.Equal(JobState.Succeeded, job.State);
        Assert.Equal(2, agent.Received.Count);
        var correction = agent.Received[1].Message;
        Assert.StartsWith("[correction]", correction, StringComparison.Ordinal);
        Assert.Contains("topics", correction, StringComparison.Ordinal);
        Assert.Contains("\"stage\":\"correcting\"", await Events(host, job.Id), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Three_invalid_plans_fail_the_job_with_the_issues_and_record_nothing()
    {
        var (host, agent, _) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await JdSet(host);
        agent.Reply("no block at all").Reply(FakeInterviewerAgent.Plan(BadPlan)).Reply(FakeInterviewerAgent.Plan(BadPlan));

        var job = await RunAsync(host, await host.Post($"/api/sessions/{id}/interview/plan"));

        Assert.Equal(JobState.Failed, job.State);
        Assert.Null(host.Sessions.Store.LoadPlan(id));
        var error = job.View().Events.Last();
        Assert.Equal("error", error.Event);
        Assert.Equal("validation", error.Data.GetProperty("code").GetString());
        Assert.NotEqual(0, error.Data.GetProperty("issues").GetArrayLength());
    }

    [Fact]
    public async Task Next_job_records_the_question_before_the_question_event()
    {
        var (host, agent, _) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await PlanSet(host);
        agent.Reply(FakeInterviewerAgent.Question("How do you make a Kafka consumer idempotent?"));

        var job = await RunAsync(host, await host.Post($"/api/sessions/{id}/interview/next"));

        Assert.Equal(JobState.Succeeded, job.State);
        var turn = Assert.Single(host.Sessions.Store.LoadTranscript(id), t => t.Phase == TurnPhase.Interview);
        var question = job.View().Events.Single(e => e.Event == "question").Data;
        Assert.Equal(turn.Id, question.GetProperty("turn").GetProperty("id").GetString());
        Assert.Equal(turn.Question, question.GetProperty("turn").GetProperty("question").GetString());
        Assert.Equal(1, question.GetProperty("number").GetInt32());
        Assert.StartsWith("[next_question]", agent.Received[0].Message, StringComparison.Ordinal);
        Assert.Contains("[reconstruct]", agent.Received[0].Reconstruct, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Question_with_an_unknown_topic_is_corrected()
    {
        var (host, agent, _) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await PlanSet(host);
        agent.Reply(FakeInterviewerAgent.Question("What is a partition?", topic: "nope"))
            .Reply(FakeInterviewerAgent.Question("What is a partition?", topic: "kafka"));

        var job = await RunAsync(host, await host.Post($"/api/sessions/{id}/interview/next"));

        Assert.Equal(JobState.Succeeded, job.State);
        Assert.StartsWith("[correction]", agent.Received[1].Message, StringComparison.Ordinal);
        Assert.Contains("nope", agent.Received[1].Message, StringComparison.Ordinal);
        Assert.Equal("kafka", host.Sessions.Store.LoadTranscript(id).Single(t => t.Phase == TurnPhase.Interview).Topic);
    }

    [Fact]
    public async Task Next_with_an_open_turn_is_409_before_any_job()
    {
        var (host, agent, _) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await PlanSet(host);
        host.Sessions.Ask(id, new AskRequest(TurnPhase.Interview, "Open question?", TurnKind.Concept, "kafka", 2));

        var response = await host.Post($"/api/sessions/{id}/interview/next");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(agent.Received);
    }

    [Fact]
    public async Task Next_after_the_stop_verdict_is_409()
    {
        var (host, agent, _) = await JudgmentHost.StartAsync(minQuestions: 3, maxQuestions: 3);
        await using var _h = host;
        var id = await PlanSet(host);
        foreach (var topic in new[] { "kafka", "kafka", "k8s" })
        {
            var turn = host.Sessions.Ask(id, new AskRequest(TurnPhase.Interview, $"About {topic}?", TurnKind.Concept, topic, 2)).Turn;
            host.Sessions.Answer(id, turn.Id, "An answer.", skip: false);
        }

        var response = await host.Post($"/api/sessions/{id}/interview/next");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("stop", (await WebTestHost.Body(response)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Empty(agent.Received);
    }

    [Fact]
    public async Task Stop_skips_the_open_question_and_ends_the_conversation()
    {
        var (host, agent, _) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await PlanSet(host);
        host.Sessions.Ask(id, new AskRequest(TurnPhase.Interview, "Open question?", TurnKind.Concept, "kafka", 2));

        var response = await host.Post($"/api/sessions/{id}/interview/stop");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await WebTestHost.Body(response)).TryGetProperty("budget", out _));
        Assert.True(host.Sessions.Store.LoadTranscript(id).Single(t => t.Id == "q1").Skipped);
        Assert.Contains(id, agent.Ended);
    }

    [Fact]
    public async Task One_active_job_per_session_else_busy()
    {
        var (host, agent, _) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await PlanSet(host);
        agent.Hold = new TaskCompletionSource();
        agent.Reply(FakeInterviewerAgent.Question("First?"));

        var first = await host.Post($"/api/sessions/{id}/interview/next");
        var second = await host.Post($"/api/sessions/{id}/interview/next");

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("busy", (await WebTestHost.Body(second)).GetProperty("code").GetString());
        agent.Hold.SetResult();
        Assert.Equal(JobState.Succeeded, (await RunAsync(host, first)).State);
    }

    [Fact]
    public async Task Event_stream_replays_what_follows_Last_Event_ID_and_unknown_jobs_are_404()
    {
        var (host, agent, _) = await JudgmentHost.StartAsync();
        await using var _h = host;
        var id = await PlanSet(host);
        agent.Reply(FakeInterviewerAgent.Question("What is an offset?"));
        var job = await RunAsync(host, await host.Post($"/api/sessions/{id}/interview/next"));

        var all = await Events(host, job.Id);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/jobs/{job.Id}/events");
        request.Headers.Add("Last-Event-ID", "1");
        var replay = await (await host.Client.SendAsync(request, TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.StartsWith("id: 1\n", all, StringComparison.Ordinal);
        Assert.DoesNotContain("id: 1\n", replay, StringComparison.Ordinal);
        Assert.StartsWith("id: 2\n", replay, StringComparison.Ordinal);
        Assert.Contains("event: question", replay, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await host.Get($"/api/jobs/{job.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Get("/api/jobs/0123456789abcdef")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Get("/api/jobs/0123456789abcdef/events")).StatusCode);
    }

    [Fact]
    public async Task Without_claude_or_the_repo_workspace_judgment_is_503()
    {
        await using var host = await WebTestHost.StartAsync(); // real gate: the temp workspace is not <repo>/me
        var id = await JdSet(host);

        var response = await host.Post($"/api/sessions/{id}/interview/plan");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("judgment_unavailable", (await WebTestHost.Body(response)).GetProperty("code").GetString());
    }

    internal static async Task<string> JdSet(WebTestHost host)
    {
        var id = await host.PitchAnswered();
        host.SetPhase(id, SessionPhase.AwaitingJd);
        host.Sessions.SetJd(id, Fixtures.JdText);
        return id;
    }

    internal static async Task<string> PlanSet(WebTestHost host)
    {
        var id = await JdSet(host);
        host.Sessions.SetPlan(id, Fixtures.PlanJson());
        return id;
    }

    /// <summary>Takes the job id of a 202 and waits for the job to finish.</summary>
    internal static async Task<Job> RunAsync(WebTestHost host, HttpResponseMessage accepted)
    {
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var jobId = (await WebTestHost.Body(accepted)).GetProperty("jobId").GetString()!;
        var job = host.Service<JobRegistry>().Get(jobId)!;
        await job.Completion.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        return job;
    }

    internal static async Task<string> Events(WebTestHost host, string jobId)
    {
        var response = await host.Get($"/api/jobs/{jobId}/events");
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    internal static JsonElement Data(Job job, string name) => job.View().Events.Single(e => e.Event == name).Data;
}
