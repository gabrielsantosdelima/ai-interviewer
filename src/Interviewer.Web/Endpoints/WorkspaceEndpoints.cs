using Interviewer.Core;
using Interviewer.Core.Workspace;
using Interviewer.Web.Diagnostics;
using Interviewer.Web.Dtos;
using Interviewer.Web.Judgment;
using Interviewer.Web.Sessions;

namespace Interviewer.Web.Endpoints;

public static class WorkspaceEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/health", (WebOptions options) =>
            Api.Ok(new HealthResponse(VersionInfo.Current, options.Home, options.RepoRoot)));

        api.MapGet("/doctor", async (WorkspacePaths paths, JudgmentEnvironment judgment, HttpContext context) =>
            Api.Ok(await WebDoctor.RunAsync(paths, judgment, context.RequestAborted)));

        api.MapPost("/workspace/init", async (WorkspacePaths paths, SessionLocks locks, HttpContext context) =>
        {
            using var lease = await locks.AcquireAsync(SessionLocks.Workspace, context.RequestAborted);
            if (File.Exists(paths.ConfigFile))
            {
                throw new BlockedException($"workspace already initialized: {paths.ConfigFile} exists");
            }

            return Api.Created(new WorkspaceInitResponse(WorkspaceInitializer.Init(paths, force: false)));
        });
    }
}
