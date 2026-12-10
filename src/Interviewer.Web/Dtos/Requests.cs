namespace Interviewer.Web.Dtos;

/// <summary>Body of PUT jd/extras and POST cv/text.</summary>
public sealed record TextRequest(string? Text);

public sealed record CreateSessionRequest(string? Label, bool Force);

/// <summary>
/// What the browser reports about a spoken pitch answer. There is deliberately no <c>edited</c> property: the Core computes
/// it, and an unknown property is rejected (400), so a client cannot claim an unedited transcript.
/// </summary>
public sealed record VoiceRequest(string? RawTranscript, int AudioSeconds, string? Engine);

public sealed record AnswerRequest(string? Text, bool Skip, VoiceRequest? Voice);
