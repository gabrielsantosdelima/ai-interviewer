using System.Text.Json.Nodes;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;

namespace Interviewer.Tests.Support;

/// <summary>Valid evaluation drafts built over a fixed transcript, for tests to mutate one rule at a time.</summary>
public static class EvalFixtures
{
    public const string Q1Answer = "Offsets are committed after processing, so a crash replays the message and consumers must be idempotent.";

    public const string Q3Answer = "That premise is wrong: Kafka only guarantees ordering within a partition, not across the whole topic.";

    public static IReadOnlyList<string> PitchIds { get; } = [.. RubricLoader.LoadEmbedded().Pitch.Criteria.Select(c => c.Id)];

    public static IReadOnlyList<string> InterviewIds { get; } = [.. RubricLoader.LoadEmbedded().Interview.Criteria.Select(c => c.Id)];

    public static JsonObject Ev(string source, string? turnId, string quote) =>
        new() { ["source"] = source, ["turnId"] = turnId, ["quote"] = quote };

    /// <summary>Valid pitch draft over <see cref="SessionKit.PitchAnswer"/>; scores in rubric order (default 7 each).</summary>
    public static JsonObject Pitch(string sessionId, params int[] scores)
    {
        var criteria = new JsonArray();
        for (var i = 0; i < PitchIds.Count; i++)
        {
            criteria.Add(Criterion(PitchIds[i], scores.Length > i ? scores[i] : 7, Ev("answer", "p1", "backend engineer with eight years")));
        }

        return new JsonObject
        {
            ["schemaVersion"] = 1,
            ["sessionId"] = sessionId,
            ["phase"] = "pitch",
            ["rubricVersion"] = "1",
            ["summary"] = "Short and clear, but no projects or outcomes.",
            ["criteria"] = criteria,
            ["inconsistencies"] = new JsonArray(),
            ["strengths"] = new JsonArray(new JsonObject
            {
                ["text"] = "States experience up front.",
                ["evidence"] = new JsonArray(Ev("answer", "p1", "eight years of experience")),
            }),
            ["improvements"] = new JsonArray(new JsonObject
            {
                ["issue"] = "No project or impact.",
                ["fix"] = "Name two projects with one number each.",
                ["evidence"] = new JsonArray(Ev("answer", "p1", "I am a backend engineer")),
            }),
        };
    }

    /// <summary>Valid interview draft over the transcript of <see cref="InterviewAnswered"/> (q1 answered, q2 skipped, q3 answered).</summary>
    public static JsonObject Interview(string sessionId, params int[] scores)
    {
        var criteria = new JsonArray();
        for (var i = 0; i < InterviewIds.Count; i++)
        {
            criteria.Add(Criterion(InterviewIds[i], scores.Length > i ? scores[i] : 6, Ev("answer", "q1", "committed after processing")));
        }

        return new JsonObject
        {
            ["schemaVersion"] = 1,
            ["sessionId"] = sessionId,
            ["phase"] = "interview",
            ["rubricVersion"] = "1",
            ["summary"] = "Correct on Kafka basics, pushed back on the trap, skipped Kubernetes.",
            ["criteria"] = criteria,
            ["inconsistencies"] = new JsonArray(),
            ["strengths"] = new JsonArray(new JsonObject
            {
                ["text"] = "Caught the ordering trap.",
                ["evidence"] = new JsonArray(Ev("answer", "q3", "ordering within a partition")),
            }),
            ["improvements"] = new JsonArray(new JsonObject
            {
                ["issue"] = "Idempotency named but not explained.",
                ["fix"] = "Explain how a dedup key or upsert makes the consumer idempotent.",
                ["evidence"] = new JsonArray(Ev("answer", "q1", "consumers must be idempotent")),
            }),
            ["perQuestion"] = new JsonArray(
                Question("q1", 7),
                Question("q2", 0),
                Question("q3", 8)),
        };
    }

    public static JsonObject Criterion(string id, int score, params JsonObject[] evidence) =>
        new()
        {
            ["id"] = id,
            ["score"] = score,
            ["justification"] = "Based on the quoted answer.",
            ["evidence"] = new JsonArray([.. evidence]),
        };

    public static JsonObject Question(string turnId, int score) =>
        new() { ["turnId"] = turnId, ["score"] = score, ["note"] = "Note.", ["betterAnswer"] = "A strong answer would add details." };

    /// <summary>Interview ready, q1 answered (kafka), q2 skipped (k8s), q3 answered (kafka trap). Pitch evaluated on request.</summary>
    public static Session InterviewAnswered(SessionKit kit, bool evaluatePitch = false, params int[] pitchScores)
    {
        var s = kit.PitchAnswered();
        if (evaluatePitch)
        {
            var result = kit.Evaluations.Submit(s.Id, TurnPhase.Pitch, Pitch(s.Id, pitchScores).ToJsonString(), dryRun: false, force: false);
            if (!result.Ok)
            {
                throw new InvalidOperationException(string.Join("\n", result.Issues));
            }
        }
        else
        {
            kit.SetPhase(s.Id, SessionPhase.AwaitingJd);
        }

        kit.Service.SetJd(s.Id, Fixtures.JdText);
        kit.Service.SetPlan(s.Id, Fixtures.PlanJson());
        kit.AskQ(s.Id, "kafka");
        kit.Service.Answer(s.Id, "q1", Q1Answer, skip: false);
        kit.AskQ(s.Id, "k8s");
        kit.Service.Answer(s.Id, "q2", null, skip: true);
        kit.AskQ(s.Id, "kafka", TurnKind.Trap, 3);
        kit.Service.Answer(s.Id, "q3", Q3Answer, skip: false);
        return kit.Service.Get(s.Id);
    }

    /// <summary>Runs the validator over the session as stored.</summary>
    public static IReadOnlyList<ValidationIssue> Validate(SessionKit kit, string id, TurnPhase phase, JsonNode json) =>
        Validate(kit, id, phase, json.ToJsonString());

    public static IReadOnlyList<ValidationIssue> Validate(SessionKit kit, string id, TurnPhase phase, string json)
    {
        var corpus = new EvaluationCorpus(
            kit.Store.LoadTranscript(id),
            kit.Store.ReadDoc(id, SessionStore.CvFileName)!,
            kit.Store.ReadDoc(id, SessionStore.JdFileName),
            kit.Store.ReadDoc(id, SessionStore.ExtrasFileName));
        return EvaluationValidator.Validate(json, phase, kit.Service.Get(id), RubricLoader.LoadEmbedded(), corpus).Issues;
    }
}
