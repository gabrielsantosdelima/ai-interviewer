using System.Net;
using Interviewer.Web.Tests.Support;

namespace Interviewer.Web.Tests;

public class SecurityTests
{
    private static HttpRequestMessage Request(HttpMethod method, string path, string? host = null, string? origin = null, string? custom = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (host is not null)
        {
            request.Headers.Host = host;
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        if (custom is not null)
        {
            request.Headers.Add("X-Interviewer", custom);
        }

        if (method != HttpMethod.Get)
        {
            request.Content = WebTestHost.Json("{}");
        }

        return request;
    }

    private static async Task<(HttpStatusCode Status, string? Code)> Send(WebTestHost host, HttpRequestMessage request)
    {
        using var client = host.Raw();
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var code = response.Content.Headers.ContentType?.MediaType == "application/problem+json"
            ? (await WebTestHost.Body(response)).GetProperty("code").GetString()
            : null;
        return (response.StatusCode, code);
    }

    [Theory]
    [InlineData("evil.example.com")]
    [InlineData("evil.example.com:5080")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1:5081")]
    [InlineData("localhost:80")]
    [InlineData("192.168.1.10:5080")]
    public async Task Host_outside_the_allowlist_is_a_400(string hostHeader)
    {
        await using var host = await WebTestHost.StartAsync();

        var (status, code) = await Send(host, Request(HttpMethod.Get, "/api/health", host: hostHeader));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("bad_host", code);
    }

    [Theory]
    [InlineData("127.0.0.1:5080")]
    [InlineData("localhost:5080")]
    [InlineData("LOCALHOST:5080")]
    public async Task Loopback_hosts_are_allowed(string hostHeader)
    {
        await using var host = await WebTestHost.StartAsync();

        var (status, _) = await Send(host, Request(HttpMethod.Get, "/api/health", host: hostHeader));

        Assert.Equal(HttpStatusCode.OK, status);
    }

    [Fact]
    public async Task Host_check_also_covers_static_content()
    {
        await using var host = await WebTestHost.StartAsync();

        var (status, code) = await Send(host, Request(HttpMethod.Get, "/", host: "evil.example.com:5080"));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("bad_host", code);
    }

    [Theory]
    [InlineData(null, "1")]
    [InlineData("http://evil.example.com", "1")]
    [InlineData("http://127.0.0.1:5173", "1")]
    [InlineData("http://127.0.0.1:5081", "1")]
    [InlineData("null", "1")]
    [InlineData("http://127.0.0.1:5080", null)]
    [InlineData("http://127.0.0.1:5080", "0")]
    public async Task Post_without_an_allowed_origin_and_the_custom_header_is_a_403(string? origin, string? custom)
    {
        await using var host = await WebTestHost.StartAsync();
        var before = Directory.GetFiles(host.Workspace.Home, "*", SearchOption.AllDirectories).Length;

        var (status, code) = await Send(host, Request(HttpMethod.Post, "/api/sessions", origin: origin, custom: custom));

        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Equal("forbidden_origin", code);
        Assert.Equal(before, Directory.GetFiles(host.Workspace.Home, "*", SearchOption.AllDirectories).Length);
    }

    [Theory]
    [InlineData("PUT", "/api/config")]
    [InlineData("POST", "/api/cv/text")]
    [InlineData("POST", "/api/workspace/init")]
    public async Task Every_state_changing_method_is_guarded(string method, string path)
    {
        await using var host = await WebTestHost.StartAsync();

        var (status, code) = await Send(host, Request(new HttpMethod(method), path));

        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Equal("forbidden_origin", code);
    }

    [Theory]
    [InlineData("http://127.0.0.1:5080")]
    [InlineData("http://localhost:5080")]
    public async Task Post_with_the_app_origin_and_header_passes_the_guard(string origin)
    {
        await using var host = await WebTestHost.StartAsync();

        var (status, _) = await Send(host, Request(HttpMethod.Post, "/api/workspace/init", origin: origin, custom: "1"));

        Assert.Equal(HttpStatusCode.Conflict, status); // past the guard: the workspace already exists
    }

    [Fact]
    public async Task Get_with_a_foreign_origin_is_refused_but_without_origin_is_fine()
    {
        await using var host = await WebTestHost.StartAsync();

        var foreign = await Send(host, Request(HttpMethod.Get, "/api/health", origin: "http://evil.example.com"));
        var none = await Send(host, Request(HttpMethod.Get, "/api/health"));

        Assert.Equal(HttpStatusCode.Forbidden, foreign.Status);
        Assert.Equal(HttpStatusCode.OK, none.Status);
    }

    [Fact]
    public async Task Vite_dev_origin_is_allowed_in_development_only()
    {
        await using var dev = await WebTestHost.StartAsync(development: true);
        await using var prod = await WebTestHost.StartAsync();

        var inDev = await Send(dev, Request(HttpMethod.Post, "/api/workspace/init", origin: "http://localhost:5173", custom: "1"));
        var inProd = await Send(prod, Request(HttpMethod.Post, "/api/workspace/init", origin: "http://localhost:5173", custom: "1"));

        Assert.Equal(HttpStatusCode.Conflict, inDev.Status);
        Assert.Equal(HttpStatusCode.Forbidden, inProd.Status);
    }

    [Fact]
    public async Task Security_headers_are_on_api_and_static_responses_and_no_cors_header_exists()
    {
        await using var host = await WebTestHost.StartAsync();

        foreach (var path in new[] { "/api/health", "/api/nope", "/anything" })
        {
            var response = await host.Get(path);

            Assert.Contains("default-src 'self'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
            Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
            Assert.Equal("microphone=(self), camera=(), geolocation=()", response.Headers.GetValues("Permissions-Policy").Single());
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        }

        Assert.Contains("no-store", (await host.Get("/api/health")).Headers.CacheControl!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Error_responses_carry_the_security_headers_and_no_cors_header()
    {
        await using var host = await WebTestHost.StartAsync();

        using var client = host.Raw();
        var response = await client.PostAsync("/api/sessions", WebTestHost.Json("{}"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True(response.Headers.Contains("Content-Security-Policy"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
