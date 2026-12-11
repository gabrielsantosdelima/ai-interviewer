using System.Globalization;
using System.Net;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Reports;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Interviewer.Web.Endpoints;
using Interviewer.Web.Errors;
using Interviewer.Web.Http;
using Interviewer.Web.Jobs;
using Interviewer.Web.Judgment;
using Interviewer.Web.Security;
using Interviewer.Web.Sessions;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Interviewer.Web;

public static class WebApp
{
    public const string RepoMarker = "ai-interviewer.slnx";

    /// <summary>
    /// Builds the web application: loopback only, one workspace, the Core services and the API. Tests pass
    /// <paramref name="configure"/> to adjust the host (for example the test server) and <paramref name="overrides"/> to
    /// replace services (clock, fakes) after the defaults are registered.
    /// </summary>
    public static WebApplication Build(
        string[] args,
        Action<WebApplicationBuilder>? configure = null,
        Action<IServiceCollection>? overrides = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);

        // --home and --port come from the command line only: app configuration also holds unprefixed environment
        // variables, and HOME (always set on Linux, macOS and Git Bash) would otherwise become the workspace.
        var commandLine = CommandLine(args);
        var port = ResolvePort(commandLine["port"]);
        var cwd = Directory.GetCurrentDirectory();
        var options = new WebOptions(
            WorkspaceLocator.ResolveHome(commandLine["home"], Environment.GetEnvironmentVariable, cwd),
            FindRepoRoot(cwd) ?? FindRepoRoot(AppContext.BaseDirectory),
            port,
            builder.Environment.IsDevelopment());

        // Read before the setting below clears it.
        var urlsRequested = UrlsRequested(builder.Configuration, Environment.GetEnvironmentVariable);

        // Loopback only, on the chosen port: ASPNETCORE_URLS, --urls and Kestrel configuration cannot move it.
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = RequestBody.UploadLimit;
            kestrel.Listen(IPAddress.Loopback, port);
        });
        builder.WebHost.UseSetting(WebHostDefaults.ServerUrlsKey, string.Empty);
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);

        var paths = new WorkspacePaths(options.Home);
        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(sp => new SessionService(paths, sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton(sp => new EvaluationService(paths, sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton(sp => new ReportService(paths, sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton(new HistoryService(paths));
        builder.Services.AddSingleton<SessionLocks>();
        builder.Services.AddSingleton<JudgmentEnvironment>();
        builder.Services.AddSingleton<IJudgmentGate>(sp => sp.GetRequiredService<JudgmentEnvironment>());
        builder.Services.AddSingleton<IInterviewerAgent, ClaudeCodeInterviewer>();
        builder.Services.AddSingleton<IEvaluatorRunner, ClaudeCodeEvaluatorRunner>();
        builder.Services.AddSingleton<InterviewConductor>();
        builder.Services.AddSingleton<EvaluationPipeline>();
        builder.Services.AddSingleton<JobRegistry>();
        overrides?.Invoke(builder.Services);

        var app = builder.Build();
        if (urlsRequested)
        {
            app.Logger.LogInformation(
                "urls / ASPNETCORE_URLS / DOTNET_URLS are ignored: the host listens on {Address} only (use --port to change the port)",
                $"{IPAddress.Loopback}:{port}");
        }

        app.Lifetime.ApplicationStarted.Register(() => EnsureLoopback(app));

        app.UseMiddleware<LocalOnlyMiddleware>();
        app.UseMiddleware<ErrorMiddleware>();

        var api = app.MapGroup("/api");
        WorkspaceEndpoints.Map(api);
        ConfigEndpoints.Map(api);
        CvEndpoints.Map(api);
        SessionEndpoints.Map(api);
        TurnEndpoints.Map(api);
        InterviewEndpoints.Map(api);
        EvaluationEndpoints.Map(api);
        JobsEndpoints.Map(api);
        HistoryEndpoints.Map(api);
        api.Map("/{**rest}", (HttpContext context) =>
            ProblemMapper.ToResult(ProblemMapper.Build(
                StatusCodes.Status404NotFound,
                "not_found",
                $"no such endpoint: {context.Request.Method} {context.Request.Path}",
                Core.ExitCodes.Error)));

        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapFallbackToFile("index.html");

        return app;
    }

    /// <summary>The host options given on the command line (never environment variables such as HOME or PORT).</summary>
    internal static IConfiguration CommandLine(string[] args) => new ConfigurationBuilder().AddCommandLine(args).Build();

    /// <summary>True when --urls, ASPNETCORE_URLS or DOTNET_URLS ask for an address the host will not honor.</summary>
    internal static bool UrlsRequested(IConfiguration configuration, Func<string, string?> environment) =>
        !string.IsNullOrWhiteSpace(configuration["urls"])
        || !string.IsNullOrWhiteSpace(environment("ASPNETCORE_URLS"))
        || !string.IsNullOrWhiteSpace(environment("DOTNET_URLS"));

    /// <summary>--port, 1024-65535; the default is 5080.</summary>
    internal static int ResolvePort(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return WebOptions.DefaultPort;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < WebOptions.MinPort or > WebOptions.MaxPort)
        {
            throw new InvalidOperationException($"--port must be a number from {WebOptions.MinPort} to {WebOptions.MaxPort} (got '{text}')");
        }

        return port;
    }

    /// <summary>The first folder from <paramref name="start"/> upwards that holds ai-interviewer.slnx, or null.</summary>
    internal static string? FindRepoRoot(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, RepoMarker)))
            {
                return dir.FullName;
            }
        }

        return null;
    }

    /// <summary>Defense in depth: if the server ended up on a non-loopback address, stop instead of serving.</summary>
    private static void EnsureLoopback(WebApplication app)
    {
        var addresses = app.Services.GetService<IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        var offending = addresses.FirstOrDefault(a => !Uri.TryCreate(a, UriKind.Absolute, out var uri) || !uri.IsLoopback);
        if (offending is not null)
        {
            app.Logger.LogCritical("Refusing to serve on non-loopback address {Address}", offending);
            app.Lifetime.StopApplication();
        }
    }
}
