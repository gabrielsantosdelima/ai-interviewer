using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Interviewer.Web.Tests;

public class LoopbackTests
{
    [Fact]
    public void Home_and_port_come_from_the_command_line_only_never_from_environment_variables()
    {
        // HOME is set on Linux, macOS and Git Bash; app configuration would expose it as "home".
        var options = WebApp.CommandLine(["--port", "5100"]);

        Assert.Null(options["home"]);
        Assert.Equal("5100", options["port"]);
        Assert.Equal("/tmp/w", WebApp.CommandLine(["--home", "/tmp/w"])["home"]);
    }

    [Theory]
    [InlineData(null, 5080)]
    [InlineData("", 5080)]
    [InlineData("1024", 1024)]
    [InlineData("65535", 65535)]
    public void Port_defaults_and_accepts_the_range(string? text, int expected)
    {
        Assert.Equal(expected, WebApp.ResolvePort(text));
    }

    [Theory]
    [InlineData("1023")]
    [InlineData("65536")]
    [InlineData("80")]
    [InlineData("abc")]
    [InlineData("-5")]
    public void Port_outside_the_range_is_rejected(string text)
    {
        Assert.Throws<InvalidOperationException>(() => WebApp.ResolvePort(text));
    }

    [Theory]
    [InlineData("http://0.0.0.0:{0}")]
    [InlineData("http://*:{0}")]
    [InlineData("http://192.168.1.10:{0}")]
    public async Task Server_listens_on_loopback_only_whatever_urls_say(string urlTemplate)
    {
        var port = FreePort();
        var otherPort = FreePort();
        var home = Path.Combine(Path.GetTempPath(), "iv-loop-" + Guid.NewGuid().ToString("N"));
        await using var app = WebApp.Build(["--home", home, "--port", port.ToString(), "--urls", string.Format(urlTemplate, otherPort)]);
        await app.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.ToList();

            Assert.NotEmpty(addresses);
            Assert.All(addresses, a => Assert.StartsWith($"http://127.0.0.1:{port}", a, StringComparison.Ordinal));

            using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
            var response = await client.GetAsync("/api/health", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData("--urls", true)]
    [InlineData("--port", false)]
    public async Task Startup_logs_one_information_line_when_urls_are_set_and_none_otherwise(string flag, bool expected)
    {
        var home = Path.Combine(Path.GetTempPath(), "iv-log-" + Guid.NewGuid().ToString("N"));
        var logs = new ListLoggerProvider();
        await using var app = WebApp.Build(
            ["--home", home, flag, flag == "--urls" ? "http://127.0.0.1:6123" : "5099"],
            builder =>
            {
                builder.WebHost.UseTestServer();
                builder.Logging.AddProvider(logs);
            });
        await app.StartAsync(TestContext.Current.CancellationToken);
        await app.StopAsync(TestContext.Current.CancellationToken);

        var lines = logs.Messages.Where(m => m.Contains("are ignored", StringComparison.Ordinal)).ToList();
        if (expected)
        {
            var line = Assert.Single(lines);
            Assert.Contains("127.0.0.1:5080", line, StringComparison.Ordinal);
            Assert.Contains(logs.Entries, e => e.Level == LogLevel.Information && e.Message == line);
        }
        else
        {
            Assert.Empty(lines);
        }
    }

    [Fact]
    public void Urls_requested_reads_the_option_and_both_environment_variables()
    {
        var empty = new ConfigurationBuilder().Build();
        var withUrls = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["urls"] = "http://*:1" }).Build();

        Assert.False(WebApp.UrlsRequested(empty, _ => null));
        Assert.False(WebApp.UrlsRequested(empty, _ => "  "));
        Assert.True(WebApp.UrlsRequested(withUrls, _ => null));
        Assert.True(WebApp.UrlsRequested(empty, name => name == "ASPNETCORE_URLS" ? "http://0.0.0.0:1" : null));
        Assert.True(WebApp.UrlsRequested(empty, name => name == "DOTNET_URLS" ? "http://0.0.0.0:1" : null));
    }

    private sealed class ListLoggerProvider : ILoggerProvider
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<(LogLevel Level, string Message)> _entries = new();

        public IReadOnlyList<(LogLevel Level, string Message)> Entries => [.. _entries];

        public IEnumerable<string> Messages => _entries.Select(e => e.Message);

        public ILogger CreateLogger(string categoryName) => new Sink(_entries);

        public void Dispose()
        {
        }

        private sealed class Sink(System.Collections.Concurrent.ConcurrentQueue<(LogLevel Level, string Message)> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                entries.Enqueue((logLevel, formatter(state, exception)));
        }
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
