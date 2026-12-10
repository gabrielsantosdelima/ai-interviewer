using Microsoft.AspNetCore.Builder;

namespace Interviewer.Web;

public static class WebApp
{
    public const string DefaultUrl = "http://127.0.0.1:5080";

    /// <summary>Builds the web application. Tests pass <paramref name="configure"/> to override services or settings.</summary>
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);

        // Loopback only: any configured URL (ASPNETCORE_URLS, DOTNET_URLS, --urls) must be loopback, else fail fast.
        var configured = builder.Configuration["urls"];
        if (string.IsNullOrWhiteSpace(configured))
        {
            builder.WebHost.UseUrls(DefaultUrl);
        }
        else
        {
            foreach (var url in configured.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!IsLoopback(url))
                {
                    throw new InvalidOperationException($"Refusing to listen on non-loopback URL '{url}'. Only 127.0.0.1, localhost and [::1] are allowed.");
                }
            }
        }

        var app = builder.Build();

        app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
        app.Map("/api/{**rest}", () => Results.NotFound());

        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapFallbackToFile("index.html");

        return app;
    }

    private static bool IsLoopback(string url)
    {
        var candidate = url.Replace("*", "0.0.0.0", StringComparison.Ordinal).Replace("+", "0.0.0.0", StringComparison.Ordinal);
        return Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && uri.IsLoopback;
    }
}
