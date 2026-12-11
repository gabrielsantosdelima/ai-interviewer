using System.Text.Json;
using System.Text.Json.Serialization;
using Interviewer.Core.Workspace;

namespace Interviewer.Core.Sessions;

public enum SessionPhase
{
    Pitch,
    AwaitingJd,
    Interview,
    Done,
    Abandoned,
}

public enum TurnPhase
{
    Pitch,
    Interview,
}

public enum TurnKind
{
    Pitch,
    Concept,
    Practical,
    Trap,
    Challenge,
    FollowUp,
}

public enum PlanSource
{
    Jd,
    Extras,
    Cv,
}

public static class WireNames
{
    /// <summary>The snake_case name used in JSON and CLI output (AwaitingJd becomes awaiting_jd).</summary>
    public static string Of<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());
}

/// <summary>Reference to a document stored next to session.json.</summary>
public sealed record DocRef(string File, string Sha256, int Chars, DateTimeOffset AddedAt);

public sealed record Pause(DateTimeOffset From, DateTimeOffset To);

public sealed record InjectionFlag(string Source, string Term, string Snippet);

public sealed record SessionScores(int? Pitch, int? Interview, int? Combined);

/// <summary>me/sessions/&lt;id&gt;/session.json (spec 5.2).</summary>
public sealed record Session(
    int SchemaVersion,
    string Id,
    string? Label,
    DateTimeOffset CreatedAt,
    SessionPhase Phase,
    string Language,
    string RubricVersion,
    BudgetConfig Budget,
    ScoreWeights ScoreWeights,
    DocRef Cv,
    DocRef? Jd,
    DocRef? Extras,
    IReadOnlyList<InjectionFlag> InjectionFlags,
    DateTimeOffset? InterviewStartedAt,
    IReadOnlyList<Pause> Pauses,
    DateTimeOffset? PausedAt,
    DateTimeOffset LastActivityAt,
    SessionScores Scores,
    DateTimeOffset? CompletedAt)
{
    public const int CurrentSchemaVersion = 1;

    [JsonIgnore]
    public bool IsTerminal => Phase is SessionPhase.Done or SessionPhase.Abandoned;

    [JsonIgnore]
    public bool IsPaused => PausedAt is not null;
}

/// <summary>One question/answer exchange (spec 5.3).</summary>
public sealed record Turn(
    string Id,
    TurnPhase Phase,
    int Seq,
    TurnKind Kind,
    string Question,
    string? Topic,
    int? Difficulty,
    string? FollowUpOf,
    DateTimeOffset AskedAt,
    string? Answer,
    DateTimeOffset? AnsweredAt,
    bool Skipped,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TurnVoice? Voice = null)
{
    [JsonIgnore]
    public bool IsOpen => AnsweredAt is null;
}

/// <summary>
/// How a pitch answer was captured when it was spoken: the browser's raw transcription, the length of the recording and
/// whether the candidate edited the text before confirming it. Null (and not written) for typed answers.
/// </summary>
public sealed record TurnVoice(string RawTranscript, int AudioSeconds, string Engine, bool Edited);

public sealed record PlanTopic(string Id, string Name, PlanSource Source, int Priority);

/// <summary>me/sessions/&lt;id&gt;/plan.json (spec 5.4).</summary>
public sealed record InterviewPlan(int SchemaVersion, IReadOnlyList<PlanTopic> Topics)
{
    public const int CurrentSchemaVersion = 1;
}
