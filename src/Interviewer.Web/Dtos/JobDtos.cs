using Interviewer.Core.Sessions;
using Interviewer.Web.Jobs;

namespace Interviewer.Web.Dtos;

/// <summary>202 body of the routes that start a job.</summary>
public sealed record JobAccepted(string JobId);

/// <summary>Body of POST /sessions/{id}/evaluate.</summary>
public sealed record EvaluateRequest(string? Phase);

/// <summary>Snapshot of a job (GET /jobs/{jobId}).</summary>
public sealed record JobView(
    string Id,
    string SessionId,
    string Kind,
    JobState State,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    IReadOnlyList<JobEvent> Events);

/// <summary>SSE <c>status</c>: stage is planning, thinking, correcting, evaluating, validating, retrying or reporting.</summary>
public sealed record StatusEvent(string Stage, string Message);

/// <summary>SSE <c>question</c>: sent only after the turn is in transcript.json.</summary>
public sealed record QuestionEvent(Turn Turn, int Number, int Max);

/// <summary>SSE <c>plan</c>: how many topics, never the topics (the plan stays hidden).</summary>
public sealed record PlanEvent(int TopicsCount);

/// <summary>SSE <c>result</c>: the Core's scores after the evaluation was saved.</summary>
public sealed record ResultEvent(string Phase, int? Score, int? Combined);

/// <summary>SSE <c>error</c>: the Problem Details code, detail and issues of the failure.</summary>
public sealed record ErrorEvent(string Code, string Detail, IReadOnlyList<ProblemIssue> Issues);

/// <summary>Body of POST /sessions/{id}/interview/stop.</summary>
public sealed record StopResponse(BudgetView Budget);
