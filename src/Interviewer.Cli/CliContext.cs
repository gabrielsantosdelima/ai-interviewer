using System.Text;

namespace Interviewer.Cli;

/// <summary>Everything the CLI touches from the outside; tests inject their own.</summary>
public sealed record CliContext(
    TextReader In,
    TextWriter Out,
    TextWriter Err,
    TimeProvider Clock,
    Func<string, string?> GetEnv,
    string CurrentDirectory,
    bool ColorEnabled)
{
    public static CliContext FromConsole()
    {
        var utf8 = new UTF8Encoding(false);
        return new CliContext(
            new StreamReader(Console.OpenStandardInput(), utf8),
            new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" },
            new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true, NewLine = "\n" },
            TimeProvider.System,
            Environment.GetEnvironmentVariable,
            Directory.GetCurrentDirectory(),
            Environment.GetEnvironmentVariable("NO_COLOR") is null && !Console.IsOutputRedirected);
    }
}
