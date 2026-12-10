using System.Globalization;
using System.Text;
using Interviewer.Core.Budget;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Core.Text;
using Interviewer.Core.Workspace;

namespace Interviewer.Core.Reports;

/// <summary>One attempt in the history; also the `history --json` item shape (spec 6.2).</summary>
public sealed record HistoryEntry(
    string Id,
    string? Label,
    DateTimeOffset CreatedAt,
    SessionPhase Phase,
    int? PitchScore,
    int? InterviewScore,
    int? CombinedScore,
    int QuestionsAsked,
    double ActiveMinutes,
    string? WeakestCriterion);

/// <summary>The history of every non-abandoned attempt, oldest first, plus each attempt's minimum-question setting.</summary>
public sealed record HistoryData(IReadOnlyList<HistoryEntry> Entries, IReadOnlyDictionary<string, int> MinQuestions);

/// <summary>Builds the attempt history and renders me/HISTORY.md (spec 6.3). Deterministic: no clock is read.</summary>
public sealed class HistoryService(WorkspacePaths paths)
{
    private readonly SessionStore _store = new(paths);

    /// <summary>
    /// All sessions except abandoned ones, ordered by creation time. A session with an unreadable session.json,
    /// transcript or evaluation is skipped; its error message is added to <paramref name="unreadable"/> when given.
    /// </summary>
    public HistoryData Build(ICollection<string>? unreadable = null)
    {
        var rubric = RubricLoader.LoadEmbedded();
        var entries = new List<HistoryEntry>();
        var minimums = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var session in _store.List(unreadable).Where(s => s.Phase != SessionPhase.Abandoned))
        {
            try
            {
                var turns = _store.LoadTranscript(session.Id);
                var end = session.CompletedAt ?? session.LastActivityAt;
                var activeMinutes = Math.Round(BudgetCalculator.ActiveSeconds(session, session.CreatedAt, end) / 60.0, 1, MidpointRounding.AwayFromZero);
                entries.Add(new HistoryEntry(
                    session.Id,
                    session.Label,
                    session.CreatedAt,
                    session.Phase,
                    session.Scores.Pitch,
                    session.Scores.Interview,
                    session.Scores.Combined,
                    turns.Count(t => t.Phase == TurnPhase.Interview),
                    activeMinutes,
                    WeakestCriterion(session, rubric)));
                minimums[session.Id] = session.Budget.MinQuestions;
            }
            catch (InterviewerException ex)
            {
                unreadable?.Add(ex.Message);
            }
        }

        return new HistoryData(entries, minimums);
    }

    /// <summary>The last finished (done) session created before <paramref name="current"/>, or null.</summary>
    public static Session? PreviousCompleted(IReadOnlyList<Session> all, Session current) =>
        all.Where(s => s.Phase == SessionPhase.Done && s.Id != current.Id && IsBefore(s, current))
            .OrderBy(s => s.CreatedAt)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .LastOrDefault();

    private static bool IsBefore(Session a, Session b) =>
        a.CreatedAt < b.CreatedAt || (a.CreatedAt == b.CreatedAt && string.CompareOrdinal(a.Id, b.Id) < 0);

    /// <summary>
    /// The lowest-scored criterion of the interview evaluation (the pitch one when there is no interview evaluation);
    /// a tie goes to the first in rubric order. Null when the session has no evaluation.
    /// </summary>
    private string? WeakestCriterion(Session session, ScoringRubric rubric)
    {
        foreach (var phase in new[] { TurnPhase.Interview, TurnPhase.Pitch })
        {
            var evaluation = _store.LoadEvaluation(session.Id, phase);
            if (evaluation is null)
            {
                continue;
            }

            string? weakest = null;
            var lowest = int.MaxValue;
            foreach (var criterion in rubric.For(phase).Criteria)
            {
                var scored = evaluation.Criteria.FirstOrDefault(c => c.Id == criterion.Id);
                if (scored is not null && scored.Score < lowest)
                {
                    lowest = scored.Score;
                    weakest = criterion.Id;
                }
            }

            if (weakest is not null)
            {
                return weakest;
            }
        }

        return null;
    }

    /// <summary>The me/HISTORY.md markdown.</summary>
    public static string Render(HistoryData data, string language, TimeZoneInfo timeZone)
    {
        var sb = new StringBuilder();
        sb.Append("# ").Append(Strings.Get("history", language)).Append('\n');
        if (data.Entries.Count == 0)
        {
            sb.Append('\n').Append(Strings.Get("no_attempts", language)).Append('\n');
            return sb.ToString();
        }

        string[] headers =
        [
            Strings.Get("date", language), Strings.Get("id", language), Strings.Get("label", language),
            Strings.Get("overall", language), Strings.Get("delta", language),
            Strings.Get("pitch", language), Strings.Get("delta", language),
            Strings.Get("interview_short", language), Strings.Get("delta", language),
            Strings.Get("questions", language), Strings.Get("min", language), Strings.Get("weakest", language),
        ];
        sb.Append('\n').Append("| ").Append(string.Join(" | ", headers)).Append(" |\n");
        sb.Append('|').Append(string.Concat(Enumerable.Repeat(" --- |", headers.Length))).Append('\n');

        int? lastOverall = null, lastPitch = null, lastInterview = null;
        foreach (var e in data.Entries)
        {
            var date = TimeZoneInfo.ConvertTime(e.CreatedAt, timeZone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            string[] cells =
            [
                date, e.Id, e.Label ?? "—",
                Score(e.CombinedScore), Delta(lastOverall, e.CombinedScore),
                Score(e.PitchScore), Delta(lastPitch, e.PitchScore),
                Score(e.InterviewScore), Delta(lastInterview, e.InterviewScore),
                e.QuestionsAsked.ToString(CultureInfo.InvariantCulture),
                data.MinQuestions.TryGetValue(e.Id, out var min) ? min.ToString(CultureInfo.InvariantCulture) : "—",
                e.WeakestCriterion ?? "—",
            ];
            sb.Append("| ").Append(string.Join(" | ", cells.Select(Cell))).Append(" |\n");
            lastOverall = e.CombinedScore ?? lastOverall;
            lastPitch = e.PitchScore ?? lastPitch;
            lastInterview = e.InterviewScore ?? lastInterview;
        }

        var trends = new (string Key, IEnumerable<int?> Values)[]
        {
            ("overall", data.Entries.Select(e => e.CombinedScore)),
            ("pitch", data.Entries.Select(e => e.PitchScore)),
            ("interview_short", data.Entries.Select(e => e.InterviewScore)),
        };
        var lines = trends
            .Select(t => (t.Key, Scores: t.Values.Where(v => v is not null).Select(v => v!.Value.ToString(CultureInfo.InvariantCulture)).ToList()))
            .Where(t => t.Scores.Count > 0)
            .Select(t => $"{Strings.Get(t.Key, language)}: {string.Join(" → ", t.Scores)}")
            .ToList();
        if (lines.Count > 0)
        {
            sb.Append('\n').Append("## ").Append(Strings.Get("trend", language)).Append("\n\n");
            foreach (var line in lines)
            {
                sb.Append(line).Append("  \n");
            }
        }

        return sb.ToString();
    }

    /// <summary>"+5", "-3" or "0" against the last earlier score; an em dash when either side has no score.</summary>
    public static string Delta(int? previous, int? current) =>
        previous is { } p && current is { } c ? (c - p).ToString("+0;-0;0", CultureInfo.InvariantCulture) : "—";

    private static string Score(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "—";

    private static string Cell(string text) =>
        text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Replace('\r', ' ');
}
