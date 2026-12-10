using Interviewer.Core.Budget;
using Interviewer.Core.Safety;

namespace Interviewer.Core.Sessions;

/// <summary>Shape of `session list --json` items.</summary>
public sealed record SessionSummary(string Id, string? Label, SessionPhase Phase, DateTimeOffset CreatedAt, SessionScores Scores);

/// <summary>Shape of `session show --json`: the session plus its computed budget.</summary>
public sealed record SessionShowReport(Session Session, BudgetStatus Budget);

/// <summary>Shape of `session jd|extras --json`.</summary>
public sealed record DocReport(string SessionId, string File, int Chars, bool Short, IReadOnlyList<InjectionHit> Hits);

/// <summary>Shape of `plan set --json`.</summary>
public sealed record PlanSetReport(InterviewPlan Plan, int RequiredQuestions, int MaxQuestions);

/// <summary>Shape of `turn ask --json`. Number counts interview questions (1 for the pitch).</summary>
public sealed record AskReport(string TurnId, TurnPhase Phase, int Number, int Max);

/// <summary>Shape of `turn answer --json`. Budget is set for interview turns and null for the pitch.</summary>
public sealed record AnswerReport(string TurnId, bool Skipped, int Words, int Seconds, BudgetStatus? Budget);
