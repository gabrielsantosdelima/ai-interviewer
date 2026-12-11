using System.Text.RegularExpressions;
using Interviewer.Web.Tests.Support;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Interviewer.Web.Tests;

/// <summary>docs/web-api.md and the mapped routes must list the same endpoints.</summary>
public partial class RouteDocsTests
{
    private static string DocsPath()
    {
        var root = WebApp.FindRepoRoot(AppContext.BaseDirectory) ?? throw new InvalidOperationException("repository root not found");
        return Path.Combine(root, "docs", "web-api.md");
    }

    private static SortedSet<string> Documented() =>
        [.. DocumentedRoute().Matches(File.ReadAllText(DocsPath())).Select(m => $"{m.Groups[1].Value} {m.Groups[2].Value}")];

    private static async Task<SortedSet<string>> Mapped()
    {
        await using var host = await WebTestHost.StartAsync();
        var routes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var endpoint in host.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var pattern = endpoint.RoutePattern.RawText ?? string.Empty;
            if (!pattern.StartsWith("/api/", StringComparison.Ordinal) || pattern.Contains('*', StringComparison.Ordinal))
            {
                continue; // the SPA fallback and the unknown-API catch-all are not part of the contract
            }

            var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
            Assert.NotEmpty(methods);
            foreach (var method in methods)
            {
                routes.Add($"{method} {pattern}");
            }
        }

        return routes;
    }

    [Fact]
    public async Task Every_mapped_route_is_documented()
    {
        var undocumented = (await Mapped()).Except(Documented()).ToList();

        Assert.True(undocumented.Count == 0, "missing from docs/web-api.md: " + string.Join(", ", undocumented));
    }

    [Fact]
    public async Task Every_documented_route_is_mapped()
    {
        var unmapped = Documented().Except(await Mapped()).ToList();

        Assert.True(unmapped.Count == 0, "documented but not mapped: " + string.Join(", ", unmapped));
    }

    [GeneratedRegex(@"`(GET|POST|PUT|PATCH|DELETE) (/api/[^`\s]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex DocumentedRoute();
}
