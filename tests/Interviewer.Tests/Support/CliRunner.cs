using Interviewer.Cli;

namespace Interviewer.Tests.Support;

public sealed record CliResult(int Exit, string Out, string Err);

public static class CliRunner
{
    public static CliResult Run(string home, FakeClock? clock, string? stdin, params string[] args)
    {
        var env = new Dictionary<string, string?>
        {
            ["INTERVIEWER_HOME"] = home,
            ["NO_COLOR"] = "1",
        };
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var ctx = new CliContext(
            new StringReader(stdin ?? string.Empty),
            stdout,
            stderr,
            clock ?? new FakeClock(),
            name => env.GetValueOrDefault(name),
            Path.GetTempPath(),
            ColorEnabled: false);
        var exit = App.Run(args, ctx);
        return new CliResult(exit, stdout.ToString(), stderr.ToString());
    }

    public static CliResult Run(TempWorkspace ws, params string[] args) => Run(ws.Home, null, null, args);
}
