using System.Net;
using Interviewer.Core;
using Interviewer.Web.Tests.Support;

namespace Interviewer.Web.Tests;

public class HealthTests
{
    [Fact]
    public async Task Health_reports_version_workspace_and_repo_root()
    {
        await using var host = await WebTestHost.StartAsync();

        var response = await host.Get("/api/health");
        var body = await WebTestHost.Body(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(VersionInfo.Current, body.GetProperty("version").GetString());
        Assert.Equal(host.Workspace.Home, body.GetProperty("workspace").GetString());
        Assert.True(File.Exists(Path.Combine(body.GetProperty("repoRoot").GetString()!, "ai-interviewer.slnx")));
    }

    [Fact]
    public async Task Unknown_api_route_is_a_problem_not_the_spa_fallback()
    {
        await using var host = await WebTestHost.StartAsync();

        var response = await host.Get("/api/nope");
        var body = await WebTestHost.Body(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", body.GetProperty("code").GetString());
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
