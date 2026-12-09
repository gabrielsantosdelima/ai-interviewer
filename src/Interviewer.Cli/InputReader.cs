using System.Text;
using Interviewer.Core;

namespace Interviewer.Cli;

public static class InputReader
{
    /// <summary>`-` reads stdin; anything else is a file path relative to the current directory.</summary>
    public static (string Text, string Label) Read(string source, CliContext ctx)
    {
        if (source == "-")
        {
            return (ctx.In.ReadToEnd(), "stdin");
        }

        var path = Path.GetFullPath(source, ctx.CurrentDirectory);
        if (!File.Exists(path))
        {
            throw new InterviewerException($"file not found: {path} (pass a local file path or '-' for stdin; URLs are not supported)");
        }

        return (File.ReadAllText(path, new UTF8Encoding(false)), path);
    }
}
