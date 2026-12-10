using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;

namespace Interviewer.Web.Tests;

public sealed class SpaFallbackTests : IAsyncLifetime
{
    private const string IndexHtml = "<!doctype html><html><body>spa-index-marker</body></html>";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "iv-web-" + Guid.NewGuid().ToString("N"));
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        var webRoot = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(webRoot);
        await File.WriteAllTextAsync(Path.Combine(webRoot, "index.html"), IndexHtml);
        _app = WebApp.Build(["--webroot", webRoot, "--home", Path.Combine(_root, "me")], b => b.WebHost.UseTestServer());
        await _app.StartAsync();
        _client = _app.GetTestClient();
        _client.BaseAddress = new Uri("http://127.0.0.1:5080");
        _client.DefaultRequestHeaders.Add("Origin", "http://127.0.0.1:5080");
        _client.DefaultRequestHeaders.Add("X-Interviewer", "1");
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        Directory.Delete(_root, true);
    }

    [Fact]
    public async Task Unknown_route_serves_index_html()
    {
        var response = await _client.GetAsync("/some/route", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("spa-index-marker", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_unknown_api_is_404()
    {
        var response = await _client.GetAsync("/api/nope", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Post_unknown_api_is_404()
    {
        var response = await _client.PostAsync("/api/nope", new StringContent(""), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
