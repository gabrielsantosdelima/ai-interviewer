using Interviewer.Core.Sessions;
using Interviewer.Web.Dtos;
using Interviewer.Web.Http;
using Interviewer.Web.Sessions;

namespace Interviewer.Web.Endpoints;

public static class TurnEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        // Idempotent: the pitch question is fixed by the session language, so asking twice returns the recorded turn.
        api.MapPost("/sessions/{id}/pitch/question", async (string id, HttpContext context, SessionService sessions, SessionLocks locks) =>
        {
            Api.RequireSession(sessions, id);
            using var lease = await locks.AcquireAsync(id, context.RequestAborted);
            var existing = sessions.Store.LoadTranscript(id).FirstOrDefault(t => t.Id == SessionService.PitchTurnId);
            if (existing is not null)
            {
                return Api.Ok(new TurnEnvelope(existing));
            }

            var session = sessions.Get(id);
            var asked = sessions.Ask(id, new AskRequest(TurnPhase.Pitch, PitchQuestion.For(session.Language)));
            return Api.Created(new TurnEnvelope(asked.Turn));
        });

        api.MapPost("/sessions/{id}/turns/{turnId}/answer", async (string id, string turnId, HttpContext context, SessionService sessions, SessionLocks locks) =>
        {
            var body = await RequestBody.ReadJsonAsync<AnswerRequest>(context);
            Api.RequireSession(sessions, id);
            using var lease = await locks.AcquireAsync(id, context.RequestAborted);
            var voice = body.Voice is null
                ? null
                : new VoiceCapture(body.Voice.RawTranscript ?? string.Empty, body.Voice.AudioSeconds, body.Voice.Engine ?? string.Empty);
            var result = sessions.Answer(id, turnId, body.Text, body.Skip, voice);
            return Api.Ok(new AnswerResponse(result.Turn, result.Words, result.Seconds, Api.Budget(sessions, id)));
        });
    }
}
