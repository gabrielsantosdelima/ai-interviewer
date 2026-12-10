using Microsoft.AspNetCore.Builder;

namespace Interviewer.Web;

public static class WebApp
{
    public const string DefaultUrl = "http://127.0.0.1:5080";

    /// <summary>Builds the web application. Tests pass <paramref name="configure"/> to override services or settings.</summary>
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        // Loopback only; an explicit --urls argument or ASPNETCORE_URLS (tests) still wins.
        if (string.IsNullOrEmpty(builder.Configuration["urls"]))
        {
            builder.WebHost.UseUrls(DefaultUrl);
        }

        configure?.Invoke(builder);

        var app = builder.Build();

        app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
        app.Map("/api/{**rest}", () => Results.NotFound());

        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapFallbackToFile("index.html");

        return app;
    }
}
