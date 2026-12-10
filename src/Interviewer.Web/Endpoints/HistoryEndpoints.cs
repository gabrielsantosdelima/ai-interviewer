using Interviewer.Core.Reports;
using Interviewer.Web.Dtos;

namespace Interviewer.Web.Endpoints;

public static class HistoryEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        // Read-only: unlike the CLI `history`, this never writes me/HISTORY.md.
        api.MapGet("/history", (HistoryService history) =>
        {
            var unreadable = new List<string>();
            var data = history.Build(unreadable);
            int? lastOverall = null, lastPitch = null, lastInterview = null;
            var rows = new List<HistoryRow>(data.Entries.Count);
            foreach (var e in data.Entries)
            {
                rows.Add(new HistoryRow(
                    e.Id,
                    e.Label,
                    e.CreatedAt,
                    e.Phase,
                    e.PitchScore,
                    e.InterviewScore,
                    e.CombinedScore,
                    e.QuestionsAsked,
                    e.ActiveMinutes,
                    e.WeakestCriterion,
                    data.MinQuestions.TryGetValue(e.Id, out var min) ? min : 0,
                    Delta(lastOverall, e.CombinedScore),
                    Delta(lastPitch, e.PitchScore),
                    Delta(lastInterview, e.InterviewScore)));
                lastOverall = e.CombinedScore ?? lastOverall;
                lastPitch = e.PitchScore ?? lastPitch;
                lastInterview = e.InterviewScore ?? lastInterview;
            }

            var trends = new HistoryTrends(
                Points(data, e => e.CombinedScore),
                Points(data, e => e.PitchScore),
                Points(data, e => e.InterviewScore));
            return Api.Ok(new HistoryResponse(rows, trends, unreadable));
        });
    }

    /// <summary>The change against the last earlier score, as in the history table of the CLI (null when either side has none).</summary>
    private static int? Delta(int? previous, int? current) =>
        previous is { } p && current is { } c ? c - p : null;

    private static List<TrendPoint> Points(HistoryData data, Func<HistoryEntry, int?> score) =>
        [.. data.Entries.Where(e => score(e) is not null).Select(e => new TrendPoint(e.Id, score(e)!.Value))];
}
