using System.Text.Json;
using System.Text.RegularExpressions;
using Interviewer.Core.Sessions;

namespace Interviewer.Web.Judgment;

/// <summary>A question the interviewer proposes; the Core validates every field when the host records it.</summary>
public sealed record QuestionProposal(string Text, TurnKind Kind, string? Topic, int? Difficulty, string? FollowUpOf);

/// <summary>What the parser got from one reply: a plan (its raw JSON), a question, or the issues to send back as a correction.</summary>
public sealed record AgentReply(string? PlanJson, QuestionProposal? Question, IReadOnlyList<string> Issues)
{
    public bool Ok => Issues.Count == 0;

    public static AgentReply Fail(params string[] issues) => new(null, null, issues);
}

/// <summary>
/// Reads the protocol of <c>prompts/web-interviewer.md</c>: the last ```json block of the reply holds exactly one object,
/// <c>{"type":"plan","plan":{...}}</c> or <c>{"type":"question",...}</c>. Anything else becomes issue lines for a correction.
/// </summary>
public static partial class AgentReplyParser
{
    public static AgentReply Parse(string? reply, string expectedType)
    {
        var blocks = JsonBlock().Matches(reply ?? string.Empty);
        if (blocks.Count == 0)
        {
            return AgentReply.Fail("reply: no ```json block found; end the reply with exactly one ```json block");
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(blocks[^1].Groups[1].Value);
        }
        catch (JsonException ex)
        {
            return AgentReply.Fail($"reply: the last ```json block is not valid JSON ({ex.Message})");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return AgentReply.Fail("reply: the ```json block must hold one object");
            }

            var type = root.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            if (type != expectedType)
            {
                return AgentReply.Fail($"type: expected \"{expectedType}\" (got {(type is null ? "nothing" : $"\"{type}\"")})");
            }

            return type == "plan" ? ParsePlan(root) : ParseQuestion(root);
        }
    }

    private static AgentReply ParsePlan(JsonElement root) =>
        root.TryGetProperty("plan", out var plan) && plan.ValueKind == JsonValueKind.Object
            ? new AgentReply(plan.GetRawText(), null, [])
            : AgentReply.Fail("plan: required, an object following `interviewer schema plan`");

    private static AgentReply ParseQuestion(JsonElement root)
    {
        var issues = new List<string>();
        var text = String(root, "text");
        if (string.IsNullOrWhiteSpace(text))
        {
            issues.Add("text: required, the question");
        }

        var kindText = String(root, "kind");
        TurnKind? kind = kindText switch
        {
            "concept" => TurnKind.Concept,
            "practical" => TurnKind.Practical,
            "trap" => TurnKind.Trap,
            "challenge" => TurnKind.Challenge,
            "follow_up" => TurnKind.FollowUp,
            _ => null,
        };
        if (kind is null)
        {
            issues.Add($"kind: must be concept, practical, trap, challenge or follow_up (got {kindText ?? "nothing"})");
        }

        int? difficulty = null;
        if (root.TryGetProperty("difficulty", out var d))
        {
            if (d.ValueKind == JsonValueKind.Number && d.TryGetInt32(out var value))
            {
                difficulty = value;
            }
            else
            {
                issues.Add("difficulty: must be an integer 1-5");
            }
        }

        return issues.Count > 0
            ? new AgentReply(null, null, issues)
            : new AgentReply(null, new QuestionProposal(text!, kind!.Value, String(root, "topic"), difficulty, String(root, "followUpOf")), []);
    }

    private static string? String(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    [GeneratedRegex(@"```json[ \t]*\r?\n(.*?)```", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex JsonBlock();
}
