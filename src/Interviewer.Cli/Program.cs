using Interviewer.Core;

namespace Interviewer.Cli;

internal static class Program
{
    internal static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--version")
        {
            Console.Out.WriteLine($"interviewer {VersionInfo.Current}");
            return 0;
        }

        Console.Error.WriteLine("usage: interviewer --version");
        return 2;
    }
}
