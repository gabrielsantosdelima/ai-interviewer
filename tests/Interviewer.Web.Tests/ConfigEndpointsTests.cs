using System.Net;
using System.Text.Json;
using Interviewer.Core.Workspace;
using Interviewer.Web.Tests.Support;

namespace Interviewer.Web.Tests;

public class ConfigEndpointsTests
{
    [Fact]
    public async Task Get_returns_the_defaults_including_voice_with_consent_off()
    {
        await using var host = await WebTestHost.StartAsync();

        var response = await host.Get("/api/config");
        var body = await WebTestHost.Body(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("en", body.GetProperty("language").GetString());
        Assert.Equal(30, body.GetProperty("budget").GetProperty("totalMinutes").GetInt32());
        Assert.Equal(80, body.GetProperty("scoreWeights").GetProperty("interview").GetInt32());
        var voice = body.GetProperty("voice");
        Assert.True(voice.GetProperty("enabled").GetBoolean());
        Assert.True(voice.GetProperty("speakQuestions").GetBoolean());
        Assert.False(voice.GetProperty("cloudSpeechConsent").GetBoolean());
    }

    [Fact]
    public async Task Get_of_an_old_config_without_voice_returns_the_voice_defaults()
    {
        await using var host = await WebTestHost.StartAsync(prepare: p => File.WriteAllText(p.ConfigFile, """{ "schemaVersion": 1, "language": "pt-BR" }"""));

        var body = await WebTestHost.Body(await host.Get("/api/config"));

        Assert.Equal("pt-BR", body.GetProperty("language").GetString());
        Assert.False(body.GetProperty("voice").GetProperty("cloudSpeechConsent").GetBoolean());
    }

    [Fact]
    public async Task Put_valid_config_is_saved_and_returned()
    {
        await using var host = await WebTestHost.StartAsync();
        var config = ConfigLoader.Load(host.Paths);
        config.Language = "pt-BR";
        config.Budget.MinQuestions = 3;
        config.Budget.MaxQuestions = 5;
        config.ScoreWeights.Pitch = 30;
        config.ScoreWeights.Interview = 70;

        var response = await host.Put("/api/config", Serialize(config));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = ConfigLoader.Load(host.Paths);
        Assert.Equal(config, saved);
        Assert.Equal(config, (await WebTestHost.Body(response)).Deserialize<AppConfig>(new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Empty(Directory.GetFiles(host.Workspace.Home, "*.tmp"));
    }

    [Fact]
    public async Task Put_with_a_partial_body_fills_the_defaults()
    {
        await using var host = await WebTestHost.StartAsync();

        var response = await host.Put("/api/config", """{ "language": "pt-BR" }""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new AppConfig { Language = "pt-BR" }, ConfigLoader.Load(host.Paths));
    }

    [Fact]
    public async Task Consent_on_and_off_persists()
    {
        await using var host = await WebTestHost.StartAsync();

        await host.Put("/api/config", """{ "voice": { "enabled": true, "speakQuestions": false, "cloudSpeechConsent": true } }""");
        var on = ConfigLoader.Load(host.Paths).Voice;
        await host.Put("/api/config", """{ "voice": { "enabled": true, "speakQuestions": false, "cloudSpeechConsent": false } }""");
        var off = ConfigLoader.Load(host.Paths).Voice;

        Assert.True(on.CloudSpeechConsent);
        Assert.False(on.SpeakQuestions);
        Assert.False(off.CloudSpeechConsent);
        Assert.Contains("\"cloudSpeechConsent\": false", await File.ReadAllTextAsync(host.Paths.ConfigFile, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "scoreWeights": { "pitch": 50, "interview": 40 } }""", "scoreWeights.pitch")]
    [InlineData("""{ "budget": { "totalMinutes": 5 } }""", "budget.totalMinutes")]
    [InlineData("""{ "budget": { "minQuestions": 10, "maxQuestions": 5 } }""", "budget")]
    [InlineData("""{ "budget": { "defaultSecondsPerQuestion": 400 } }""", "budget.defaultSecondsPerQuestion")]
    [InlineData("""{ "language": "fr" }""", "language")]
    [InlineData("""{ "schemaVersion": 2 }""", "schemaVersion")]
    [InlineData("""{ "voice": null }""", "voice")]
    [InlineData("""{ "surprise": true }""", "surprise")]
    [InlineData("""{ "voice": { "enabled": true, "surprise": 1 } }""", "voice.surprise")]
    [InlineData("""{ "budget": { "totalMinutes": "thirty" } }""", "budget.totalMinutes")]
    public async Task Invalid_config_is_422_with_a_path_and_nothing_is_written(string json, string path)
    {
        await using var host = await WebTestHost.StartAsync();
        var before = await File.ReadAllTextAsync(host.Paths.ConfigFile, TestContext.Current.CancellationToken);

        var response = await host.Put("/api/config", json);
        var body = await WebTestHost.Body(response);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("validation", body.GetProperty("code").GetString());
        Assert.Contains(body.GetProperty("issues").EnumerateArray(), i => i.GetProperty("path").GetString() == path);
        Assert.Equal(before, await File.ReadAllTextAsync(host.Paths.ConfigFile, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[]")]
    public async Task Malformed_config_body_is_400(string json)
    {
        await using var host = await WebTestHost.StartAsync();

        var response = await host.Put("/api/config", json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Put_without_a_workspace_is_404_and_creates_nothing()
    {
        await using var host = await WebTestHost.StartAsync(init: false);

        var response = await host.Put("/api/config", "{}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(File.Exists(host.Paths.ConfigFile));
    }

    private static string Serialize(AppConfig config) => Interviewer.Core.Json.JsonDefaults.Serialize(config);
}
