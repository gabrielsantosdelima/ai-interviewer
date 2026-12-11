using Interviewer.Web.Dtos;

namespace Interviewer.Web.Errors;

/// <summary>A failure that only the web layer can name (bad request body, unknown route, busy session...); the Core's own exceptions are mapped by <see cref="ProblemMapper"/>.</summary>
public sealed class ApiException(int status, string code, string detail, int exitCode, IReadOnlyList<ProblemIssue>? issues = null, string? sessionId = null)
    : Exception(detail)
{
    public int Status { get; } = status;

    public string Code { get; } = code;

    public int ExitCode { get; } = exitCode;

    public IReadOnlyList<ProblemIssue> Issues { get; } = issues ?? [];

    public string? SessionId { get; } = sessionId;

    public static ApiException BadRequest(string detail, IReadOnlyList<ProblemIssue>? issues = null) =>
        new(StatusCodes.Status400BadRequest, "bad_request", detail, Core.ExitCodes.Usage, issues);

    public static ApiException NotFound(string detail) =>
        new(StatusCodes.Status404NotFound, "not_found", detail, Core.ExitCodes.Error);

    public static ApiException TooLarge(string detail) =>
        new(StatusCodes.Status413PayloadTooLarge, "too_large", detail, Core.ExitCodes.Usage);

    public static ApiException UnsupportedMediaType(string detail) =>
        new(StatusCodes.Status415UnsupportedMediaType, "unsupported_media_type", detail, Core.ExitCodes.Usage);

    /// <summary>The judgment engine (claude, the local tool, the workspace inside the repository) cannot run; the rest of the app works.</summary>
    public static ApiException JudgmentUnavailable(string detail) =>
        new(StatusCodes.Status503ServiceUnavailable, "judgment_unavailable", detail, Core.ExitCodes.Error);

    /// <summary>The interviewer or the evaluator did not answer in time; its process tree was killed.</summary>
    public static ApiException Timeout(string detail) =>
        new(StatusCodes.Status504GatewayTimeout, "timeout", detail, Core.ExitCodes.Error);

    /// <summary>Another job (plan, question or evaluation) is still running for this session.</summary>
    public static ApiException Busy(string sessionId, string jobId) =>
        new(StatusCodes.Status409Conflict, "busy", $"session {sessionId} already has a running job ({jobId}); wait for it to finish", Core.ExitCodes.Blocked, sessionId: sessionId);

    /// <summary>The model kept proposing something the Core rejects (after the corrections), or failed outright.</summary>
    public static ApiException JudgmentFailed(string detail, IReadOnlyList<ProblemIssue>? issues = null) =>
        new(StatusCodes.Status422UnprocessableEntity, "validation", detail, Core.ExitCodes.Blocked, issues);

    public static ApiException PlanHidden(string sessionId) =>
        new(
            StatusCodes.Status403Forbidden,
            "plan_hidden",
            "the topic plan stays hidden until the session is done: it would reveal what the interview covers",
            Core.ExitCodes.Blocked,
            sessionId: sessionId);

    public static ApiException UnfinishedSession(string sessionId, string phase) =>
        new(
            StatusCodes.Status409Conflict,
            "unfinished_session",
            $"unfinished session {sessionId} (phase: {phase}); resume it, abandon it, or create a new one with force",
            Core.ExitCodes.Review,
            sessionId: sessionId);
}
