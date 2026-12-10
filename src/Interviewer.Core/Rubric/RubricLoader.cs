using System.Text.Json;
using System.Text.RegularExpressions;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Json;
using Interviewer.Core.Workspace;

namespace Interviewer.Core.Rubric;

/// <summary>Loads and validates the scoring rubric (spec 5.6).</summary>
public static partial class RubricLoader
{
    public const string EmbeddedName = "rubric.v1.json";
    public const int WeightSum = 100;

    /// <summary>The only supported score scale (spec 5.5 scores 0-10; spec 5.7 divides by 10).</summary>
    public const int ScaleMin = 0;

    public const int ScaleMax = 10;

    /// <summary>Score anchors every criterion must describe.</summary>
    public static IReadOnlyList<string> RequiredAnchors { get; } = ["0", "5", "10"];

    /// <summary>Languages every criterion name must be given in.</summary>
    public static IReadOnlyList<string> RequiredLanguages { get; } = ConfigLoader.Languages;

    private static ScoringRubric? _embedded;

    /// <summary>The embedded rubric; a missing or invalid one is an error (exit 1) naming every issue.</summary>
    public static ScoringRubric LoadEmbedded()
    {
        if (_embedded is { } cached)
        {
            return cached;
        }

        var rubric = Parse(EmbeddedResources.ReadText(EmbeddedName), EmbeddedName);
        var issues = Validate(rubric);
        if (issues.Count > 0)
        {
            throw new InterviewerException(
                $"{EmbeddedName}: invalid rubric:{Environment.NewLine}  - {string.Join(Environment.NewLine + "  - ", issues)}");
        }

        _embedded = rubric;
        return rubric;
    }

    /// <summary>Deserializes rubric JSON (unknown fields are rejected); malformed JSON is an error (exit 1).</summary>
    public static ScoringRubric Parse(string json, string source)
    {
        try
        {
            return JsonDefaults.Deserialize<ScoringRubric>(json)
                ?? throw new InterviewerException($"{source}: rubric must be a JSON object");
        }
        catch (JsonException ex)
        {
            throw new InterviewerException($"{source}: invalid rubric JSON at {ex.Path ?? "$"}: {ex.Message}");
        }
    }

    /// <summary>All rules of 5.6: integer weights &gt; 0 summing to 100 per phase, unique ids, anchors and names present.</summary>
    public static IReadOnlyList<ValidationIssue> Validate(ScoringRubric rubric)
    {
        var issues = new List<ValidationIssue>();
        if (string.IsNullOrWhiteSpace(rubric.Version))
        {
            issues.Add(new("version", "is required"));
        }

        if (rubric.Scale is null)
        {
            issues.Add(new("scale", "is required ({ \"min\": 0, \"max\": 10 })"));
        }
        else if (rubric.Scale.Min != ScaleMin || rubric.Scale.Max != ScaleMax)
        {
            // Spec 5.5/5.7: scores are integers 0-10 and the total divides by 10, so the scale is fixed.
            issues.Add(new("scale", $"must be {ScaleMin}-{ScaleMax} (got {rubric.Scale.Min}-{rubric.Scale.Max})"));
        }

        ValidatePhase(rubric.Pitch, "pitch", issues);
        ValidatePhase(rubric.Interview, "interview", issues);
        return issues;
    }

    private static void ValidatePhase(RubricPhase? phase, string at, List<ValidationIssue> issues)
    {
        if (phase?.Criteria is not { Count: > 0 } criteria)
        {
            issues.Add(new($"{at}.criteria", "needs at least one criterion"));
            return;
        }

        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var sum = 0;
        for (var i = 0; i < criteria.Count; i++)
        {
            var c = criteria[i];
            var path = $"{at}.criteria[{i}]";
            if (c is null)
            {
                issues.Add(new(path, "must be an object"));
                continue;
            }

            if (c.Id is null || !IdPattern().IsMatch(c.Id))
            {
                issues.Add(new($"{path}.id", $"'{c.Id}' is not a valid id: use lowercase letters and '_'"));
            }
            else if (seen.TryGetValue(c.Id, out var first))
            {
                issues.Add(new($"{path}.id", $"duplicate id '{c.Id}' (also {at}.criteria[{first}])"));
            }
            else
            {
                seen[c.Id] = i;
            }

            if (c.Weight <= 0)
            {
                issues.Add(new($"{path}.weight", $"must be an integer > 0 (got {c.Weight})"));
            }

            sum += c.Weight;
            if (string.IsNullOrWhiteSpace(c.Description))
            {
                issues.Add(new($"{path}.description", "is required"));
            }

            foreach (var language in RequiredLanguages)
            {
                if (c.Name is null || !c.Name.TryGetValue(language, out var name) || string.IsNullOrWhiteSpace(name))
                {
                    issues.Add(new($"{path}.name", $"needs a name in '{language}' (languages: {string.Join(", ", RequiredLanguages)})"));
                }
            }

            foreach (var anchor in RequiredAnchors)
            {
                if (c.Anchors is null || !c.Anchors.TryGetValue(anchor, out var text) || string.IsNullOrWhiteSpace(text))
                {
                    issues.Add(new($"{path}.anchors", $"needs anchor \"{anchor}\" (anchors: {string.Join(", ", RequiredAnchors)})"));
                }
            }
        }

        if (sum != WeightSum)
        {
            issues.Add(new($"{at}.criteria", $"weights must sum to exactly {WeightSum} (got {sum})"));
        }
    }

    [GeneratedRegex("^[a-z_]+\\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();
}
