namespace Interviewer.Web.Tests;

public class LoopbackTests
{
    [Theory]
    [InlineData("http://0.0.0.0:5080")]
    [InlineData("http://*:5080")]
    [InlineData("http://192.168.1.10:5080")]
    [InlineData("http://127.0.0.1:5080;http://0.0.0.0:5081")]
    public void Non_loopback_url_is_rejected(string urls)
    {
        Assert.Throws<InvalidOperationException>(() => WebApp.Build(["--urls", urls]));
    }

    [Theory]
    [InlineData("http://127.0.0.1:5090")]
    [InlineData("http://localhost:5090")]
    [InlineData("http://[::1]:5090")]
    public void Loopback_url_is_accepted(string urls)
    {
        using var app = WebApp.Build(["--urls", urls]);

        Assert.NotNull(app);
    }

    [Fact]
    public void Default_is_loopback()
    {
        Assert.StartsWith("http://127.0.0.1:", WebApp.DefaultUrl, StringComparison.Ordinal);
    }
}
