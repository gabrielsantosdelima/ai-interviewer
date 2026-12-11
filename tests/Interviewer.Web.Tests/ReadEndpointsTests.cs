using System.Net;
using System.Text.Json;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Interviewer.Web.Tests.Support;

namespace Interviewer.Web.Tests;

/// <summary>Doctor, workspace init, evaluation, report, history and rubric endpoints.</summary>
public class ReadEndpointsTests
{
    private static void SubmitPitch(WebTestHost host, string id, params int[] scores)
    {
        var result = host.Service<EvaluationService>().Submit(id, TurnPhase.Pitch, EvalFixtures.Pitch(id, scores).ToJsonString(), dryRun: false, force: false);
        Assert.True(result.Ok, string.Join("; ", result.Issues));
    }

    [Fact]
    public async Task Doctor_lists_the_core_checks_with_ids_and_fixes()
    {
        await using var host = await WebTestHost.StartAsync();

        var all = (await WebTestHost.Body(await host.Get("/api/doctor"))).EnumerateArray().ToList();
        var items = all.Where(i => !i.GetProperty("id").GetString()!.StartsWith("judgment-", StringComparison.Ordinal)).ToList();

        Assert.Equal(["dotnet", "workspace", "config", "cv", "rubric", "sessions"], items.Select(i => i.GetProperty("id").GetString()));
        Assert.All(items, i => Assert.True(i.GetProperty("ok").GetBoolean(), i.ToString()));
        Assert.All(all, i => Assert.False(string.IsNullOrWhiteSpace(i.GetProperty("message").GetString())));

        // The temp workspace is not <repo>/me, so the judgment checks say what to fix.
        var workspace = all.Single(i => i.GetProperty("id").GetString() == "judgment-workspace");
        Assert.False(workspace.GetProperty("ok").GetBoolean());
        Assert.Contains("--home", workspace.GetProperty("fix").GetString(), StringComparison.Ordinal);
        Assert.Contains(all, i => i.GetProperty("id").GetString() == "judgment-claude");
        Assert.Contains(all, i => i.GetProperty("id").GetString() == "judgment-tool");
    }

    [Fact]
    public async Task Doctor_explains_what_to_fix_without_a_workspace()
    {
        await using var host = await WebTestHost.StartAsync(init: false);

        var items = (await WebTestHost.Body(await host.Get("/api/doctor"))).EnumerateArray().ToDictionary(i => i.GetProperty("id").GetString()!);

        Assert.False(items["workspace"].GetProperty("ok").GetBoolean());
        Assert.Contains("init", items["workspace"].GetProperty("fix").GetString(), StringComparison.Ordinal);
        Assert.False(items["config"].GetProperty("ok").GetBoolean());
        Assert.False(items["cv"].GetProperty("ok").GetBoolean());
        Assert.True(items["rubric"].GetProperty("ok").GetBoolean());
        Assert.Equal(JsonValueKind.Null, items["rubric"].GetProperty("fix").ValueKind);
    }

    [Fact]
    public async Task Workspace_init_is_201_once_and_409_after()
    {
        await using var host = await WebTestHost.StartAsync(init: false);

        var first = await host.Post("/api/workspace/init");
        var second = await host.Post("/api/workspace/init");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.NotEmpty((await WebTestHost.Body(first)).GetProperty("created").EnumerateArray());
        Assert.True(Directory.Exists(host.Paths.SessionsDir));
        Assert.Contains("\"cloudSpeechConsent\": false", await File.ReadAllTextAsync(host.Paths.ConfigFile, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("blocked", (await WebTestHost.Body(second)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Evaluation_is_404_until_submitted_then_matches_the_core_score()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.PitchAnswered();

        var before = await host.Get($"/api/sessions/{id}/evaluation/pitch");
        SubmitPitch(host, id, 7);
        var response = await host.Get($"/api/sessions/{id}/evaluation/pitch");
        var body = await WebTestHost.Body(response);
        var session = (await WebTestHost.Body(await host.Get($"/api/sessions/{id}"))).GetProperty("session");

        Assert.Equal(HttpStatusCode.NotFound, before.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(host.Sessions.Get(id).Scores.Pitch, body.GetProperty("score").GetProperty("total").GetInt32());
        Assert.Equal(session.GetProperty("scores").GetProperty("pitch").GetInt32(), body.GetProperty("score").GetProperty("total").GetInt32());
        Assert.Equal("pitch", body.GetProperty("evaluation").GetProperty("phase").GetString());
        Assert.Equal(body.GetProperty("criteria").GetArrayLength(), body.GetProperty("score").GetProperty("criteria").GetArrayLength());
        Assert.All(body.GetProperty("criteria").EnumerateArray(), c => Assert.False(string.IsNullOrWhiteSpace(c.GetProperty("name").GetString())));
        Assert.Equal(HttpStatusCode.NotFound, (await host.Get($"/api/sessions/{id}/evaluation/interview")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Get($"/api/sessions/{id}/evaluation/final")).StatusCode);
    }

    [Fact]
    public async Task Evaluation_criterion_names_follow_the_session_language()
    {
        await using var host = await WebTestHost.StartAsync(prepare: p => File.WriteAllText(p.ConfigFile, """{ "language": "pt-BR" }"""));
        var id = await host.PitchAnswered();
        SubmitPitch(host, id);

        var body = await WebTestHost.Body(await host.Get($"/api/sessions/{id}/evaluation/pitch"));
        var rubric = await WebTestHost.Body(await host.Get("/api/rubric?phase=pitch"));

        var first = body.GetProperty("criteria")[0];
        Assert.Equal(rubric.GetProperty("criteria")[0].GetProperty("name").GetProperty("pt-BR").GetString(), first.GetProperty("name").GetString());
        Assert.Equal(rubric.GetProperty("criteria")[0].GetProperty("weight").GetInt32(), first.GetProperty("weight").GetInt32());
    }

    [Fact]
    public async Task Report_needs_an_evaluation_then_writes_and_returns_report_md()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.PitchAnswered();

        var blocked = await host.Get($"/api/sessions/{id}/report");
        SubmitPitch(host, id);
        var response = await host.Get($"/api/sessions/{id}/report");
        var body = await WebTestHost.Body(response);

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var path = body.GetProperty("path").GetString()!;
        Assert.Equal(Path.Combine(host.Paths.SessionDir(id), "report.md"), path);
        Assert.Equal(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), body.GetProperty("content").GetString());
        Assert.Contains(id, body.GetProperty("content").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Report_shows_the_voice_edit_alert()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");
        await host.Post(
            $"/api/sessions/{id}/turns/p1/answer",
            JsonSerializer.Serialize(new { text = SessionKit.PitchAnswer, voice = new { rawTranscript = "i am a backend engineer with eight years of experience", audioSeconds = 20, engine = "web-speech" } }));
        SubmitPitch(host, id);

        var content = (await WebTestHost.Body(await host.Get($"/api/sessions/{id}/report"))).GetProperty("content").GetString();

        Assert.Contains("Pitch answered by voice; the candidate edited the transcript before submitting.", content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task History_is_empty_without_attempts_and_never_writes_history_md()
    {
        await using var host = await WebTestHost.StartAsync();

        var body = await WebTestHost.Body(await host.Get("/api/history"));

        Assert.Empty(body.GetProperty("entries").EnumerateArray());
        Assert.Empty(body.GetProperty("trends").GetProperty("overall").EnumerateArray());
        Assert.False(File.Exists(host.Paths.HistoryFile));
    }

    [Fact]
    public async Task History_lists_attempts_with_scores_deltas_and_trends_from_the_core()
    {
        await using var host = await WebTestHost.StartAsync();
        var first = await host.PitchAnswered("one");
        SubmitPitch(host, first, 6);
        host.Clock.Advance(TimeSpan.FromHours(1));
        await host.Post($"/api/sessions/{first}/abandon");
        var second = await host.PitchAnswered("two");
        SubmitPitch(host, second, 8);
        host.Clock.Advance(TimeSpan.FromHours(1));
        await host.Post($"/api/sessions/{second}/abandon");
        var third = await host.PitchAnswered("three");
        SubmitPitch(host, third, 9);

        var body = await WebTestHost.Body(await host.Get("/api/history"));
        var entries = body.GetProperty("entries");

        // Abandoned attempts are not part of the history; only the open third one is.
        Assert.Equal([third], entries.EnumerateArray().Select(e => e.GetProperty("id").GetString()));
        Assert.Equal(host.Sessions.Get(third).Scores.Pitch, entries[0].GetProperty("pitchScore").GetInt32());
        Assert.Equal(JsonValueKind.Null, entries[0].GetProperty("pitchDelta").ValueKind);
        Assert.Equal(host.Sessions.Get(third).Scores.Pitch, body.GetProperty("trends").GetProperty("pitch")[0].GetProperty("value").GetInt32());
        Assert.False(File.Exists(host.Paths.HistoryFile));
    }

    [Fact]
    public async Task History_rows_carry_the_change_against_the_previous_score()
    {
        await using var host = await WebTestHost.StartAsync();
        var first = await host.PitchAnswered("one");
        SubmitPitch(host, first, 6);
        host.Sessions.Store.Save(host.Sessions.Store.Load(first) with { Phase = SessionPhase.Done });
        host.Clock.Advance(TimeSpan.FromHours(1));
        var second = await host.PitchAnswered("two");
        SubmitPitch(host, second, 9);

        var entries = (await WebTestHost.Body(await host.Get("/api/history"))).GetProperty("entries");

        Assert.Equal([first, second], entries.EnumerateArray().Select(e => e.GetProperty("id").GetString()));
        var firstScore = host.Sessions.Get(first).Scores.Pitch!.Value;
        var secondScore = host.Sessions.Get(second).Scores.Pitch!.Value;
        Assert.Equal(JsonValueKind.Null, entries[0].GetProperty("pitchDelta").ValueKind);
        Assert.Equal(secondScore - firstScore, entries[1].GetProperty("pitchDelta").GetInt32());
        Assert.Equal(host.Sessions.Get(second).Budget.MinQuestions, entries[1].GetProperty("minQuestions").GetInt32());
        Assert.Equal(
            [firstScore, secondScore],
            (await WebTestHost.Body(await host.Get("/api/history"))).GetProperty("trends").GetProperty("pitch").EnumerateArray().Select(p => p.GetProperty("value").GetInt32()));
    }

    [Fact]
    public async Task Rubric_returns_the_embedded_rubric_whole_or_per_phase()
    {
        await using var host = await WebTestHost.StartAsync();

        var whole = await WebTestHost.Body(await host.Get("/api/rubric"));
        var interview = await WebTestHost.Body(await host.Get("/api/rubric?phase=interview"));
        var bad = await host.Get("/api/rubric?phase=final");

        Assert.Equal("1", whole.GetProperty("version").GetString());
        Assert.Equal(100, whole.GetProperty("pitch").GetProperty("criteria").EnumerateArray().Sum(c => c.GetProperty("weight").GetInt32()));
        Assert.Equal("interview", interview.GetProperty("phase").GetString());
        Assert.Equal(100, interview.GetProperty("criteria").EnumerateArray().Sum(c => c.GetProperty("weight").GetInt32()));
        Assert.Equal(0, interview.GetProperty("scale").GetProperty("min").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }
}
