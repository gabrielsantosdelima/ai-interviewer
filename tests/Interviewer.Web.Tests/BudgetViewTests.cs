using System.Text.Json;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Interviewer.Web.Tests.Support;

namespace Interviewer.Web.Tests;

/// <summary>The hidden plan must not leak through the budget before the session is done (spec 3.1, interview room rules).</summary>
public class BudgetViewTests
{
    private static readonly string[] PlanMembers = ["uncoveredTopics", "kindCounts"];

    /// <summary>The topic ids of <see cref="Fixtures.PlanJson"/>.</summary>
    private static readonly string[] PlanTopicIds = ["kafka", "k8s", "sql", "outbox"];

    private static async Task<(WebTestHost Host, string Id)> InterviewWithQuestionAsync()
    {
        var host = await WebTestHost.StartAsync();
        var id = await host.PitchAnswered();
        host.SetPhase(id, SessionPhase.AwaitingJd);
        await host.Put($"/api/sessions/{id}/jd", JsonSerializer.Serialize(new { text = Fixtures.JdText }));
        host.Sessions.SetPlan(id, Fixtures.PlanJson());
        host.Sessions.Ask(id, new AskRequest(TurnPhase.Interview, "Question about kafka?", TurnKind.Concept, "kafka", 2));
        return (host, id);
    }

    private static void AssertNoPlanMembers(JsonElement budget, string where)
    {
        foreach (var member in PlanMembers)
        {
            Assert.False(budget.TryGetProperty(member, out _), $"{where}: budget must not carry {member}");
        }
    }

    [Fact]
    public async Task Pitch_phase_responses_carry_no_plan_members()
    {
        await using var host = await WebTestHost.StartAsync();

        var created = await WebTestHost.Body(await host.Post("/api/sessions"));
        var id = created.GetProperty("session").GetProperty("id").GetString()!;
        await host.Post($"/api/sessions/{id}/pitch/question");
        var answered = await WebTestHost.Body(await host.Post($"/api/sessions/{id}/turns/p1/answer", """{ "text": "typed pitch" }"""));
        var show = await WebTestHost.Body(await host.Get($"/api/sessions/{id}"));
        var current = await WebTestHost.Body(await host.Get("/api/sessions/current"));

        AssertNoPlanMembers(created.GetProperty("budget"), "POST /sessions");
        AssertNoPlanMembers(answered.GetProperty("budget"), "answer");
        AssertNoPlanMembers(show.GetProperty("budget"), "GET /sessions/{id}");
        AssertNoPlanMembers(current.GetProperty("budget"), "GET /sessions/current");
        Assert.Equal("continue", show.GetProperty("budget").GetProperty("verdict").GetString());
        Assert.Equal("pitch", show.GetProperty("budget").GetProperty("phase").GetString());
    }

    [Fact]
    public async Task Interview_phase_responses_carry_no_plan_members_and_no_topic_ids()
    {
        var (host, id) = await InterviewWithQuestionAsync();
        await using var _ = host;

        var show = await host.Get($"/api/sessions/{id}");
        var showText = await show.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var current = await WebTestHost.Body(await host.Get("/api/sessions/current"));
        var answer = await host.Post($"/api/sessions/{id}/turns/q1/answer", """{ "text": "some answer about kafka" }""");
        var answerBody = await WebTestHost.Body(answer);

        Assert.Equal("interview", JsonDocument.Parse(showText).RootElement.GetProperty("session").GetProperty("phase").GetString());
        AssertNoPlanMembers(JsonDocument.Parse(showText).RootElement.GetProperty("budget"), "GET /sessions/{id}");
        AssertNoPlanMembers(current.GetProperty("budget"), "GET /sessions/current");
        AssertNoPlanMembers(answerBody.GetProperty("budget"), "answer");
        foreach (var topic in PlanTopicIds)
        {
            Assert.DoesNotContain($"\"{topic}\"", showText, StringComparison.Ordinal);
        }

        // The Core keeps the full status: the judgment host reads it from the service, not over HTTP.
        Assert.NotEmpty(host.Sessions.Budget(id).UncoveredTopics);
    }

    [Fact]
    public async Task Done_session_shows_uncovered_topics_and_kind_counts_like_the_plan_endpoint()
    {
        var (host, id) = await InterviewWithQuestionAsync();
        await using var _ = host;
        host.SetPhase(id, SessionPhase.Done);

        var budget = (await WebTestHost.Body(await host.Get($"/api/sessions/{id}"))).GetProperty("budget");
        var plan = await host.Get($"/api/sessions/{id}/plan");

        Assert.Equal(System.Net.HttpStatusCode.OK, plan.StatusCode);
        Assert.Equal(JsonValueKind.Array, budget.GetProperty("uncoveredTopics").ValueKind);
        Assert.Equal(JsonValueKind.Object, budget.GetProperty("kindCounts").ValueKind);
        Assert.Equal(host.Sessions.Budget(id).UncoveredTopics, budget.GetProperty("uncoveredTopics").EnumerateArray().Select(e => e.GetString()!));
    }

    [Fact]
    public async Task Abandoned_session_keeps_the_plan_members_out_because_the_plan_stays_hidden()
    {
        var (host, id) = await InterviewWithQuestionAsync();
        await using var _ = host;
        await host.Post($"/api/sessions/{id}/abandon");

        var show = await WebTestHost.Body(await host.Get($"/api/sessions/{id}"));
        var plan = await host.Get($"/api/sessions/{id}/plan");

        AssertNoPlanMembers(show.GetProperty("budget"), "abandoned");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, plan.StatusCode);
    }
}
