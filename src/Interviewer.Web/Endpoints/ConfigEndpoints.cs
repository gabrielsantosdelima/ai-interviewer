using System.Text;
using System.Text.Json;
using Interviewer.Core;
using Interviewer.Core.Json;
using Interviewer.Core.Workspace;
using Interviewer.Web.Dtos;
using Interviewer.Web.Errors;
using Interviewer.Web.Http;
using Interviewer.Web.Sessions;

namespace Interviewer.Web.Endpoints;

public static class ConfigEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/config", (WorkspacePaths paths) =>
        {
            RequireConfig(paths);
            return Api.Ok(ConfigLoader.Load(paths));
        });

        api.MapPut("/config", async (HttpContext context, WorkspacePaths paths, SessionLocks locks) =>
        {
            var config = Parse(await RequestBody.ReadJsonBytesAsync(context));
            using var lease = await locks.AcquireAsync(SessionLocks.Workspace, context.RequestAborted);
            RequireConfig(paths);
            ConfigWriter.Save(paths, config);
            return Api.Ok(ConfigLoader.Load(paths));
        });
    }

    internal static void RequireConfig(WorkspacePaths paths)
    {
        if (!File.Exists(paths.ConfigFile))
        {
            throw ApiException.NotFound($"config not found: {paths.ConfigFile}; initialize the workspace first");
        }
    }

    /// <summary>
    /// Malformed JSON is a 400; a well-formed document the config type rejects (unknown field, wrong type) is a 422 naming
    /// the path, like the range rules of <see cref="ConfigLoader.Validate"/>.
    /// </summary>
    private static AppConfig Parse(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes);
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw ApiException.BadRequest("the config must be a JSON object");
            }
        }
        catch (JsonException)
        {
            throw ApiException.BadRequest("malformed JSON body");
        }

        try
        {
            return JsonDefaults.Deserialize<AppConfig>(text) ?? throw ApiException.BadRequest("the config must be a JSON object");
        }
        catch (JsonException ex)
        {
            var issue = new ProblemIssue(ProblemMapper.JsonPath(ex), ProblemMapper.Clean(ex.Message));
            throw new ApiException(
                StatusCodes.Status422UnprocessableEntity,
                "validation",
                $"config rejected: {issue.Path}: {issue.Message}",
                ExitCodes.Blocked,
                [issue]);
        }
    }
}
