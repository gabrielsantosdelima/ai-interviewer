using System.Globalization;
using System.Text;
using Interviewer.Core.Budget;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Core.Text;

namespace Interviewer.Core.Reports;

/// <summary>
/// Everything a report is rendered from. Budget is the session's budget status (frozen at CompletedAt for finished
/// sessions); Previous is the last finished attempt before this one (null for the first).
/// </summary>
public sealed record ReportData(
    Session Session,
    IReadOnlyList<Turn> Turns,
    InterviewPlan? Plan,
    PhaseEvaluation? Pitch,
    PhaseEvaluation? Interview,
    ScoringRubric Rubric,
    BudgetStatus Budget,
    Session? Previous,
    TimeZoneInfo TimeZone);

/// <summary>Renders report.md (spec 6.3) from data already computed: scores come from <see cref="ScoreCalculator"/>.</summary>
public static class ReportRenderer
{
    public static string Render(ReportData data)
    {
        var session = data.Session;
        var lang = session.Language;
        var sb = new StringBuilder();

        sb.Append("# ").Append(Strings.Get("attempt", lang)).Append(' ').Append(session.Id);
        if (!string.IsNullOrWhiteSpace(session.Label))
        {
            sb.Append(" — ").Append(Inline(session.Label));
        }

        sb.Append("\n\n").Append(Summary(data, lang)).Append('\n');

        var pitch = data.Pitch is null ? null : ScoreCalculator.Compute(data.Pitch, data.Rubric.Pitch);
        var interview = data.Interview is null ? null : ScoreCalculator.Compute(data.Interview, data.Rubric.Interview);

        // Totals come from the stored session scores (one source of truth with progress and history);
        // the per-criterion detail comes from the evaluation files.
        var pitchTotal = pitch is null ? (int?)null : session.Scores.Pitch ?? pitch.Total;
        var interviewTotal = interview is null ? (int?)null : session.Scores.Interview ?? interview.Total;
        if (pitchTotal is { } pt && interviewTotal is { } it)
        {
            var w = session.ScoreWeights;
            var combined = session.Scores.Combined ?? ScoreCalculator.Combined(pt, it, w)!.Value;
            sb.Append("\n## ").Append(Strings.Get("overall", lang)).Append(" — ").Append(combined).Append("/100\n\n");
            sb.Append(Strings.Get("pitch", lang).ToLowerInvariant()).Append(' ').Append(pt).Append(" × ").Append(w.Pitch).Append("% + ")
                .Append(Strings.Get("interview_short", lang).ToLowerInvariant()).Append(' ').Append(it).Append(" × ").Append(w.Interview).Append("%\n");
        }

        if (data.Pitch is not null && pitch is not null && pitchTotal is { } ptotal)
        {
            Phase(sb, data, data.Pitch, pitch, ptotal, "pitch", data.Rubric.Pitch, lang);
        }

        if (data.Interview is not null && interview is not null && interviewTotal is { } itotal)
        {
            Phase(sb, data, data.Interview, interview, itotal, "interview", data.Rubric.Interview, lang);
            TopicPlan(sb, data, lang);
            PerQuestion(sb, data, data.Interview, lang);
        }

        Progress(sb, data, pitchTotal, interviewTotal, lang);
        Alerts(sb, data, lang);
        return sb.ToString();
    }

    private static string Summary(ReportData data, string lang)
    {
        var b = data.Budget;
        var date = TimeZoneInfo.ConvertTime(data.Session.CreatedAt, data.TimeZone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var parts = new List<string>
        {
            date,
            $"{Strings.Get("active", lang)} {Clock(b.ElapsedSeconds)} / {Strings.Get("target", lang)} {Clock(b.TotalSeconds)}",
        };
        if (b.OverTargetSeconds > 0)
        {
            parts.Add($"+{Clock(b.OverTargetSeconds)} {Strings.Get("over_target", lang)}");
        }

        parts.Add($"{Strings.Get("questions", lang).ToLowerInvariant()} {b.QuestionsAsked} ({b.MinQuestions}–{b.MaxQuestions})");
        parts.Add($"{Strings.Get("rubric", lang)} v{data.Session.RubricVersion}");
        return string.Join(" · ", parts);
    }

    private static void Phase(StringBuilder sb, ReportData data, PhaseEvaluation evaluation, ScoreBreakdown score, int total, string key, RubricPhase rubric, string lang)
    {
        sb.Append("\n## ").Append(Strings.Get(key, lang)).Append(" — ").Append(total).Append("/100\n\n");
        sb.Append(Paragraph(evaluation.Summary)).Append('\n');

        var scored = evaluation.Criteria.ToDictionary(c => c.Id, StringComparer.Ordinal);
        sb.Append('\n').Append("| ").Append(string.Join(" | ", Headers(lang, "criterion", "weight", "score", "points", "justification"))).Append(" |\n");
        sb.Append("| --- | ---: | ---: | ---: | --- |\n");
        foreach (var criterion in rubric.Criteria)
        {
            var points = score.Criteria.First(p => p.Id == criterion.Id);
            var justification = scored.TryGetValue(criterion.Id, out var c) ? c.Justification : string.Empty;
            sb.Append("| ").Append(Cell(criterion.NameIn(lang))).Append(" | ").Append(criterion.Weight).Append(" | ")
                .Append(points.Score).Append("/10 | ").Append(points.Points.ToString("0.0", CultureInfo.InvariantCulture)).Append(" | ")
                .Append(Cell(justification)).Append(" |\n");
        }

        sb.Append("\n### ").Append(Strings.Get("evidence", lang)).Append('\n');
        foreach (var criterion in rubric.Criteria)
        {
            if (!scored.TryGetValue(criterion.Id, out var c))
            {
                continue;
            }

            sb.Append("\n**").Append(Inline(criterion.NameIn(lang))).Append("**\n\n");
            foreach (var e in c.Evidence)
            {
                sb.Append(QuoteLine(e)).Append('\n');
            }
        }

        if (evaluation.Inconsistencies.Count > 0)
        {
            sb.Append("\n### ").Append(Strings.Get("inconsistencies", lang)).Append('\n');
            foreach (var item in evaluation.Inconsistencies)
            {
                sb.Append("\n- **").Append(Inline(item.Claim)).Append("** (").Append(Strings.Get("severity", lang)).Append(": ").Append(WireNames.Of(item.Severity)).Append(")\n");
                foreach (var e in item.Evidence)
                {
                    sb.Append("  ").Append(QuoteLine(e)).Append('\n');
                }

                sb.Append("  ").Append(Strings.Get("clarifying", lang)).Append(": ").Append(Inline(item.ClarifyingQuestion)).Append('\n');
            }
        }

        if (evaluation.Strengths.Count > 0)
        {
            sb.Append("\n### ").Append(Strings.Get("strengths", lang)).Append('\n');
            foreach (var item in evaluation.Strengths)
            {
                sb.Append("\n- ").Append(Inline(item.Text)).Append('\n');
                foreach (var e in item.Evidence)
                {
                    sb.Append("  ").Append(QuoteLine(e)).Append('\n');
                }
            }
        }

        if (evaluation.Improvements.Count > 0)
        {
            sb.Append("\n### ").Append(Strings.Get("improvements", lang)).Append('\n');
            var n = 1;
            foreach (var item in evaluation.Improvements)
            {
                sb.Append('\n').Append(n++).Append(". **").Append(Inline(item.Issue)).Append("** → ").Append(Inline(item.Fix)).Append('\n');
                foreach (var e in item.Evidence)
                {
                    sb.Append("   ").Append(QuoteLine(e)).Append('\n');
                }
            }
        }
    }

    private static void TopicPlan(StringBuilder sb, ReportData data, string lang)
    {
        if (data.Plan is null || data.Plan.Topics.Count == 0)
        {
            return;
        }

        sb.Append("\n### ").Append(Strings.Get("topic_plan", lang)).Append("\n\n");
        sb.Append("| ").Append(string.Join(" | ", Headers(lang, "topic", "source", "priority", "questions"))).Append(" |\n");
        sb.Append("| --- | --- | ---: | ---: |\n");
        foreach (var topic in data.Plan.Topics)
        {
            var asked = data.Turns.Count(t => t.Phase == TurnPhase.Interview && t.Topic == topic.Id);
            sb.Append("| ").Append(Cell(topic.Name)).Append(" | ").Append(WireNames.Of(topic.Source)).Append(" | ")
                .Append(topic.Priority).Append(" | ").Append(asked).Append(" |\n");
        }
    }

    private static void PerQuestion(StringBuilder sb, ReportData data, PhaseEvaluation evaluation, string lang)
    {
        var turns = TranscriptRenderer.Select(data.Turns, TurnPhase.Interview);
        if (turns.Count == 0)
        {
            return;
        }

        var scores = evaluation.PerQuestion.ToDictionary(q => q.TurnId, StringComparer.Ordinal);
        sb.Append("\n### ").Append(Strings.Get("per_question", lang)).Append("\n\n");
        sb.Append("| # | ").Append(string.Join(" | ", Headers(lang, "topic", "kind", "difficulty", "time", "score"))).Append(" |\n");
        sb.Append("| --- | --- | --- | ---: | ---: | ---: |\n");
        foreach (var turn in turns)
        {
            var time = turn.AnsweredAt is { } answeredAt ? Clock(BudgetCalculator.ActiveSeconds(data.Session, turn.AskedAt, answeredAt)) : "—";
            sb.Append("| ").Append(Cell(turn.Id)).Append(" | ").Append(Cell(turn.Topic ?? "—")).Append(" | ").Append(WireNames.Of(turn.Kind)).Append(" | ")
                .Append(turn.Difficulty?.ToString(CultureInfo.InvariantCulture) ?? "—").Append(" | ").Append(time).Append(" | ")
                .Append(scores.TryGetValue(turn.Id, out var q) ? $"{q.Score}/10" : "—").Append(" |\n");
        }

        foreach (var turn in turns)
        {
            sb.Append("\n#### ").Append(turn.Id).Append('\n');
            sb.Append("\n**").Append(Strings.Get("question", lang)).Append(":** ").Append(Inline(turn.Question)).Append('\n');
            sb.Append("\n**").Append(Strings.Get("answer", lang)).Append(":** ");
            if (turn.Skipped)
            {
                sb.Append(Strings.Get("skipped", lang)).Append('\n');
            }
            else if (turn.Answer is null)
            {
                sb.Append("—\n");
            }
            else
            {
                sb.Append("\n\n");
                foreach (var line in Lf(turn.Answer).Split('\n'))
                {
                    sb.Append("> ").Append(line).Append('\n');
                }
            }

            if (scores.TryGetValue(turn.Id, out var q))
            {
                sb.Append("\n**").Append(Strings.Get("score", lang)).Append(":** ").Append(q.Score).Append("/10\n");
                sb.Append("\n**").Append(Strings.Get("note", lang)).Append(":** ").Append(Inline(q.Note)).Append('\n');
                sb.Append("\n**").Append(Strings.Get("better_answer", lang)).Append(":** ").Append(Inline(q.BetterAnswer)).Append('\n');
            }
        }
    }

    private static void Progress(StringBuilder sb, ReportData data, int? pitch, int? interview, string lang)
    {
        sb.Append("\n## ").Append(Strings.Get("progress", lang)).Append("\n\n");
        var previous = data.Previous;
        if (previous is null)
        {
            sb.Append(Strings.Get("first_attempt", lang)).Append('\n');
            return;
        }

        var combined = data.Session.Scores.Combined ?? (pitch is not null && interview is not null ? ScoreCalculator.Combined(pitch, interview, data.Session.ScoreWeights) : null);
        sb.Append(Strings.Get("compared_with", lang)).Append(' ').Append(previous.Id).Append(":\n\n");
        var any = false;
        foreach (var (key, before, now) in new (string, int?, int?)[]
        {
            ("overall", previous.Scores.Combined, combined),
            ("pitch", previous.Scores.Pitch, pitch),
            ("interview_short", previous.Scores.Interview, interview),
        })
        {
            if (before is { } b && now is { } n)
            {
                sb.Append("- ").Append(Strings.Get(key, lang)).Append(": ").Append(b).Append(" → ").Append(n).Append(" (")
                    .Append(HistoryService.Delta(b, n)).Append(")\n");
                any = true;
            }
        }

        if (!any)
        {
            sb.Append("—\n");
        }
    }

    private static void Alerts(StringBuilder sb, ReportData data, string lang)
    {
        var session = data.Session;
        var alerts = new List<string>();
        foreach (var flag in session.InjectionFlags)
        {
            alerts.Add($"{Strings.Get("alert_injection", lang)} {flag.Source}: \"{Inline(flag.Term)}\" — {Inline(flag.Snippet)}");
        }

        var b = data.Budget;
        if (data.Interview is not null && b.QuestionsAsked < b.MinQuestions)
        {
            alerts.Add($"{Strings.Get("alert_below_min", lang)} ({b.QuestionsAsked} < {b.MinQuestions}): {Strings.Get("alert_stopped", lang)}");
        }

        if (b.QuestionsSkipped > 0)
        {
            alerts.Add($"{Strings.Get("alert_skipped", lang)}: {b.QuestionsSkipped}");
        }

        if (data.Turns.Any(t => t.Voice is { Edited: true }))
        {
            alerts.Add(Strings.Get("alert_voice_edited", lang));
        }

        if (session.Phase == SessionPhase.Abandoned)
        {
            alerts.Add(Strings.Get("alert_abandoned", lang));
        }

        if (alerts.Count == 0)
        {
            return;
        }

        sb.Append("\n## ").Append(Strings.Get("alerts", lang)).Append("\n\n");
        foreach (var alert in alerts)
        {
            sb.Append("- ").Append(alert).Append('\n');
        }
    }

    private static string QuoteLine(Evidence e)
    {
        var from = e.Source switch
        {
            EvidenceSource.Answer => e.TurnId ?? "answer",
            EvidenceSource.Cv => "CV",
            EvidenceSource.Jd => "JD",
            _ => "extras",
        };
        return $"> \"{Inline(e.Quote)}\" — {from}";
    }

    private static IEnumerable<string> Headers(string lang, params string[] keys) => keys.Select(k => Strings.Get(k, lang));

    /// <summary>m:ss, minutes unbounded (same as the budget block).</summary>
    private static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

    /// <summary>Single line: line breaks become spaces.</summary>
    private static string Inline(string text) =>
        text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Replace('\r', ' ').Trim();

    private static string Paragraph(string text) => Lf(text).Trim();

    /// <summary>CRLF and lone CR become LF.</summary>
    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>Table cell: pipes escaped, line breaks become spaces.</summary>
    private static string Cell(string text) => Inline(text).Replace("|", "\\|", StringComparison.Ordinal);
}
