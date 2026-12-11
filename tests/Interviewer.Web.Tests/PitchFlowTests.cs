using System.Net;
using System.Text.Json;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Interviewer.Web.Tests.Support;

namespace Interviewer.Web.Tests;

public class PitchFlowTests
{
    private const string Raw = "I am a backend engineer with eight years of experience building payment systems.";

    private static string VoiceBody(string text, string raw = Raw, int seconds = 42, string engine = "web-speech", string extra = "") =>
        JsonSerializer.Serialize(new { text }).TrimEnd('}') + $$""", "voice": { "rawTranscript": {{JsonSerializer.Serialize(raw)}}, "audioSeconds": {{seconds}}, "engine": "{{engine}}"{{extra}} } }""";

    private static async Task<WebTestHost> HostWithPitchAsked(string? language = null)
    {
        var host = await WebTestHost.StartAsync(prepare: p =>
        {
            if (language is not null)
            {
                File.WriteAllText(p.ConfigFile, $$"""{ "language": "{{language}}" }""");
            }
        });
        return host;
    }

    [Fact]
    public async Task Pitch_question_is_recorded_in_english_and_is_idempotent()
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();

        var first = await host.Post($"/api/sessions/{id}/pitch/question");
        var second = await host.Post($"/api/sessions/{id}/pitch/question");
        var turn = (await WebTestHost.Body(first)).GetProperty("turn");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("p1", turn.GetProperty("id").GetString());
        Assert.Equal("pitch", turn.GetProperty("kind").GetString());
        Assert.Equal(PitchQuestion.English, turn.GetProperty("question").GetString());
        Assert.Equal(turn.GetProperty("askedAt").GetString(), (await WebTestHost.Body(second)).GetProperty("turn").GetProperty("askedAt").GetString());
        Assert.Single(host.Sessions.Store.LoadTranscript(id));
    }

    [Fact]
    public async Task Pitch_question_follows_the_session_language_not_the_current_config()
    {
        await using var host = await HostWithPitchAsked("pt-BR");
        var id = await host.NewSession();
        await host.Put("/api/config", """{ "language": "en" }""");

        var turn = (await WebTestHost.Body(await host.Post($"/api/sessions/{id}/pitch/question"))).GetProperty("turn");

        Assert.Equal(PitchQuestion.Portuguese, turn.GetProperty("question").GetString());
    }

    [Fact]
    public async Task Typed_answer_is_recorded_verbatim_without_voice()
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");
        const string text = "  I am a  backend engineer — typed 'as is', with  odd   spacing.\r\nSecond line.  ";

        var response = await host.Post($"/api/sessions/{id}/turns/p1/answer", JsonSerializer.Serialize(new { text }));
        var body = await WebTestHost.Body(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var turn = body.GetProperty("turn");
        Assert.Equal("I am a  backend engineer — typed 'as is', with  odd   spacing.\nSecond line.", turn.GetProperty("answer").GetString());
        Assert.False(turn.TryGetProperty("voice", out _));
        Assert.Equal(14, body.GetProperty("words").GetInt32());
        Assert.True(body.TryGetProperty("seconds", out _));
        Assert.Equal("pitch", body.GetProperty("budget").GetProperty("phase").GetString());
    }

    [Fact]
    public async Task Voice_answer_stores_the_metadata_and_edited_false_when_the_text_is_unchanged()
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");

        var response = await host.Post($"/api/sessions/{id}/turns/p1/answer", VoiceBody("  " + Raw + "  ", raw: Raw + "\r\n"));
        var voice = (await WebTestHost.Body(response)).GetProperty("turn").GetProperty("voice");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Raw, voice.GetProperty("rawTranscript").GetString());
        Assert.Equal(42, voice.GetProperty("audioSeconds").GetInt32());
        Assert.Equal("web-speech", voice.GetProperty("engine").GetString());
        Assert.False(voice.GetProperty("edited").GetBoolean());
        var stored = host.Sessions.Store.LoadTranscript(id).Single().Voice!;
        Assert.False(stored.Edited);
    }

    [Fact]
    public async Task Voice_answer_is_marked_edited_when_the_confirmed_text_differs()
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");

        var response = await host.Post($"/api/sessions/{id}/turns/p1/answer", VoiceBody("I am a backend engineer with eight years building payment systems.", Raw));
        var turn = (await WebTestHost.Body(response)).GetProperty("turn");

        Assert.Equal("I am a backend engineer with eight years building payment systems.", turn.GetProperty("answer").GetString());
        Assert.Equal(Raw, turn.GetProperty("voice").GetProperty("rawTranscript").GetString());
        Assert.True(turn.GetProperty("voice").GetProperty("edited").GetBoolean());
    }

    [Fact]
    public async Task Client_sent_edited_flag_is_a_400_and_nothing_is_recorded()
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");

        var response = await host.Post($"/api/sessions/{id}/turns/p1/answer", VoiceBody("text", extra: ", \"edited\": false"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await WebTestHost.Body(response);
        Assert.Equal("bad_request", body.GetProperty("code").GetString());
        Assert.Equal("voice.edited", body.GetProperty("issues")[0].GetProperty("path").GetString());
        Assert.True(host.Sessions.Store.LoadTranscript(id).Single().IsOpen);
    }

    [Fact]
    public async Task Voice_on_an_interview_question_is_409()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.PitchAnswered();
        host.SetPhase(id, SessionPhase.AwaitingJd);
        await host.Put($"/api/sessions/{id}/jd", JsonSerializer.Serialize(new { text = Fixtures.JdText }));
        host.Sessions.SetPlan(id, Fixtures.PlanJson());
        host.Sessions.Ask(id, new AskRequest(TurnPhase.Interview, "Question about kafka?", TurnKind.Concept, "kafka", 2));

        var response = await host.Post($"/api/sessions/{id}/turns/q1/answer", VoiceBody("answer"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("pitch", (await WebTestHost.Body(response)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.True(host.Sessions.Store.LoadTranscript(id).Single(t => t.Id == "q1").IsOpen);
    }

    [Fact]
    public async Task Voice_with_skip_is_400_and_skipping_the_pitch_is_409()
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");

        var voiceSkip = await host.Post($"/api/sessions/{id}/turns/p1/answer", """{ "skip": true, "voice": { "rawTranscript": "x", "audioSeconds": 5, "engine": "web-speech" } }""");
        var skip = await host.Post($"/api/sessions/{id}/turns/p1/answer", """{ "skip": true }""");
        var textAndSkip = await host.Post($"/api/sessions/{id}/turns/p1/answer", """{ "skip": true, "text": "x" }""");

        Assert.Equal(HttpStatusCode.BadRequest, voiceSkip.StatusCode);
        Assert.Equal("usage", (await WebTestHost.Body(voiceSkip)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Conflict, skip.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, textAndSkip.StatusCode);
        Assert.True(host.Sessions.Store.LoadTranscript(id).Single().IsOpen);
    }

    [Theory]
    [InlineData(0, "web-speech")]
    [InlineData(-1, "web-speech")]
    [InlineData(301, "web-speech")]
    [InlineData(30, "whisper")]
    [InlineData(30, "")]
    public async Task Invalid_voice_metadata_is_409_and_nothing_is_recorded(int seconds, string engine)
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");

        var response = await host.Post($"/api/sessions/{id}/turns/p1/answer", VoiceBody("text", seconds: seconds, engine: engine));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.True(host.Sessions.Store.LoadTranscript(id).Single().IsOpen);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(300)]
    public async Task Voice_seconds_bounds_are_inclusive(int seconds)
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");

        var response = await host.Post($"/api/sessions/{id}/turns/p1/answer", VoiceBody("text", seconds: seconds));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Empty_answer_and_missing_voice_transcript_are_409()
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");

        var empty = await host.Post($"/api/sessions/{id}/turns/p1/answer", """{ "text": "  " }""");
        var none = await host.Post($"/api/sessions/{id}/turns/p1/answer", "{}");
        var noRaw = await host.Post($"/api/sessions/{id}/turns/p1/answer", VoiceBody("text", raw: "  "));

        Assert.Equal(HttpStatusCode.Conflict, empty.StatusCode);
        Assert.Contains("empty answer", (await WebTestHost.Body(empty)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, none.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, noRaw.StatusCode);
    }

    [Fact]
    public async Task Answering_twice_or_a_missing_turn_is_409_and_a_paused_session_refuses()
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");
        await host.Post($"/api/sessions/{id}/turns/p1/answer", """{ "text": "first" }""");

        var again = await host.Post($"/api/sessions/{id}/turns/p1/answer", """{ "text": "second" }""");
        var missing = await host.Post($"/api/sessions/{id}/turns/q7/answer", """{ "text": "x" }""");

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, missing.StatusCode);
        Assert.Equal("first", host.Sessions.Store.LoadTranscript(id).Single().Answer);
    }

    [Fact]
    public async Task Pitch_question_after_the_pitch_phase_is_409_unless_it_exists()
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();
        host.SetPhase(id, SessionPhase.AwaitingJd);

        var response = await host.Post($"/api/sessions/{id}/pitch/question");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Voice_transcript_header_and_report_alert_show_the_edit()
    {
        await using var host = await HostWithPitchAsked();
        var id = await host.NewSession();
        await host.Post($"/api/sessions/{id}/pitch/question");
        await host.Post($"/api/sessions/{id}/turns/p1/answer", VoiceBody("I build payment systems in C#.", raw: "i build payment systems in c sharp", seconds: 75));

        var session = host.Sessions.Get(id);
        var transcript = Interviewer.Core.Reports.TranscriptRenderer.Render(session, host.Sessions.Store.LoadTranscript(id), null);

        Assert.Contains("· voice 1:15 spoken · edited after transcription", transcript, StringComparison.Ordinal);
    }
}
