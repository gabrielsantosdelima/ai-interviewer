using Interviewer.Core.Reports;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public class TranscriptRendererTests
{
    private static (SessionKit Kit, Session Session) Build()
    {
        var kit = new SessionKit(minQuestions: 2, maxQuestions: 6);
        var s = kit.InterviewReady();
        kit.AskQ(s.Id, "kafka", TurnKind.Concept, 2);
        kit.Clock.Advance(TimeSpan.FromSeconds(48));
        kit.Service.Answer(s.Id, "q1", "Offsets are committed\nafter processing, mostly.", skip: false);
        kit.AskQ(s.Id, "k8s", TurnKind.Trap, 3);
        kit.Clock.Advance(TimeSpan.FromSeconds(5));
        kit.Service.Answer(s.Id, "q2", null, skip: true);
        kit.AskQ(s.Id, "kafka", TurnKind.FollowUp, 3, "q1");
        return (kit, kit.Service.Get(s.Id));
    }

    [Fact]
    public void Renders_header_hint_and_turns_in_order()
    {
        var (kit, s) = Build();
        using (kit)
        {
            var md = TranscriptRenderer.Render(s, kit.Store.LoadTranscript(s.Id), TurnPhase.Interview);

            Assert.StartsWith($"# Transcript {s.Id} (phase: interview)\nOnly the candidate's answers (A:) are valid sources for `answer` quotes.\n", md, StringComparison.Ordinal);
            Assert.Contains("\n## q1 · concept · topic=kafka · difficulty=2 · 48s · 6 words\n**Q:** Question about kafka?\n**A:** Offsets are committed\nafter processing, mostly.\n", md, StringComparison.Ordinal);
            Assert.Contains("\n## q2 · trap · topic=k8s · difficulty=3 · 5s · 0 words\n**Q:** Question about k8s?\n**A:** (skipped)\n", md, StringComparison.Ordinal);
            Assert.Contains("\n## q3 · follow_up · topic=kafka · difficulty=3\n**Q:** Question about kafka?\n**A:** (no answer yet)\n", md, StringComparison.Ordinal);
            Assert.DoesNotContain("## p1", md, StringComparison.Ordinal);
            Assert.DoesNotContain("\r", md, StringComparison.Ordinal);
            Assert.True(md.IndexOf("## q1", StringComparison.Ordinal) < md.IndexOf("## q2", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Pitch_filter_shows_p1_without_topic_or_difficulty()
    {
        var (kit, s) = Build();
        using (kit)
        {
            var md = TranscriptRenderer.Render(s, kit.Store.LoadTranscript(s.Id), TurnPhase.Pitch);

            Assert.Contains("(phase: pitch)", md, StringComparison.Ordinal);
            Assert.Contains("## p1 · pitch · 0s · 10 words\n**Q:** Tell me about yourself.\n**A:** I am a backend engineer with eight years of experience.\n", md, StringComparison.Ordinal);
            Assert.DoesNotContain("## q1", md, StringComparison.Ordinal);
            Assert.DoesNotContain("topic=", md, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void No_filter_lists_everything_and_labels_phase_all()
    {
        var (kit, s) = Build();
        using (kit)
        {
            var md = TranscriptRenderer.Render(s, kit.Store.LoadTranscript(s.Id), phase: null);

            Assert.Contains("(phase: all)", md, StringComparison.Ordinal);
            Assert.True(md.IndexOf("## p1", StringComparison.Ordinal) < md.IndexOf("## q1", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Duration_excludes_paused_time()
    {
        using var kit = new SessionKit();
        var s = kit.InterviewReady();
        kit.AskQ(s.Id);
        kit.Clock.Advance(TimeSpan.FromSeconds(10));
        kit.Service.Pause(s.Id);
        kit.Clock.Advance(TimeSpan.FromMinutes(5));
        kit.Service.Resume(s.Id);
        kit.Clock.Advance(TimeSpan.FromSeconds(5));
        kit.Service.Answer(s.Id, "q1", "Fine.", skip: false);

        var md = TranscriptRenderer.Render(kit.Service.Get(s.Id), kit.Store.LoadTranscript(s.Id), TurnPhase.Interview);

        Assert.Contains("· 15s · 1 words", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_transcript_renders_only_the_header()
    {
        using var kit = new SessionKit();
        var s = kit.NewSession();

        var md = TranscriptRenderer.Render(s, [], TurnPhase.Interview);

        Assert.DoesNotContain("##", md, StringComparison.Ordinal);
        Assert.StartsWith("# Transcript", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Voice_turn_header_shows_the_spoken_time_and_the_edit_flag()
    {
        using var kit = new SessionKit();
        var s = kit.NewSession();
        kit.Service.Ask(s.Id, new AskRequest(TurnPhase.Pitch, SessionKit.PitchQuestion));
        kit.Clock.Advance(TimeSpan.FromSeconds(100));
        kit.Service.Answer(s.Id, "p1", "I build payment systems.", skip: false, new VoiceCapture("i build payment systems", 75, "web-speech"));

        var md = TranscriptRenderer.Render(kit.Service.Get(s.Id), kit.Store.LoadTranscript(s.Id), null);

        Assert.Contains("\n## p1 · pitch · 100s · 4 words · voice 1:15 spoken · edited after transcription\n", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Unedited_voice_turn_omits_the_edit_note_and_pads_the_seconds()
    {
        using var kit = new SessionKit();
        var s = kit.NewSession();
        kit.Service.Ask(s.Id, new AskRequest(TurnPhase.Pitch, SessionKit.PitchQuestion));
        kit.Service.Answer(s.Id, "p1", "I build payment systems.", skip: false, new VoiceCapture("I build payment systems.", 61, "web-speech"));

        var md = TranscriptRenderer.Render(kit.Service.Get(s.Id), kit.Store.LoadTranscript(s.Id), null);

        Assert.Contains(" · voice 1:01 spoken\n", md, StringComparison.Ordinal);
        Assert.DoesNotContain("edited", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Typed_turn_header_is_identical_to_v1()
    {
        using var kit = new SessionKit();
        var s = kit.PitchAnswered();

        var md = TranscriptRenderer.Render(kit.Service.Get(s.Id), kit.Store.LoadTranscript(s.Id), TurnPhase.Pitch);

        Assert.Contains("\n## p1 · pitch · 0s · 10 words\n**Q:** Tell me about yourself.\n**A:** I am a backend engineer with eight years of experience.\n", md, StringComparison.Ordinal);
        Assert.DoesNotContain("voice", md, StringComparison.Ordinal);
    }
}
