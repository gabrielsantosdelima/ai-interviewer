using Interviewer.Core.Sessions;

namespace Interviewer.Core.Budget;

/// <summary>What the agent should do next. Stop means go to feedback (spec 6.3, Q6).</summary>
public enum BudgetVerdict
{
    Continue,
    WrapUp,
    Stop,
}

/// <summary>Speed of the interview against the time target.</summary>
public enum BudgetPace
{
    Ok,
    SpeedUp,
    OverTime,
}

/// <summary>Output of <see cref="BudgetCalculator.Compute"/>; also the `--json` shape of `budget` (spec 6.2).</summary>
public sealed record BudgetStatus(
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
    IReadOnlyList<string> UncoveredTopics,
    IReadOnlyDictionary<string, int> KindCounts);
