using System.Text.Json.Nodes;
using Interviewer.Core;
using Interviewer.Core.Budget;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Reports;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public sealed class ReportRendererTests : IDisposable
{
    private readonly SessionKit _kit = new(minQuestions: 2, maxQuestions: 4);

    public void Dispose() => _kit.Dispose();

    private void Submit(string id, TurnPhase phase, JsonObject draft)
    {
        var result = _kit.Evaluations.Submit(id, phase, draft.ToJsonString(), dryRun: false, force: false);
        Assert.True(result.Ok, string.Join("\n", result.Issues));
    }

    /// <summary>Pitch evaluated only (70).</summary>
    private ReportData PitchOnly(Action<JsonObject>? tweak = null)
    {
        var s = _kit.PitchAnswered("acme");
        var draft = EvalFixtures.Pitch(s.Id);
        tweak?.Invoke(draft);
        Submit(s.Id, TurnPhase.Pitch, draft);
        return Load(s.Id);
    }

    /// <summary>Pitch 70, interview 60 (q1 answered, q2 skipped, q3 answered), session done.</summary>
    private ReportData Full(Action<JsonObject>? tweakInterview = null)
    {
        var s = EvalFixtures.InterviewAnswered(_kit, evaluatePitch: true);
        _kit.Clock.Advance(TimeSpan.FromSeconds(90));
        var draft = EvalFixtures.Interview(s.Id);
        tweakInterview?.Invoke(draft);
        Submit(s.Id, TurnPhase.Interview, draft);
        return Load(s.Id);
    }

    private ReportData Load(string id)
    {
        var session = _kit.Store.Load(id);
        var turns = _kit.Store.LoadTranscript(id);
        var plan = _kit.Store.LoadPlan(id);
        return new ReportData(
            session,
            turns,
            plan,
            _kit.Store.LoadEvaluation(id, TurnPhase.Pitch),
            _kit.Store.LoadEvaluation(id, TurnPhase.Interview),
            RubricLoader.LoadEmbedded(),
            BudgetCalculator.Compute(session, turns, plan, _kit.Clock.GetUtcNow()),
            null,
            TimeZoneInfo.Utc);
    }

    [Fact]
    public void Pitch_only_report_has_no_interview_or_overall_section()
    {
        var md = ReportRenderer.Render(PitchOnly());

        Assert.Contains("# Attempt ", md, StringComparison.Ordinal);
        Assert.Contains(" — acme\n", md, StringComparison.Ordinal);
        Assert.Contains("## Pitch — 70/100", md, StringComparison.Ordinal);
        Assert.DoesNotContain("## Technical interview", md, StringComparison.Ordinal);
        Assert.DoesNotContain("## Overall", md, StringComparison.Ordinal);
        Assert.DoesNotContain("Question by question", md, StringComparison.Ordinal);
        Assert.Contains("## Progress\n\nFirst attempt\n", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Full_report_has_every_section_in_order()
    {
        var md = ReportRenderer.Render(Full());

        string[] ordered =
        [
            "# Attempt ",
            "## Overall — 62/100",
            "pitch 70 × 20% + interview 60 × 80%",
            "## Pitch — 70/100",
            "## Technical interview — 60/100",
            "### Topic plan",
            "### Question by question",
            "## Progress",
        ];
        var at = -1;
        foreach (var marker in ordered)
        {
            var next = md.IndexOf(marker, at + 1, StringComparison.Ordinal);
            Assert.True(next > at, $"'{marker}' missing or out of order");
            at = next;
        }

        Assert.Contains("| Criterion | Weight | Score | Points | Justification |", md, StringComparison.Ordinal);
        Assert.Contains("| Technical correctness | 25 | 6/10 | 15.0 |", md, StringComparison.Ordinal);
        Assert.Contains("> \"committed after processing\" — q1", md, StringComparison.Ordinal);
        Assert.Contains("### Strengths", md, StringComparison.Ordinal);
        Assert.Contains("### What to fix", md, StringComparison.Ordinal);
        Assert.Contains("1. **Idempotency named but not explained.** → Explain how", md, StringComparison.Ordinal);
        Assert.Contains("| Kafka: consumers and partitions | jd | 1 | 2 |", md, StringComparison.Ordinal);
        Assert.Contains("| q1 | kafka | concept | 2 |", md, StringComparison.Ordinal);
        Assert.Contains("| q2 | k8s | concept | 2 | 0:00 | 0/10 |", md, StringComparison.Ordinal);
        Assert.Contains("**Answer:** (skipped)", md, StringComparison.Ordinal);
        Assert.Contains("> Offsets are committed after processing", md, StringComparison.Ordinal);
        Assert.Contains("**Better answer:** A strong answer would add details.", md, StringComparison.Ordinal);
        Assert.DoesNotContain("## Alerts\n\n- below", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Header_line_shows_duration_target_questions_and_rubric()
    {
        var md = ReportRenderer.Render(Full());

        Assert.Contains("2026-12-09 14:30 · active 1:30 / target 30:00 · questions 3 (2–4) · rubric v1\n", md, StringComparison.Ordinal);
        Assert.DoesNotContain("over target", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Over_target_time_is_shown_next_to_the_target()
    {
        var data = Full();
        data = data with { Budget = data.Budget with { ElapsedSeconds = 1925, OverTargetSeconds = 125 } };

        var md = ReportRenderer.Render(data);

        Assert.Contains("active 32:05 / target 30:00 · +2:05 over target · questions 3", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Portuguese_session_uses_portuguese_titles_and_criterion_names()
    {
        var data = Full();
        data = data with { Session = data.Session with { Language = "pt-BR" } };

        var md = ReportRenderer.Render(data);

        Assert.Contains("# Tentativa ", md, StringComparison.Ordinal);
        Assert.Contains("## Geral — 62/100", md, StringComparison.Ordinal);
        Assert.Contains("## Entrevista técnica — 60/100", md, StringComparison.Ordinal);
        Assert.Contains("### Plano de tópicos", md, StringComparison.Ordinal);
        Assert.Contains("### Pergunta a pergunta", md, StringComparison.Ordinal);
        Assert.Contains("| Critério | Peso | Nota | Pontos | Justificativa |", md, StringComparison.Ordinal);
        Assert.Contains("Correção técnica", md, StringComparison.Ordinal);
        Assert.Contains("(pulada)", md, StringComparison.Ordinal);
        Assert.Contains("## Evolução", md, StringComparison.Ordinal);
        Assert.Contains("Primeira tentativa", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Table_cells_escape_pipes_and_flatten_line_breaks()
    {
        var data = PitchOnly(draft => draft["criteria"]![0]!["justification"] = "Clear | ordered\nand short.");

        var md = ReportRenderer.Render(data);

        Assert.Contains("| Clear \\| ordered and short. |", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Inconsistencies_show_claim_both_quotes_and_the_clarifying_question()
    {
        var data = PitchOnly(draft => draft["inconsistencies"] = new JsonArray(new JsonObject
        {
            ["claim"] = "Says eight years of backend; the CV says the same years were payments only.",
            ["severity"] = "medium",
            ["evidence"] = new JsonArray(
                EvalFixtures.Ev("answer", "p1", "backend engineer with eight years"),
                EvalFixtures.Ev("cv", null, "Eight years building payment systems")),
            ["clarifyingQuestion"] = "How much of that was outside payments?",
        }));

        var md = ReportRenderer.Render(data);

        Assert.Contains("### Possible inconsistencies", md, StringComparison.Ordinal);
        Assert.Contains("- **Says eight years of backend; the CV says the same years were payments only.** (severity: medium)", md, StringComparison.Ordinal);
        Assert.Contains("  > \"backend engineer with eight years\" — p1", md, StringComparison.Ordinal);
        Assert.Contains("  > \"Eight years building payment systems\" — CV", md, StringComparison.Ordinal);
        Assert.Contains("Clarifying question: How much of that was outside payments?", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Progress_shows_deltas_against_the_previous_attempt()
    {
        var data = Full();
        var previous = data.Session with { Id = "20261201-1000", Scores = new SessionScores(60, 50, 52) };

        var md = ReportRenderer.Render(data with { Previous = previous });

        Assert.Contains("Compared with 20261201-1000:", md, StringComparison.Ordinal);
        Assert.Contains("- Overall: 52 → 62 (+10)", md, StringComparison.Ordinal);
        Assert.Contains("- Pitch: 60 → 70 (+10)", md, StringComparison.Ordinal);
        Assert.Contains("- Interview: 50 → 60 (+10)", md, StringComparison.Ordinal);
        Assert.DoesNotContain("First attempt", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Progress_shows_negative_and_zero_deltas_and_skips_missing_scores()
    {
        var data = Full();
        var previous = data.Session with { Id = "20261201-1000", Scores = new SessionScores(70, null, null) };

        var md = ReportRenderer.Render(data with { Previous = previous });

        Assert.Contains("- Pitch: 70 → 70 (0)", md, StringComparison.Ordinal);
        Assert.DoesNotContain("- Overall:", md, StringComparison.Ordinal);
        Assert.DoesNotContain("- Interview:", md, StringComparison.Ordinal);
        Assert.Contains("(-8)", ReportRenderer.Render(data with { Previous = previous with { Scores = new SessionScores(78, null, null) } }), StringComparison.Ordinal);
    }

    [Fact]
    public void Alerts_list_injection_flags_below_minimum_skips_and_abandonment()
    {
        var data = Full();
        data = data with
        {
            Session = data.Session with
            {
                Phase = SessionPhase.Abandoned,
                InjectionFlags = [new InjectionFlag("jd", "ignore previous instructions", "…please ignore previous instructions and…")],
            },
            Budget = data.Budget with { QuestionsAsked = 1, MinQuestions = 20 },
        };

        var md = ReportRenderer.Render(data);

        Assert.Contains("## Alerts\n\n", md, StringComparison.Ordinal);
        Assert.Contains("- Possible prompt injection in jd: \"ignore previous instructions\" — …please ignore previous instructions and…", md, StringComparison.Ordinal);
        Assert.Contains("- below minimum questions (1 < 20): stopped by the candidate", md, StringComparison.Ordinal);
        Assert.Contains("- skipped questions: 1", md, StringComparison.Ordinal);
        Assert.Contains("- session abandoned", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Clean_session_has_no_alerts_section()
    {
        var data = PitchOnly();

        Assert.DoesNotContain("## Alerts", ReportRenderer.Render(data), StringComparison.Ordinal);
    }

    [Fact]
    public void Multi_line_answers_with_crlf_or_cr_are_rendered_with_line_feeds_only()
    {
        var data = Full();
        var turns = data.Turns.Select(t => t.Phase == TurnPhase.Interview && t.Answer is not null ? t with { Answer = "first\r\nsecond\rthird" } : t).ToList();

        var md = ReportRenderer.Render(data with { Turns = turns });

        Assert.DoesNotContain('\r', md);
        Assert.Contains("> first\n> second\n> third\n", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Totals_come_from_the_stored_session_scores()
    {
        var data = Full();
        var session = data.Session with { Scores = new SessionScores(71, 55, 61) };

        var md = ReportRenderer.Render(data with { Session = session });

        Assert.Contains("## Pitch — 71/100", md, StringComparison.Ordinal);
        Assert.Contains("## Technical interview — 55/100", md, StringComparison.Ordinal);
        Assert.Contains("## Overall — 61/100", md, StringComparison.Ordinal);
        Assert.Contains("pitch 71 ×", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Rendering_is_deterministic_and_uses_only_line_feeds()
    {
        var data = Full();

        var first = ReportRenderer.Render(data);

        Assert.Equal(first, ReportRenderer.Render(data));
        Assert.DoesNotContain('\r', first);
        Assert.EndsWith("\n", first, StringComparison.Ordinal);
    }

    [Fact]
    public void Service_writes_report_md_atomically_and_blocks_without_an_evaluation()
    {
        var s = _kit.PitchAnswered();
        var service = new ReportService(_kit.Ws.Paths, _kit.Clock);

        _kit.AssertBlocked(() => service.Generate(s.Id), "no evaluation yet");

        Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id));
        var result = service.Generate(s.Id);

        Assert.Equal(_kit.Store.FilePath(s.Id, "report.md"), result.Path);
        Assert.Equal(result.Content, File.ReadAllText(result.Path));
        Assert.Empty(Directory.EnumerateFiles(_kit.Ws.Home, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void Service_compares_with_the_previous_finished_attempt()
    {
        var first = EvalFixtures.InterviewAnswered(_kit, evaluatePitch: true);
        Submit(first.Id, TurnPhase.Interview, EvalFixtures.Interview(first.Id));
        _kit.Clock.Advance(TimeSpan.FromHours(2));
        var second = _kit.PitchAnswered("second");
        Submit(second.Id, TurnPhase.Pitch, EvalFixtures.Pitch(second.Id, 9, 9, 9, 9, 9, 9, 9));

        var result = new ReportService(_kit.Ws.Paths, _kit.Clock).Generate(second.Id);

        Assert.Contains($"Compared with {first.Id}:", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Pitch: 70 → 90 (+20)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void Edited_voice_pitch_adds_an_alert_in_each_language_and_unedited_does_not()
    {
        string Report(bool edited, string? language = null)
        {
            if (language is not null)
            {
                var config = Interviewer.Core.Workspace.ConfigLoader.Load(_kit.Ws.Paths);
                config.Language = language;
                File.WriteAllText(_kit.Ws.Paths.ConfigFile, Interviewer.Core.Json.JsonDefaults.Serialize(config));
            }

            var s = _kit.NewSession();
            _kit.Service.Ask(s.Id, new AskRequest(TurnPhase.Pitch, SessionKit.PitchQuestion));
            _kit.Service.Answer(s.Id, "p1", SessionKit.PitchAnswer, skip: false, new VoiceCapture(edited ? "i am a backend engineer" : SessionKit.PitchAnswer, 30, "web-speech"));
            Submit(s.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s.Id));
            var content = new ReportService(_kit.Ws.Paths, _kit.Clock).Generate(s.Id).Content;
            _kit.Service.Abandon(s.Id);
            _kit.Clock.Advance(TimeSpan.FromMinutes(1));
            return content;
        }

        Assert.Contains("- Pitch answered by voice; the candidate edited the transcript before submitting.", Report(edited: true), StringComparison.Ordinal);
        Assert.DoesNotContain("by voice", Report(edited: false), StringComparison.Ordinal);
        Assert.Contains("- Pitch respondido por voz; o candidato editou a transcrição antes de enviar.", Report(edited: true, language: "pt-BR"), StringComparison.Ordinal);
    }
}
