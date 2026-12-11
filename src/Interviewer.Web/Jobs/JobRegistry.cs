using System.Collections.Concurrent;
using Interviewer.Web.Errors;

namespace Interviewer.Web.Jobs;

/// <summary>
/// In-memory jobs: at most one active job per session (another one is 409 <c>busy</c>), finished jobs kept for
/// <see cref="Retention"/> so a stream can reconnect, then forgotten (an unknown job is 404; the UI reloads the Core state).
/// </summary>
public sealed class JobRegistry(TimeProvider clock, IHostApplicationLifetime lifetime, ILogger<JobRegistry> logger)
{
    public static readonly TimeSpan Retention = TimeSpan.FromMinutes(30);

    private readonly ConcurrentDictionary<string, Job> _jobs = new(StringComparer.Ordinal);
    private readonly object _startGate = new();

    /// <summary>Starts <paramref name="work"/> in the background; its exceptions become the job's <c>error</c> event.</summary>
    public Job Start(string sessionId, string kind, Func<Job, CancellationToken, Task> work)
    {
        Job job;
        lock (_startGate)
        {
            Purge();
            if (_jobs.Values.FirstOrDefault(j => j.SessionId == sessionId && !j.IsFinished) is { } active)
            {
                throw ApiException.Busy(sessionId, active.Id);
            }

            job = new Job(Guid.NewGuid().ToString("N"), sessionId, kind, clock.GetUtcNow());
            _jobs[job.Id] = job;
        }

        job.Completion = Task.Run(() => RunAsync(job, work));
        return job;
    }

    public Job? Get(string jobId)
    {
        Purge();
        return _jobs.TryGetValue(jobId, out var job) ? job : null;
    }

    private async Task RunAsync(Job job, Func<Job, CancellationToken, Task> work)
    {
        try
        {
            job.Running();
            await work(job, lifetime.ApplicationStopping);
            job.Succeed(clock.GetUtcNow());
        }
        catch (Exception ex)
        {
            var problem = ProblemMapper.Map(ex);
            if (problem.Status >= StatusCodes.Status500InternalServerError && problem.Code is not ("timeout" or "judgment_unavailable"))
            {
                logger.LogError("Job {Job} ({Kind}) failed with {Type}", job.Id, job.Kind, ex.GetType().Name);
            }

            job.Fail(problem, clock.GetUtcNow());
        }
    }

    private void Purge()
    {
        var cutoff = clock.GetUtcNow() - Retention;
        foreach (var (id, job) in _jobs)
        {
            if (job.FinishedAt is { } finished && finished < cutoff)
            {
                _jobs.TryRemove(id, out _);
            }
        }
    }
}
