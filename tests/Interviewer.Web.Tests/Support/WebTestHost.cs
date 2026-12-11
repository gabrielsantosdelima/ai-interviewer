using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Interviewer.Tests.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Interviewer.Web.Tests.Support;

/// <summary>The real web host on the test server, over a temp workspace and a fake clock, with a client that sends the headers a browser app sends.</summary>
public sealed class WebTestHost : IAsyncDisposable
{
    public const string Origin = "http://127.0.0.1:5080";

    private WebTestHost(TempWorkspace workspace, FakeClock clock, WebApplication app)
    {
        Workspace = workspace;
        Clock = clock;
        App = app;
        Client = Raw();
        Client.DefaultRequestHeaders.Add("Origin", Origin);
        Client.DefaultRequestHeaders.Add("X-Interviewer", "1");
    }

    public TempWorkspace Workspace { get; }

    public FakeClock Clock { get; }

    public WebApplication App { get; }

    /// <summary>Sends Origin and X-Interviewer on every request.</summary>
    public HttpClient Client { get; }

    public WorkspacePaths Paths => Workspace.Paths;

    public static async Task<WebTestHost> StartAsync(
        bool init = true,
        bool cv = true,
        bool development = false,
        Action<IServiceCollection>? overrides = null,
        Action<WorkspacePaths>? prepare = null)
    {
        var workspace = new TempWorkspace(init);
        var clock = new FakeClock();
        if (init && cv)
        {
            File.WriteAllText(workspace.Paths.CvText, Fixtures.CvText);
        }

        prepare?.Invoke(workspace.Paths);
        var app = WebApp.Build(
            ["--home", workspace.Home, "--environment", development ? "Development" : "Production"],
            builder => builder.WebHost.UseTestServer(),
            services =>
            {
                services.AddSingleton<TimeProvider>(clock);
                overrides?.Invoke(services);
            });
        await app.StartAsync();
        return new WebTestHost(workspace, clock, app);
    }

    /// <summary>A client with no default headers (Host is 127.0.0.1:5080).</summary>
    public HttpClient Raw()
    {
        var client = App.GetTestClient();
        client.BaseAddress = new Uri(Origin);
        return client;
    }

    public SessionService Sessions => Service<SessionService>();

    /// <summary>Asks the pitch question and answers it through the API; returns the session id.</summary>
    public async Task<string> PitchAnswered(string? label = null)
    {
        var id = await NewSession(label);
        Assert.True((await Post($"/api/sessions/{id}/pitch/question")).IsSuccessStatusCode);
        var answered = await Post($"/api/sessions/{id}/turns/p1/answer", $$"""{ "text": "{{SessionKit.PitchAnswer}}" }""");
        Assert.Equal(System.Net.HttpStatusCode.OK, answered.StatusCode);
        return id;
    }

    /// <summary>The state the CLI reaches after `eval submit --phase pitch`: phase awaiting_jd.</summary>
    public void SetPhase(string id, SessionPhase phase) =>
        Sessions.Store.Save(Sessions.Store.Load(id) with { Phase = phase });

    public T Service<T>()
        where T : notnull => App.Services.GetRequiredService<T>();

    public Task<HttpResponseMessage> Get(string path) => Client.GetAsync(path, TestContext.Current.CancellationToken);

    public Task<HttpResponseMessage> Post(string path, string? json = null) =>
        Client.PostAsync(path, json is null ? null : Json(json), TestContext.Current.CancellationToken);

    public Task<HttpResponseMessage> Put(string path, string json) =>
        Client.PutAsync(path, Json(json), TestContext.Current.CancellationToken);

    public static StringContent Json(string json) => new(json, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));

    public static async Task<JsonElement> Body(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    /// <summary>Creates a session through the API and returns its id.</summary>
    public async Task<string> NewSession(string? label = null, bool force = false)
    {
        var response = await Post("/api/sessions", label is null ? $$"""{ "force": {{force.ToString().ToLowerInvariant()}} }""" : $$"""{ "label": "{{label}}", "force": {{force.ToString().ToLowerInvariant()}} }""");
        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        return (await Body(response)).GetProperty("session").GetProperty("id").GetString()!;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await App.DisposeAsync();
        Workspace.Dispose();
    }
}
