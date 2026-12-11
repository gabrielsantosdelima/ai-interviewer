using System.Text.Json;
using Interviewer.Web.Dtos;
using Interviewer.Web.Json;

namespace Interviewer.Web.Jobs;

public enum JobState
{
    Queued,
    Running,
    Succeeded,
    Failed,
}

/// <summary>One event of a job: a sequential id (the SSE <c>id:</c>), a name (the SSE <c>event:</c>) and its JSON data.</summary>
public sealed record JobEvent(long Id, string Event, JsonElement Data);

/// <summary>
/// A background piece of judgment work (plan, next question, evaluation) of one session. Events are kept in memory so a
/// reconnecting stream can replay them from <c>Last-Event-ID</c>.
/// </summary>
public sealed class Job(string id, string sessionId, string kind, DateTimeOffset createdAt)
{
    private readonly List<JobEvent> _events = [];
    private readonly object _gate = new();
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string Id { get; } = id;

    public string SessionId { get; } = sessionId;

    public string Kind { get; } = kind;

    public DateTimeOffset CreatedAt { get; } = createdAt;

    public JobState State { get; private set; } = JobState.Queued;

    public DateTimeOffset? FinishedAt { get; private set; }

    public bool IsFinished => State is JobState.Succeeded or JobState.Failed;

    /// <summary>The running work (completes when the job is finished); tests and shutdown wait on it.</summary>
    public Task Completion { get; internal set; } = Task.CompletedTask;

    public void Running() => Update(() => State = JobState.Running);

    public void Status(string stage, string message) => Emit("status", new StatusEvent(stage, message));

    public void Emit<T>(string name, T data) =>
        Update(() => _events.Add(new JobEvent(_events.Count + 1, name, JsonSerializer.SerializeToElement(data, WebJson.Info<T>()))));

    public void Succeed(DateTimeOffset now) => Update(() =>
    {
        State = JobState.Succeeded;
        FinishedAt = now;
    });

    /// <summary>Records the <c>error</c> event and ends the job.</summary>
    public void Fail(ApiProblem problem, DateTimeOffset now)
    {
        Emit("error", new ErrorEvent(problem.Code, problem.Detail, problem.Issues));
        Update(() =>
        {
            State = JobState.Failed;
            FinishedAt = now;
        });
    }

    /// <summary>Events after <paramref name="afterId"/>, whether the job is finished, and a task that completes on the next change.</summary>
    public (IReadOnlyList<JobEvent> Events, bool Finished, Task Changed) Read(long afterId)
    {
        lock (_gate)
        {
            return ([.. _events.Where(e => e.Id > afterId)], IsFinished, _changed.Task);
        }
    }

    public JobView View()
    {
        lock (_gate)
        {
            return new JobView(Id, SessionId, Kind, State, CreatedAt, FinishedAt, [.. _events]);
        }
    }

    private void Update(Action change)
    {
        TaskCompletionSource changed;
        lock (_gate)
        {
            change();
            changed = _changed;
            _changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        changed.TrySetResult();
    }
}
