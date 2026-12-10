using System.Net;
using Interviewer.Web.Sessions;
using Interviewer.Web.Tests.Support;

namespace Interviewer.Web.Tests;

public class SessionLocksTests
{
    [Fact]
    public async Task Two_concurrent_answers_to_the_same_open_turn_one_wins_and_the_other_is_409()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");

        var responses = await Task.WhenAll(
            host.Post($"/api/sessions/{id}/turns/p1/answer", """{ "text": "first answer" }"""),
            host.Post($"/api/sessions/{id}/turns/p1/answer", """{ "text": "second answer" }"""));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, loser.StatusCode);
        Assert.Equal("blocked", (await WebTestHost.Body(loser)).GetProperty("code").GetString());
        var turn = Assert.Single(host.Sessions.Store.LoadTranscript(id));
        Assert.Contains(turn.Answer, new[] { "first answer", "second answer" });
    }

    [Fact]
    public async Task A_write_waits_while_another_request_holds_the_session_lock()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");
        var locks = host.Service<SessionLocks>();

        Task<HttpResponseMessage> pending;
        using (await locks.AcquireAsync(id, TestContext.Current.CancellationToken))
        {
            pending = host.Post($"/api/sessions/{id}/turns/p1/answer", """{ "text": "waits for the lock" }""");
            await Task.Delay(300, TestContext.Current.CancellationToken);

            Assert.False(pending.IsCompleted);
            Assert.True(host.Sessions.Store.LoadTranscript(id).Single().IsOpen);
        }

        var response = await pending;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("waits for the lock", host.Sessions.Store.LoadTranscript(id).Single().Answer);
    }

    [Fact]
    public async Task Locks_of_different_sessions_do_not_block_each_other()
    {
        var locks = new SessionLocks();

        using var first = await locks.AcquireAsync("a", TestContext.Current.CancellationToken);
        var second = locks.AcquireAsync("b", TestContext.Current.CancellationToken);

        Assert.True(second.IsCompletedSuccessfully);
        (await second).Dispose();
    }
}
