using Interviewer.Core.Sessions;

namespace Interviewer.Core.Rubric;

/// <summary>rubric/rubric.v1.json (spec 5.6), embedded in the Core.</summary>
public sealed record ScoringRubric(string Version, RubricScale Scale, RubricPhase Pitch, RubricPhase Interview)
{
    /// <summary>The criteria of one phase.</summary>
    public RubricPhase For(TurnPhase phase) => phase == TurnPhase.Pitch ? Pitch : Interview;
}

public sealed record RubricScale(int Min, int Max);

public sealed record RubricPhase(IReadOnlyList<RubricCriterion> Criteria);

/// <summary>One criterion. Name is keyed by language (en, pt-BR); Anchors by score ("0", "5", "10").</summary>
public sealed record RubricCriterion(
    string Id,
    IReadOnlyDictionary<string, string> Name,
    int Weight,
    string Description,
    IReadOnlyDictionary<string, string> Anchors)
{
    /// <summary>The name in <paramref name="language"/>, falling back to English.</summary>
    public string NameIn(string language) =>
        Name.TryGetValue(language, out var name) && !string.IsNullOrWhiteSpace(name) ? name
        : Name.TryGetValue("en", out var en) ? en
        : Id;
}
