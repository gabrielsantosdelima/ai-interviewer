using Interviewer.Core;

namespace Interviewer.Cli;

internal static class Program
{
    internal static int Main(string[] args)
    {
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            Environment.Exit(ExitCodes.Interrupted);
        };
        return App.Run(args, CliContext.FromConsole());
    }
}
