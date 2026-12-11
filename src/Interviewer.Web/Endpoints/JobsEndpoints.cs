using Interviewer.Web.Errors;
using Interviewer.Web.Jobs;

namespace Interviewer.Web.Endpoints;

/// <summary>Job snapshots and their event streams. An unknown (or expired) job is 404: the UI reloads the Core state.</summary>
public static class JobsEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/jobs/{jobId}", (string jobId, JobRegistry jobs) => Api.Ok(Find(jobs, jobId).View()));

        api.MapGet("/jobs/{jobId}/events", async (string jobId, HttpContext context, JobRegistry jobs) =>
        {
            var job = Find(jobs, jobId);
            await SseWriter.WriteAsync(context, job, context.RequestAborted);
        });
    }

    private static Job Find(JobRegistry jobs, string jobId) =>
        jobs.Get(jobId) ?? throw ApiException.NotFound($"job not found: {jobId} (finished jobs are kept for 30 minutes)");
}
