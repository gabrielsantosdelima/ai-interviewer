using Interviewer.Core.Budget;
using Interviewer.Core.Cv;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Rubric;
using Interviewer.Core.Safety;
using Interviewer.Core.Sessions;

namespace Interviewer.Web.Dtos;

public sealed record HealthResponse(string Version, string Workspace, string? RepoRoot);

public sealed record DoctorItem(string Id, bool Ok, string Message, string? Fix);

public sealed record WorkspaceInitResponse(IReadOnlyList<string> Created);

public sealed record CvResponse(CvMeta Meta, string Text);

public sealed record SessionEnvelope(Session Session);

public sealed record DocResponse(int Chars, bool Short, IReadOnlyList<InjectionHit> Hits);

public sealed record TurnEnvelope(Turn Turn);

public sealed record AnswerResponse(Turn Turn, int Words, int Seconds, BudgetView Budget);

/// <summary>A session with its budget as the browser may see it (<c>{session, budget}</c>).</summary>
public sealed record SessionState(Session Session, BudgetView Budget);

/// <summary>Name and weight of one rubric criterion, in the language of the session.</summary>
public sealed record CriterionInfo(string Id, string Name, int Weight);

/// <summary>A stored evaluation with the breakdown recomputed by the Core and the criterion names for the UI.</summary>
public sealed record EvaluationView(PhaseEvaluation Evaluation, ScoreBreakdown Score, IReadOnlyList<CriterionInfo> Criteria);

/// <summary>A history row: the Core entry, the attempt's minimum-question setting and the change against the last earlier score.</summary>
public sealed record HistoryRow(
    string Id,
    string? Label,
    DateTimeOffset CreatedAt,
    SessionPhase Phase,
    int? PitchScore,
    int? InterviewScore,
    int? CombinedScore,
    int QuestionsAsked,
    double ActiveMinutes,
    string? WeakestCriterion,
    int MinQuestions,
    int? OverallDelta,
    int? PitchDelta,
    int? InterviewDelta);

public sealed record TrendPoint(string Id, int Value);

public sealed record HistoryTrends(IReadOnlyList<TrendPoint> Overall, IReadOnlyList<TrendPoint> Pitch, IReadOnlyList<TrendPoint> Interview);

public sealed record HistoryResponse(IReadOnlyList<HistoryRow> Entries, HistoryTrends Trends, IReadOnlyList<string> Unreadable);

public sealed record RubricPhaseResponse(string Version, RubricScale Scale, string Phase, IReadOnlyList<RubricCriterion> Criteria);
