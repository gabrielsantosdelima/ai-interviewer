using System.Net;
using System.Text;
using System.Text.Json;
using Interviewer.Core;
using Interviewer.Web.Errors;
using Interviewer.Web.Tests.Support;

namespace Interviewer.Web.Tests;

public class ErrorMappingTests
{
    private static async Task<JsonElement> Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await WebTestHost.Body(response);
        Assert.Equal(code, body.GetProperty("code").GetString());
        Assert.Equal((int)status, body.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("detail").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("title").GetString()));
        Assert.StartsWith("urn:", body.GetProperty("type").GetString(), StringComparison.Ordinal);
        Assert.True(body.TryGetProperty("exitCode", out _));
        Assert.Equal(JsonValueKind.Array, body.GetProperty("issues").ValueKind);
        return body;
    }

    [Fact]
    public async Task Usage_exception_is_400_usage()
    {
        await using var host = await WebTestHost.StartAsync();

        var id = await host.NewSession();

        var body = await Problem(await host.Get($"/api/sessions/{id}/transcript?phase=nope"), HttpStatusCode.BadRequest, "usage");
        Assert.Equal(ExitCodes.Usage, body.GetProperty("exitCode").GetInt32());
    }

    [Fact]
    public async Task Blocked_exception_without_issues_is_409_blocked()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.NewSession();

        var body = await Problem(await host.Post($"/api/sessions/{id}/turns/q9/answer", """{ "text": "x" }"""), HttpStatusCode.Conflict, "blocked");
        Assert.Equal(ExitCodes.Blocked, body.GetProperty("exitCode").GetInt32());
    }

    [Fact]
    public async Task Blocked_exception_with_issues_is_422_validation_with_paths()
    {
        await using var host = await WebTestHost.StartAsync();

        var body = await Problem(
            await host.Put("/api/config", """{ "scoreWeights": { "pitch": 50, "interview": 40 } }"""),
            HttpStatusCode.UnprocessableEntity,
            "validation");
        var issue = body.GetProperty("issues")[0];
        Assert.Equal("scoreWeights.pitch", issue.GetProperty("path").GetString());
        Assert.Contains("must equal 100", issue.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Review_exception_is_409_review()
    {
        var problem = ProblemMapper.Map(new InterviewerException("something to look at", ExitCodes.Review));

        Assert.Equal(409, problem.Status);
        Assert.Equal("review", problem.Code);
        Assert.Equal(ExitCodes.Review, problem.ExitCode);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Unfinished_session_is_409_unfinished_session_with_the_id()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.NewSession();

        var body = await Problem(await host.Post("/api/sessions", "{}"), HttpStatusCode.Conflict, "unfinished_session");

        Assert.Equal(id, body.GetProperty("sessionId").GetString());
        Assert.Contains(id, body.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_session_and_missing_config_are_404_not_found()
    {
        await using var host = await WebTestHost.StartAsync(init: false);
        await Problem(await host.Get("/api/config"), HttpStatusCode.NotFound, "not_found");

        await using var initialized = await WebTestHost.StartAsync();
        await Problem(await initialized.Get("/api/sessions/20261209-1430"), HttpStatusCode.NotFound, "not_found");
        await Problem(await initialized.Post("/api/sessions/20261209-1430/pause"), HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Core_error_exit_1_is_500_workspace_error_with_the_core_message()
    {
        await using var host = await WebTestHost.StartAsync();
        await File.WriteAllTextAsync(host.Paths.ConfigFile, "{ not json", TestContext.Current.CancellationToken);

        var body = await Problem(await host.Get("/api/config"), HttpStatusCode.InternalServerError, "workspace_error");

        Assert.Contains("invalid config", body.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Error, body.GetProperty("exitCode").GetInt32());
    }

    [Fact]
    public async Task Unexpected_exception_is_500_internal_error_without_its_message()
    {
        var problem = ProblemMapper.Map(new InvalidOperationException("secret path C:\\private\\cv.txt"));

        Assert.Equal(500, problem.Status);
        Assert.Equal("internal_error", problem.Code);
        Assert.DoesNotContain("secret", problem.Detail, StringComparison.Ordinal);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Json_body_over_512_KB_is_413_too_large()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.NewSession();
        var huge = "{ \"text\": \"" + new string('a', 600 * 1024) + "\" }";

        await Problem(await host.Put($"/api/sessions/{id}/jd", huge), HttpStatusCode.RequestEntityTooLarge, "too_large");
    }

    [Fact]
    public async Task Json_body_over_the_limit_without_a_content_length_is_413_too_large()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.NewSession();
        var huge = "{ \"text\": \"" + new string('a', 600 * 1024) + "\" }";
        var content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(huge)));
        content.Headers.ContentType = new("application/json");
        content.Headers.ContentLength = null;

        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/sessions/{id}/jd") { Content = content };
        await Problem(await host.Client.SendAsync(request, TestContext.Current.CancellationToken), HttpStatusCode.RequestEntityTooLarge, "too_large");
    }

    [Fact]
    public async Task Wrong_content_type_is_415()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.NewSession();

        var response = await host.Client.PutAsync(
            $"/api/sessions/{id}/jd",
            new StringContent("{ \"text\": \"x\" }", Encoding.UTF8, "text/plain"),
            TestContext.Current.CancellationToken);

        await Problem(response, HttpStatusCode.UnsupportedMediaType, "unsupported_media_type");
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1, 2]")]
    [InlineData("null")]
    [InlineData("{ \"text\": 5 }")]
    [InlineData("{ \"text\": \"x\", \"surprise\": true }")]
    public async Task Malformed_json_wrong_types_and_unknown_properties_are_400_bad_request(string json)
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.NewSession();

        await Problem(await host.Put($"/api/sessions/{id}/jd", json), HttpStatusCode.BadRequest, "bad_request");
    }

    [Fact]
    public async Task Unknown_property_names_its_path_in_the_issues()
    {
        await using var host = await WebTestHost.StartAsync();
        var id = await host.NewSession();

        var body = await Problem(await host.Put($"/api/sessions/{id}/jd", """{ "text": "x", "surprise": 1 }"""), HttpStatusCode.BadRequest, "bad_request");

        Assert.Equal("surprise", body.GetProperty("issues")[0].GetProperty("path").GetString());
    }

    [Theory]
    [InlineData("/api/sessions/..")]
    [InlineData("/api/sessions/20261209-1430-..")]
    [InlineData("/api/sessions/20261209-1430-a..b/pause")]
    [InlineData("/api/sessions/ABC")]
    [InlineData("/api/sessions/20261209-1430-x%2F..%2F..%2Fevil/report")]
    public async Task Malformed_session_ids_are_400_and_nothing_is_written(string path)
    {
        await using var host = await WebTestHost.StartAsync();
        var before = Snapshot(host.Workspace.Root);

        var response = path.EndsWith("/pause", StringComparison.Ordinal) ? await host.Post(path) : await host.Get(path);

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound, $"got {response.StatusCode}");
        Assert.Equal(before, Snapshot(host.Workspace.Root));
    }

    [Fact]
    public async Task Id_with_dots_in_the_slug_is_a_400_usage()
    {
        await using var host = await WebTestHost.StartAsync();

        await Problem(await host.Post("/api/sessions/20261209-1430-a..b/pause"), HttpStatusCode.BadRequest, "usage");
    }

    private static List<string> Snapshot(string root) =>
        [.. Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(root, p)).Order(StringComparer.Ordinal)];
}
