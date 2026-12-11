using Interviewer.Core;
using Interviewer.Core.Sessions;
using Interviewer.Web.Dtos;
using Interviewer.Web.Json;

namespace Interviewer.Web.Endpoints;

/// <summary>Helpers shared by the endpoint groups.</summary>
internal static class Api
{
    public static IResult Ok<T>(T value) => Results.Json(value, WebJson.Info<T>(), null, StatusCodes.Status200OK);

    public static IResult Created<T>(T value) => Results.Json(value, WebJson.Info<T>(), null, StatusCodes.Status201Created);

    public static IResult Accepted<T>(T value) => Results.Json(value, WebJson.Info<T>(), null, StatusCodes.Status202Accepted);

    /// <summary>The only way a budget leaves the host: plan topics and kind counts stay out until the session is done.</summary>
    public static BudgetView Budget(SessionService sessions, string id) => BudgetView.From(sessions.Budget(id));

    /// <summary>Validates the id with the Core's pattern (400 when malformed) and checks the session exists (404).</summary>
    public static void RequireSession(SessionService sessions, string id)
    {
        if (!sessions.Store.Exists(id))
        {
            throw Errors.ApiException.NotFound($"session not found: {id}");
        }
    }

    public static TurnPhase ParsePhase(string? text) => text switch
    {
        "pitch" => TurnPhase.Pitch,
        "interview" => TurnPhase.Interview,
        _ => throw new UsageException($"phase must be 'pitch' or 'interview' (got '{text}')"),
    };
}
