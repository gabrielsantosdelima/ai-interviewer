using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Text;

namespace Interviewer.Core.Sessions;

/// <summary>Validates a plan (spec 5.4). Collects every issue instead of stopping at the first.</summary>
public static partial class PlanValidator
{
    public const int MinTopics = 3;
    public const int MaxTopics = 15;
    public const int MaxNameChars = 80;
    public const int MinPriority = 1;
    public const int MaxPriority = 3;

    /// <summary>Wire names of PlanSource; plan.schema.json must list exactly these.</summary>
    public static IReadOnlyList<string> Sources { get; } = ["jd", "extras", "cv"];

    private static readonly string[] RootProperties = ["schemaVersion", "topics"];
    private static readonly string[] TopicProperties = ["id", "name", "source", "priority"];

    /// <summary>Questions this topic needs before it counts as covered: 2 for priority 1, 1 for priority 2 or extras, else 0.</summary>
    public static int Required(PlanTopic topic) =>
        topic.Priority == 1 ? 2 : topic.Priority == 2 || topic.Source == PlanSource.Extras ? 1 : 0;

    public static int RequiredQuestions(InterviewPlan plan) => plan.Topics.Sum(Required);

    /// <summary>Parses and validates plan JSON. The plan is non-null only when there are no issues.</summary>
    /// <param name="json">Plan text from the agent.</param>
    /// <param name="maxQuestions">Session budget maxQuestions.</param>
    /// <param name="hasExtras">True when the session has extras.md.</param>
    /// <param name="usedTopics">Topic ids already used by interview turns (they must survive a replacement).</param>
    public static (InterviewPlan? Plan, IReadOnlyList<ValidationIssue> Issues) Validate(
        string json,
        int maxQuestions,
        bool hasExtras,
        IReadOnlyCollection<string> usedTopics)
    {
        var issues = new List<ValidationIssue>();
        var plan = Parse(json, issues);
        if (plan is null)
        {
            return (null, issues);
        }

        // Parse already reported a wrong topic count, so only the cross-field rules are added here: one call lists every issue.
        issues.AddRange(CheckCrossFields(plan, maxQuestions, hasExtras, usedTopics));
        return issues.Count == 0 ? (plan, issues) : (null, issues);
    }

    /// <summary>All rules of 5.4 (topic count and cross-field rules) on an already parsed plan, e.g. the stored plan.</summary>
    public static IReadOnlyList<ValidationIssue> Check(
        InterviewPlan plan,
        int maxQuestions,
        bool hasExtras,
        IReadOnlyCollection<string> usedTopics)
    {
        var issues = new List<ValidationIssue>();
        CheckCount(plan.Topics.Count, issues);
        issues.AddRange(CheckCrossFields(plan, maxQuestions, hasExtras, usedTopics));
        return issues;
    }

    private static List<ValidationIssue> CheckCrossFields(
        InterviewPlan plan,
        int maxQuestions,
        bool hasExtras,
        IReadOnlyCollection<string> usedTopics)
    {
        var issues = new List<ValidationIssue>();
        var topics = plan.Topics;

        var firstIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < topics.Count; i++)
        {
            var t = topics[i];
            CheckTopicFields(t, $"topics[{i}]", issues);
            if (firstIndex.TryGetValue(t.Id, out var first))
            {
                issues.Add(new($"topics[{i}].id", $"duplicate id '{t.Id}' (also topics[{first}])"));
            }
            else
            {
                firstIndex[t.Id] = i;
            }
        }

        if (!topics.Any(t => t.Source == PlanSource.Jd))
        {
            issues.Add(new("topics", "needs at least one topic with source 'jd'"));
        }

        if (hasExtras && !topics.Any(t => t.Source == PlanSource.Extras))
        {
            issues.Add(new("topics", "this session has extras: add at least one topic with source 'extras'"));
        }

        var required = RequiredQuestions(plan);
        if (required > maxQuestions)
        {
            issues.Add(new(
                "topics",
                $"the topics need at least {required} questions (2 per priority-1 topic, 1 per priority-2 or extras topic) but maxQuestions is {maxQuestions}: remove topics or lower priorities"));
        }

        foreach (var used in usedTopics.Distinct(StringComparer.Ordinal))
        {
            if (!firstIndex.ContainsKey(used))
            {
                issues.Add(new("topics", $"topic '{used}' was already used by asked questions and must stay in the plan"));
            }
        }

        return issues;
    }

    private static InterviewPlan? Parse(string json, List<ValidationIssue> issues)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            issues.Add(new("$", $"invalid JSON: {ex.Message}"));
            return null;
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new("$", "must be a JSON object with schemaVersion and topics"));
                return null;
            }

            var before = issues.Count;
            var countIssues = 0;
            CheckProperties(root, "$", RootProperties, issues);

            if (!root.TryGetProperty("schemaVersion", out var version))
            {
                issues.Add(new("schemaVersion", "is required (must be 1)"));
            }
            else if (!IsInt(version, out var v) || v != InterviewPlan.CurrentSchemaVersion)
            {
                issues.Add(new("schemaVersion", $"must be {InterviewPlan.CurrentSchemaVersion}"));
            }

            var topics = new List<PlanTopic>();
            if (!root.TryGetProperty("topics", out var array))
            {
                issues.Add(new("topics", "is required (an array of topics)"));
            }
            else if (array.ValueKind != JsonValueKind.Array)
            {
                issues.Add(new("topics", "must be an array"));
            }
            else
            {
                // A wrong topic count alone still yields a plan, so the cross-field issues are reported in the same call.
                countIssues = CheckCount(array.GetArrayLength(), issues) ? 0 : 1;
                var index = 0;
                foreach (var item in array.EnumerateArray())
                {
                    var topic = ParseTopic(item, $"topics[{index}]", issues);
                    if (topic is not null)
                    {
                        topics.Add(topic);
                    }

                    index++;
                }
            }

            return issues.Count == before + countIssues ? new InterviewPlan(InterviewPlan.CurrentSchemaVersion, topics) : null;
        }
    }

    private static PlanTopic? ParseTopic(JsonElement item, string at, List<ValidationIssue> issues)
    {
        var before = issues.Count;
        if (item.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new(at, "must be an object with id, name, source and priority"));
            return null;
        }

        CheckProperties(item, at, TopicProperties, issues);
        var id = RequiredString(item, at, "id", issues);
        var name = RequiredString(item, at, "name", issues);
        var sourceText = RequiredString(item, at, "source", issues);
        var source = PlanSource.Jd;
        if (sourceText is not null)
        {
            var index = Sources.ToList().IndexOf(sourceText);
            if (index < 0)
            {
                issues.Add(new($"{at}.source", $"must be one of {string.Join(", ", Sources)} (got '{sourceText}')"));
            }
            else
            {
                source = (PlanSource)index;
            }
        }

        var priority = 0;
        var priorityOk = false;
        if (!item.TryGetProperty("priority", out var p))
        {
            issues.Add(new($"{at}.priority", $"is required ({MinPriority}-{MaxPriority})"));
        }
        else if (!(priorityOk = IsInt(p, out priority)))
        {
            issues.Add(new($"{at}.priority", $"must be an integer {MinPriority}-{MaxPriority} (got {p.GetRawText()})"));
        }

        if (id is null || name is null || !priorityOk)
        {
            return null;
        }

        // Value rules (pattern, length, range) are reported in the same pass as the type errors.
        var topic = new PlanTopic(id, TextNormalizer.ForStorage(name), source, priority);
        CheckTopicFields(topic, at, issues);
        return issues.Count == before ? topic : null;
    }

    /// <summary>Adds an issue when the count is out of range; returns true when the count is fine.</summary>
    private static bool CheckCount(int count, List<ValidationIssue> issues)
    {
        if (count is >= MinTopics and <= MaxTopics)
        {
            return true;
        }

        issues.Add(new("topics", $"must have {MinTopics}-{MaxTopics} topics (got {count})"));
        return false;
    }

    private static void CheckTopicFields(PlanTopic t, string at, List<ValidationIssue> issues)
    {
        if (!IdPattern().IsMatch(t.Id))
        {
            issues.Add(new($"{at}.id", $"'{t.Id}' is not a valid id: use lowercase letters, digits and '-', 1-40 chars, starting with a letter or digit"));
        }

        var name = t.Name.Trim();
        if (name.Length is 0 or > MaxNameChars)
        {
            issues.Add(new($"{at}.name", $"must be 1-{MaxNameChars} characters (got {name.Length})"));
        }

        if (t.Priority is < MinPriority or > MaxPriority)
        {
            issues.Add(new($"{at}.priority", $"must be {MinPriority}-{MaxPriority} (got {t.Priority})"));
        }
    }

    private static string? RequiredString(JsonElement obj, string at, string name, List<ValidationIssue> issues)
    {
        if (!obj.TryGetProperty(name, out var value))
        {
            issues.Add(new($"{at}.{name}", "is required"));
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            issues.Add(new($"{at}.{name}", "must be a string"));
            return null;
        }

        return value.GetString();
    }

    private static void CheckProperties(JsonElement obj, string at, string[] known, List<ValidationIssue> issues)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in obj.EnumerateObject())
        {
            var path = at == "$" ? property.Name : $"{at}.{property.Name}";
            if (!known.Contains(property.Name, StringComparer.Ordinal))
            {
                issues.Add(new(path, $"unknown property (allowed: {string.Join(", ", known)})"));
            }
            else if (!seen.Add(property.Name))
            {
                issues.Add(new(path, "duplicate property"));
            }
        }
    }

    private static bool IsInt(JsonElement element, out int value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number
            && int.TryParse(element.GetRawText(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{0,39}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();
}
