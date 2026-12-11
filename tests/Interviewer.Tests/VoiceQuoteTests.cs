using System.Text.Json.Nodes;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

/// <summary>
/// For a voice turn the evidence quotes are checked against `answer` (the text the candidate confirmed), never against
/// `voice.rawTranscript` (what the browser recognized).
/// </summary>
public sealed class VoiceQuoteTests : IDisposable
{
    private const string Confirmed = "I am a backend engineer with eight years of experience.";

    private const string Raw = "um I am a backend engineer with eight years of experience mostly on kafka";

    private readonly SessionKit _kit = new();

    public void Dispose() => _kit.Dispose();

    private string VoicePitch()
    {
        var s = _kit.NewSession();
        _kit.Service.Ask(s.Id, new AskRequest(TurnPhase.Pitch, SessionKit.PitchQuestion));
        _kit.Service.Answer(s.Id, "p1", Confirmed, skip: false, voice: new VoiceCapture(Raw, 30, SessionService.VoiceEngine));
        return s.Id;
    }

    private static JsonObject DraftQuoting(string sessionId, string quote)
    {
        var draft = EvalFixtures.Pitch(sessionId);
        draft["criteria"]![0]!["evidence"]![0]!["quote"] = quote;
        return draft;
    }

    [Fact]
    public void A_quote_found_in_the_confirmed_answer_is_accepted()
    {
        var id = VoicePitch();

        var issues = EvalFixtures.Validate(_kit, id, TurnPhase.Pitch, DraftQuoting(id, "backend engineer with eight years"));

        Assert.Empty(issues);
    }

    [Fact]
    public void A_quote_that_only_the_raw_transcript_holds_is_rejected()
    {
        var id = VoicePitch();
        var stored = _kit.Store.LoadTranscript(id).Single();
        Assert.Contains("mostly on kafka", stored.Voice!.RawTranscript, StringComparison.Ordinal);
        Assert.DoesNotContain("mostly on kafka", stored.Answer!, StringComparison.Ordinal);

        var issues = EvalFixtures.Validate(_kit, id, TurnPhase.Pitch, DraftQuoting(id, "mostly on kafka"));

        var issue = Assert.Single(issues);
        Assert.StartsWith("criteria[0].evidence[0].quote", issue.Path, StringComparison.Ordinal);
    }
}
