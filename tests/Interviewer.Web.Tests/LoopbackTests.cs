using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace Interviewer.Web.Tests;

public class LoopbackTests
{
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

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
