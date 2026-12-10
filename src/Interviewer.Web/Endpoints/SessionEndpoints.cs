using Interviewer.Core;
using Interviewer.Core.Reports;
using Interviewer.Core.Sessions;
using Interviewer.Web.Dtos;
using Interviewer.Web.Errors;
using Interviewer.Web.Http;
using Interviewer.Web.Sessions;

namespace Interviewer.Web.Endpoints;

public static class SessionEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/sessions", (SessionService sessions) =>
        {
            IReadOnlyList<SessionSummary> list =
                [.. sessions.Store.List().Select(s => new SessionSummary(s.Id, s.Label, s.Phase, s.CreatedAt, s.Scores))];
            return Api.Ok(list);
        });

        api.MapGet("/sessions/current", (SessionService sessions) =>
            sessions.Current() is { } current
                ? Api.Ok(new SessionShowReport(current, sessions.Budget(current.Id)))
                : Results.NoContent());

        api.MapPost("/sessions", async (HttpContext context, SessionService sessions, SessionLocks locks) =>
        {
            var body = await RequestBody.ReadJsonAsync(context, new CreateSessionRequest(null, false));
            using var lease = await locks.AcquireAsync(SessionLocks.Workspace, context.RequestAborted);
            if (!body.Force && sessions.Current() is { } unfinished)
            {
                throw ApiException.UnfinishedSession(unfinished.Id, WireNames.Of(unfinished.Phase));
            }

            var session = sessions.Create(body.Label, body.Force);
            return Api.Created(new SessionShowReport(session, sessions.Budget(session.Id)));
        });

        api.MapGet("/sessions/{id}", (string id, SessionService sessions) =>
        {
            Api.RequireSession(sessions, id);
            return Api.Ok(new SessionShowReport(sessions.Get(id), sessions.Budget(id)));
        });

        api.MapPost("/sessions/{id}/pause", (string id, HttpContext context, SessionService sessions, SessionLocks locks) =>
            Mutate(id, context, sessions, locks, () => sessions.Pause(id)));

        api.MapPost("/sessions/{id}/resume", (string id, HttpContext context, SessionService sessions, SessionLocks locks) =>
            Mutate(id, context, sessions, locks, () => sessions.Resume(id).Session));

        api.MapPost("/sessions/{id}/abandon", (string id, HttpContext context, SessionService sessions, SessionLocks locks) =>
            Mutate(id, context, sessions, locks, () => sessions.Abandon(id)));

        api.MapPut("/sessions/{id}/jd", async (string id, HttpContext context, SessionService sessions, SessionLocks locks) =>
        {
            var body = await RequestBody.ReadJsonAsync<TextRequest>(context);
            Api.RequireSession(sessions, id);
            using var lease = await locks.AcquireAsync(id, context.RequestAborted);
            var result = sessions.SetJd(id, body.Text ?? string.Empty);
            return Api.Ok(new DocResponse(result.Chars, result.Short, result.Hits));
        });

        api.MapPut("/sessions/{id}/extras", async (string id, HttpContext context, SessionService sessions, SessionLocks locks) =>
        {
            var body = await RequestBody.ReadJsonAsync<TextRequest>(context);
            Api.RequireSession(sessions, id);
            using var lease = await locks.AcquireAsync(id, context.RequestAborted);
            var result = sessions.SetExtras(id, body.Text ?? string.Empty);
            return Api.Ok(new DocResponse(result.Chars, result.Short, result.Hits));
        });

        api.MapGet("/sessions/{id}/transcript", (string id, string? phase, SessionService sessions) =>
        {
            Api.RequireSession(sessions, id);
            TurnPhase? only = phase is null ? null : Api.ParsePhase(phase);
            IReadOnlyList<Turn> turns = TranscriptRenderer.Select(sessions.Store.LoadTranscript(id), only);
            return Api.Ok(turns);
        });

        // The plan is the interviewer's hidden agenda: it is only readable once the session is done.
        api.MapGet("/sessions/{id}/plan", (string id, SessionService sessions) =>
        {
            Api.RequireSession(sessions, id);
            if (sessions.Get(id).Phase != SessionPhase.Done)
            {
                throw ApiException.PlanHidden(id);
            }

            return Api.Ok(sessions.Store.LoadPlan(id) ?? throw ApiException.NotFound($"session {id} has no plan"));
        });
    }

    private static async Task<IResult> Mutate(string id, HttpContext context, SessionService sessions, SessionLocks locks, Func<Session> action)
    {
        Api.RequireSession(sessions, id);
        using var lease = await locks.AcquireAsync(id, context.RequestAborted);
        return Api.Ok(new SessionEnvelope(action()));
    }
}
