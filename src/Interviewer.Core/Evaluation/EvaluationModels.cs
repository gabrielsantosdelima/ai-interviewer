using Interviewer.Core.Sessions;

namespace Interviewer.Core.Evaluation;

/// <summary>One validation finding: where (a JSON path such as topics[2].id) and what.</summary>
public sealed record ValidationIssue(string Path, string Message)
{
    public override string ToString() => $"{Path}: {Message}";
}

public enum EvidenceSource
{
    Answer,
    Cv,
    Jd,
    Extras,
}

public enum Severity
{
    Low,
    Medium,
    High,
}

/// <summary>A literal quote. TurnId is set only for answers.</summary>
public sealed record Evidence(EvidenceSource Source, string? TurnId, string Quote);

public sealed record CriterionScore(string Id, int Score, string Justification, IReadOnlyList<Evidence> Evidence);

public sealed record Inconsistency(string Claim, Severity Severity, IReadOnlyList<Evidence> Evidence, string ClarifyingQuestion);

public sealed record Strength(string Text, IReadOnlyList<Evidence> Evidence);

public sealed record Improvement(string Issue, string Fix, IReadOnlyList<Evidence> Evidence);

public sealed record QuestionScore(string TurnId, int Score, string Note, string BetterAnswer);

/// <summary>
/// evaluation.&lt;phase&gt;.json (spec 5.5). There is deliberately no total: the CLI computes every score
/// (<see cref="ScoreCalculator"/>). Named PhaseEvaluation so it does not clash with this namespace.
/// </summary>
public sealed record PhaseEvaluation(
    int SchemaVersion,
    string SessionId,
    TurnPhase Phase,
    string RubricVersion,
    string Summary,
    IReadOnlyList<CriterionScore> Criteria,
    IReadOnlyList<Inconsistency> Inconsistencies,
    IReadOnlyList<Strength> Strengths,
    IReadOnlyList<Improvement> Improvements,
    IReadOnlyList<QuestionScore> PerQuestion)
{
    public const int CurrentSchemaVersion = 1;
}

/// <summary>Everything a quote may come from: the session's turns and documents (jd/extras null when absent).</summary>
public sealed record EvaluationCorpus(IReadOnlyList<Turn> Turns, string Cv, string? Jd, string? Extras);

/// <summary>Points of one criterion: Weight × Score / 10 (spec 5.7).</summary>
public sealed record CriterionPoints(string Id, int Weight, int Score, decimal Points);

/// <summary>The computed 0-100 total of one phase and the points per criterion, in rubric order.</summary>
public sealed record ScoreBreakdown(int Total, IReadOnlyList<CriterionPoints> Criteria);

/// <summary>Shape of `eval submit --json`. Scores are the session scores after the submit (or as they would be, on a dry run).</summary>
public sealed record EvalSubmitReport(
    string SessionId,
    TurnPhase Phase,
    bool Ok,
    bool DryRun,
    int? Total,
    IReadOnlyList<CriterionPoints> Criteria,
    IReadOnlyList<ValidationIssue> Issues,
    SessionScores? Scores,
    SessionPhase? SessionPhase);
