using Interviewer.Core.Json;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Interviewer.Web;
using Interviewer.Web.E2EHost;
using Interviewer.Web.Judgment;

// The real web host over a temporary workspace, with a scripted interviewer and evaluator in place of claude, serving
// the production build of the front end. Only the browser tests (web/e2e) use it. GET /__e2e/reset starts a test clean.
var port = args.SkipWhile(a => a != "--port").Skip(1).FirstOrDefault() ?? "5081";
var repoRoot = FindRepoRoot(AppContext.BaseDirectory) ?? throw new InvalidOperationException("ai-interviewer.slnx not found above the host");
var wwwroot = Path.Combine(repoRoot, "src", "Interviewer.Web", "wwwroot");
if (!File.Exists(Path.Combine(wwwroot, "index.html")))
{
    throw new InvalidOperationException($"{wwwroot} has no build: run `npm run build` in web/ first");
}

var home = Path.Combine(Path.GetTempPath(), "interviewer-e2e-" + Guid.NewGuid().ToString("N"), "me");
var paths = new WorkspacePaths(home);
var interviewer = new ScriptedInterviewer(new SessionStore(paths));
Reset(paths);

var app = WebApp.Build(
    args: ["--home", home, "--port", port, "--environment", "Production", "--webroot", wwwroot],
    overrides: services =>
    {
        services.AddSingleton<IJudgmentGate, AvailableGate>();
        services.AddSingleton<IInterviewerAgent>(interviewer);
        services.AddSingleton<IEvaluatorRunner>(sp => new ScriptedEvaluator(paths, sp.GetRequiredService<SessionService>().Store));
    });

app.MapGet("/__e2e/reset", () =>
{
    Reset(paths);
    interviewer.Reset();
    return Results.Ok();
});
app.Lifetime.ApplicationStopped.Register(() =>
{
    try
    {
        Directory.Delete(Path.GetDirectoryName(home)!, recursive: true);
    }
    catch (IOException)
    {
        // Best effort cleanup of a temp folder.
    }
});
app.Run();

// A clean workspace: scaffold, then the budget the browser tests rely on (three questions, then the budget says stop).
static void Reset(WorkspacePaths paths)
{
    var root = Path.GetDirectoryName(paths.Home)!;
    if (Directory.Exists(paths.Home))
    {
        Directory.Delete(paths.Home, recursive: true);
    }

    Directory.CreateDirectory(root);
    WorkspaceInitializer.Init(paths, force: false);
    var config = ConfigLoader.Load(paths);
    config.Budget.MinQuestions = 3;
    config.Budget.MaxQuestions = 3;
    File.WriteAllText(paths.ConfigFile, JsonDefaults.Serialize(config));
}

static string? FindRepoRoot(string start)
{
    for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, WebApp.RepoMarker)))
        {
            return dir.FullName;
        }
    }

    return null;
}
