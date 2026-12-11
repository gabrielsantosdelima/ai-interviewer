using Interviewer.Core.Sessions;
using Interviewer.Web.Dtos;
using Interviewer.Web.Jobs;
using Interviewer.Web.Judgment;
using Interviewer.Web.Sessions;

namespace Interviewer.Web.Endpoints;

/// <summary>The web interview: plan and next question are jobs (202 + events); stop skips the open question.</summary>
public static class InterviewEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/sessions/{id}/interview/plan", async (string id, HttpContext context, SessionService sessions, SessionLocks locks, IJudgmentGate gate, InterviewConductor conductor, JobRegistry jobs) =>
        {
            Api.RequireSession(sessions, id);
            using (await locks.AcquireAsync(id, context.RequestAborted))
            {
                conductor.CheckPlan(id);
            }

            gate.EnsureAvailable();

            var job = jobs.Start(id, "plan", (job, ct) => conductor.PlanAsync(job, id, ct));
            return Api.Accepted(new JobAccepted(job.Id));
        });

        api.MapPost("/sessions/{id}/interview/next", async (string id, HttpContext context, SessionService sessions, SessionLocks locks, IJudgmentGate gate, InterviewConductor conductor, JobRegistry jobs) =>
        {
            Api.RequireSession(sessions, id);
            using (await locks.AcquireAsync(id, context.RequestAborted))
            {
                conductor.CheckNext(id);
            }

            gate.EnsureAvailable();
            var job = jobs.Start(id, "question", (job, ct) => conductor.NextAsync(job, id, ct));
            return Api.Accepted(new JobAccepted(job.Id));
        });

        api.MapPost("/sessions/{id}/interview/stop", async (string id, HttpContext context, SessionService sessions, InterviewConductor conductor) =>
        {
            Api.RequireSession(sessions, id);
            await conductor.StopAsync(id, context.RequestAborted);
            return Api.Ok(new StopResponse(Api.Budget(sessions, id)));
        });
    }
}
