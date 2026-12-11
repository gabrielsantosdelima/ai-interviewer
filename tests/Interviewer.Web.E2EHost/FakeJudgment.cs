using System.Text.Json.Nodes;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Interviewer.Web.Judgment;

namespace Interviewer.Web.E2EHost;

/// <summary>Judgment always available: the browser tests never need claude.</summary>
public sealed class AvailableGate : IJudgmentGate
{
    public string? UnavailableReason => null;
}

/// <summary>The interviewer of the E2E host: a fixed plan, then three fixed questions, in order.</summary>
public sealed class ScriptedInterviewer(SessionStore store) : IInterviewerAgent
{
    private const string PlanJson =
        "{\"schemaVersion\":1,\"topics\":["
        + "{\"id\":\"kafka\",\"name\":\"Kafka consumers and partitions\",\"source\":\"jd\",\"priority\":1},"
        + "{\"id\":\"k8s\",\"name\":\"Kubernetes basics\",\"source\":\"jd\",\"priority\":3},"
        + "{\"id\":\"sql\",\"name\":\"PostgreSQL indexing\",\"source\":\"jd\",\"priority\":3},"
        + "{\"id\":\"outbox\",\"name\":\"Outbox claim from the CV\",\"source\":\"cv\",\"priority\":3}";

    private static readonly (string Text, string Kind, string Topic, int Difficulty)[] Questions =
    [
        ("How do you make a Kafka consumer safe to replay after a crash?", "concept", "kafka", 2),
        ("How would you roll out a new version of a service on Kubernetes without downtime?", "practical", "k8s", 2),
        ("Since Kafka keeps global ordering across a whole topic, how do you rely on it for payments?", "trap", "kafka", 3),
    ];

    private readonly object _gate = new();
    private int _replies;

    /// <summary>Forgets the conversation (a new test starts from the plan again).</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _replies = 0;
        }
    }

    public Task<string> SendAsync(string sessionId, string message, string? reconstruct, CancellationToken cancellationToken)
    {
        int index;
        lock (_gate)
        {
            index = _replies++;
        }

        if (index == 0)
        {
            var extras = store.ReadDoc(sessionId, SessionStore.ExtrasFileName) is null
                ? string.Empty
                : ",{\"id\":\"ddd\",\"name\":\"Team notes from the extras\",\"source\":\"extras\",\"priority\":3}";
            return Task.FromResult($"Here is the plan.\n```json\n{{\"type\":\"plan\",\"plan\":{PlanJson}{extras}]}}}}\n```");
        }

        var (text, kind, topic, difficulty) = Questions[Math.Min(index - 1, Questions.Length - 1)];
        return Task.FromResult(
            $"```json\n{{\"type\":\"question\",\"text\":\"{text}\",\"kind\":\"{kind}\",\"topic\":\"{topic}\",\"difficulty\":{difficulty},\"followUpOf\":null}}\n```");
    }

    public Task EndAsync(string sessionId) => Task.CompletedTask;
}

/// <summary>
/// The evaluator of the E2E host: writes a valid draft over the recorded transcript (quotes taken from the answers, the
/// skipped question scored 0), so the real Core validates it and computes every number.
/// </summary>
public sealed class ScriptedEvaluator(WorkspacePaths paths, SessionStore store) : IEvaluatorRunner
{
    public Task RunAsync(string sessionId, TurnPhase phase, IReadOnlyList<string>? issueLines, CancellationToken cancellationToken)
    {
        var turns = store.LoadTranscript(sessionId).Where(t => t.Phase == phase).ToList();
        var answered = turns.Where(t => !t.Skipped && t.Answer is not null).ToList();
        var first = answered[0];
        var quote = string.Join(' ', first.Answer!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(6));
        var rubric = RubricLoader.LoadEmbedded();
        var criteria = (phase == TurnPhase.Pitch ? rubric.Pitch : rubric.Interview).Criteria;
        var evidence = () => new JsonArray(new JsonObject { ["source"] = "answer", ["turnId"] = first.Id, ["quote"] = quote });

        var draft = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["sessionId"] = sessionId,
            ["phase"] = phase == TurnPhase.Pitch ? "pitch" : "interview",
            ["rubricVersion"] = "1",
            ["summary"] = phase == TurnPhase.Pitch ? "Clear opening, little about outcomes." : "Solid on the basics, one question skipped.",
            ["criteria"] = new JsonArray([.. criteria.Select((c, i) => (JsonNode)new JsonObject
            {
                ["id"] = c.Id,
                ["score"] = 6 + (i % 3),
                ["justification"] = "Based on the quoted answer.",
                ["evidence"] = evidence(),
            })]),
            ["inconsistencies"] = new JsonArray(),
            ["strengths"] = new JsonArray(new JsonObject { ["text"] = "Starts with the main point.", ["evidence"] = evidence() }),
            ["improvements"] = new JsonArray(new JsonObject
            {
                ["issue"] = "Few concrete numbers.",
                ["fix"] = "Add one measurable result per project.",
                ["evidence"] = evidence(),
            }),
        };
        if (phase == TurnPhase.Interview)
        {
            draft["perQuestion"] = new JsonArray([.. turns.Select(t => (JsonNode)new JsonObject
            {
                ["turnId"] = t.Id,
                ["score"] = t.Skipped ? 0 : 7,
                ["note"] = "Note.",
                ["betterAnswer"] = "A strong answer would add details.",
            })]);
        }

        File.WriteAllText(Path.Combine(paths.SessionDir(sessionId), EvaluationPipeline.DraftFileName(phase)), draft.ToJsonString());
        return Task.CompletedTask;
    }
}
