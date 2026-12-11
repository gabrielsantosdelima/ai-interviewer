namespace Interviewer.Web.Dtos;

/// <summary>One validation finding: where (a JSON path such as budget.totalMinutes) and what.</summary>
public sealed record ProblemIssue(string Path, string Message);

/// <summary>Problem Details (RFC 9457) body of every error response, plus the stable <c>code</c> and the Core <c>exitCode</c>.</summary>
public sealed record ApiProblem(
    string Type,
    string Title,
    int Status,
    string Detail,
    string Code,
    int ExitCode,
    IReadOnlyList<ProblemIssue> Issues,
    string? SessionId = null);
