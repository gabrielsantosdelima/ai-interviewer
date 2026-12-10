using System.Text.Json;
using System.Text.RegularExpressions;
using Interviewer.Core;
using Interviewer.Web.Dtos;
using Interviewer.Web.Json;

namespace Interviewer.Web.Errors;

/// <summary>Maps the Core's exceptions (and the web layer's <see cref="ApiException"/>) to Problem Details responses (spec 3.3).</summary>
public static partial class ProblemMapper
{
    public const string ContentType = "application/problem+json";

    private static readonly string[] NotFoundPrefixes = ["session not found:", "file not found:", "config not found:"];

    public static ApiProblem Map(Exception ex) => ex switch
    {
        ApiException a => Build(a.Status, a.Code, a.Message, a.ExitCode, a.Issues, a.SessionId),
        UsageException u => Build(StatusCodes.Status400BadRequest, "usage", u.Message, u.ExitCode),
        BlockedException { Details.Count: > 0 } b =>
            Build(StatusCodes.Status422UnprocessableEntity, "validation", b.Message, b.ExitCode, ToIssues(b.Details)),
        BlockedException b => Build(StatusCodes.Status409Conflict, "blocked", b.Message, b.ExitCode),
        InterviewerException { ExitCode: ExitCodes.Review } r => Build(StatusCodes.Status409Conflict, "review", r.Message, r.ExitCode),
        InterviewerException i when NotFoundPrefixes.Any(p => i.Message.StartsWith(p, StringComparison.Ordinal)) =>
            Build(StatusCodes.Status404NotFound, "not_found", i.Message, i.ExitCode),
        InterviewerException i => Build(StatusCodes.Status500InternalServerError, "workspace_error", i.Message, i.ExitCode),
        BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } =>
            Build(StatusCodes.Status413PayloadTooLarge, "too_large", "the request body is too large", ExitCodes.Usage),
        BadHttpRequestException { StatusCode: StatusCodes.Status415UnsupportedMediaType } =>
            Build(StatusCodes.Status415UnsupportedMediaType, "unsupported_media_type", "unsupported content type", ExitCodes.Usage),
        BadHttpRequestException => Build(StatusCodes.Status400BadRequest, "bad_request", "malformed request", ExitCodes.Usage),
        JsonException j => Build(StatusCodes.Status400BadRequest, "bad_request", "malformed JSON body", ExitCodes.Usage, [new ProblemIssue(JsonPath(j), Clean(j.Message))]),
        InvalidDataException => Build(StatusCodes.Status400BadRequest, "bad_request", "malformed multipart body", ExitCodes.Usage),
        _ => Build(StatusCodes.Status500InternalServerError, "internal_error", "unexpected error; see the host log", ExitCodes.Error),
    };

    public static IResult ToResult(ApiProblem problem) =>
        Results.Json(problem, WebJson.Info<ApiProblem>(), ContentType, problem.Status);

    /// <summary>Writes the problem unless the response already started.</summary>
    public static async Task WriteAsync(HttpContext context, ApiProblem problem)
    {
        context.Response.StatusCode = problem.Status;
        context.Response.ContentType = ContentType;
        await System.Text.Json.JsonSerializer.SerializeAsync(context.Response.Body, problem, WebJson.Info<ApiProblem>(), context.RequestAborted);
    }

    public static ApiProblem Build(int status, string code, string detail, int exitCode, IReadOnlyList<ProblemIssue>? issues = null, string? sessionId = null) =>
        new($"urn:ai-interviewer:problem:{code}", Title(status), status, detail, code, exitCode, issues ?? [], sessionId);

    /// <summary>Core issue lines are "path: message"; a line without a path keeps an empty path.</summary>
    public static IReadOnlyList<ProblemIssue> ToIssues(IReadOnlyList<string> lines) =>
        [.. lines.Select(line =>
        {
            var split = line.IndexOf(": ", StringComparison.Ordinal);
            return split > 0 && !line.AsSpan(0, split).ContainsAny(' ', '\t')
                ? new ProblemIssue(line[..split], line[(split + 2)..])
                : new ProblemIssue(string.Empty, line);
        })];

    /// <summary>The JSON path of a serializer error, without the leading "$." (empty for the root).</summary>
    public static string JsonPath(JsonException ex)
    {
        var path = ex.Path ?? string.Empty;
        path = path.StartsWith("$.", StringComparison.Ordinal) ? path[2..] : path == "$" ? string.Empty : path;
        var unmapped = UnmappedMember().Match(ex.Message);
        if (unmapped.Success)
        {
            // Depending on the runtime the path already ends with the unknown property: add it only when it does not.
            var name = unmapped.Groups[1].Value;
            if (path != name && !path.EndsWith("." + name, StringComparison.Ordinal))
            {
                path = path.Length == 0 ? name : $"{path}.{name}";
            }
        }

        return path;
    }

    /// <summary>The serializer message without its trailing "Path: ... | LineNumber: ..." location.</summary>
    public static string Clean(string message) => LocationSuffix().Replace(message, string.Empty).Trim();

    private static string Title(int status) => status switch
    {
        400 => "Bad Request",
        403 => "Forbidden",
        404 => "Not Found",
        409 => "Conflict",
        413 => "Payload Too Large",
        415 => "Unsupported Media Type",
        422 => "Unprocessable Content",
        503 => "Service Unavailable",
        504 => "Gateway Timeout",
        _ => status >= 500 ? "Internal Server Error" : "Error",
    };

    [GeneratedRegex(@"JSON property '([^']+)' could not be mapped", RegexOptions.CultureInvariant)]
    private static partial Regex UnmappedMember();

    [GeneratedRegex(@"\s*Path:.*$", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex LocationSuffix();
}
