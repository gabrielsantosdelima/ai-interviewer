using Interviewer.Core.Evaluation;
using Interviewer.Core.Reports;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Web.Dtos;
using Interviewer.Web.Errors;
using Interviewer.Web.Http;
using Interviewer.Web.Jobs;
using Interviewer.Web.Judgment;
using Interviewer.Web.Sessions;

namespace Interviewer.Web.Endpoints;

/// <summary>Stored evaluations, the report and the rubric. Scores are only read from the Core, never computed here.</summary>
public static class EvaluationEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/sessions/{id}/evaluation/{phase}", (string id, string phase, SessionService sessions) =>
        {
            var turnPhase = Api.ParsePhase(phase);
            Api.RequireSession(sessions, id);
            var session = sessions.Get(id);
            var evaluation = sessions.Store.LoadEvaluation(id, turnPhase)
                ?? throw ApiException.NotFound($"the {phase} of session {id} is not evaluated yet");
            var rubric = RubricLoader.LoadEmbedded().For(turnPhase);
            return Api.Ok(new EvaluationView(
                evaluation,
                ScoreCalculator.Compute(evaluation, rubric),
                [.. rubric.Criteria.Select(c => new CriterionInfo(c.Id, c.NameIn(session.Language), c.Weight))]));
        });

        // Rendering the report is deterministic and idempotent (the CLI `report` does the same), so it is always fresh.
        api.MapGet("/sessions/{id}/report", async (string id, HttpContext context, SessionService sessions, ReportService reports, SessionLocks locks) =>
        {
            Api.RequireSession(sessions, id);
            using var lease = await locks.AcquireAsync(id, context.RequestAborted);
            return Api.Ok(reports.Generate(id));
        });

        api.MapPost("/sessions/{id}/evaluate", async (string id, HttpContext context, SessionService sessions, SessionLocks locks, IJudgmentGate gate, EvaluationPipeline pipeline, JobRegistry jobs) =>
        {
            var body = await RequestBody.ReadJsonAsync<EvaluateRequest>(context);
            var phase = Api.ParsePhase(body.Phase);
            Api.RequireSession(sessions, id);
            using (await locks.AcquireAsync(id, context.RequestAborted))
            {
                pipeline.Check(id, phase);
            }

            gate.EnsureAvailable();
            var job = jobs.Start(id, "evaluation", (job, ct) => pipeline.RunAsync(job, id, phase, ct));
            return Api.Accepted(new JobAccepted(job.Id));
        });

        api.MapGet("/rubric", (string? phase) =>
        {
            var rubric = RubricLoader.LoadEmbedded();
            if (phase is null)
            {
                return Api.Ok(rubric);
            }

            var turnPhase = Api.ParsePhase(phase);
            return Api.Ok(new RubricPhaseResponse(rubric.Version, rubric.Scale, phase, rubric.For(turnPhase).Criteria));
        });
    }
}
