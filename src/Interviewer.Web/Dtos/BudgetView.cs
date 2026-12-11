using System.Text.Json.Serialization;
using Interviewer.Core.Budget;
using Interviewer.Core.Sessions;

namespace Interviewer.Web.Dtos;

/// <summary>
/// The budget as the browser may see it. The Core's <see cref="BudgetStatus"/> lists the plan topics not yet covered and
/// the count of questions per kind; while the session is not done that would reveal the hidden plan (the interview room
/// shows no plan, topic, kind or difficulty). Those two members are therefore absent from every response until the
/// session is <see cref="SessionPhase.Done"/>, when the plan itself is readable (<c>GET /sessions/{id}/plan</c>) and the
/// feedback screen may show them.
/// </summary>
/// <remarks>
/// Every HTTP response goes through <see cref="From"/>. The judgment host (interview agent, <c>next_question</c> message)
/// is not an HTTP client: it calls <c>SessionService.Budget</c> and gets the full <see cref="BudgetStatus"/> directly.
/// </remarks>
public sealed record BudgetView(
    string SessionId,
    SessionPhase Phase,
    bool Paused,
    int ElapsedSeconds,
    int TotalSeconds,
    int ReserveSeconds,
    int RemainingSeconds,
    int OverTargetSeconds,
    int QuestionsAsked,
    int QuestionsAnswered,
    int QuestionsSkipped,
    int AvgSecondsPerQuestion,
    int QuestionsThatFit,
    int ProjectedTotal,
    int MinQuestions,
    int MaxQuestions,
    BudgetVerdict Verdict,
    BudgetPace Pace,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? UncoveredTopics = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, int>? KindCounts = null)
{
    /// <summary>The web view of <paramref name="status"/>: plan-revealing members only when the session is done.</summary>
    public static BudgetView From(BudgetStatus status)
    {
        var done = status.Phase == SessionPhase.Done;
        return new BudgetView(
            status.SessionId,
            status.Phase,
            status.Paused,
            status.ElapsedSeconds,
            status.TotalSeconds,
            status.ReserveSeconds,
            status.RemainingSeconds,
            status.OverTargetSeconds,
            status.QuestionsAsked,
            status.QuestionsAnswered,
            status.QuestionsSkipped,
            status.AvgSecondsPerQuestion,
            status.QuestionsThatFit,
            status.ProjectedTotal,
            status.MinQuestions,
            status.MaxQuestions,
            status.Verdict,
            status.Pace,
            done ? status.UncoveredTopics : null,
            done ? status.KindCounts : null);
    }
}
