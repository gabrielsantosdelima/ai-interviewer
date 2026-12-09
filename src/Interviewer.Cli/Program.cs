namespace Interviewer.Cli;

internal static class Program
{
    internal static int Main(string[] args) => App.Run(args, CliContext.FromConsole());
}
