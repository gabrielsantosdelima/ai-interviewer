using System.Reflection;

namespace Interviewer.Core.Workspace;

public static class EmbeddedResources
{
    private static readonly Assembly Assembly = typeof(EmbeddedResources).Assembly;

    public static string ReadText(string logicalName) =>
        TryReadText(logicalName)
        ?? throw new InterviewerException($"embedded resource '{logicalName}' not found in this build");

    public static string? TryReadText(string logicalName)
    {
        using var stream = Assembly.GetManifestResourceStream(logicalName);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static IReadOnlyList<string> List(string prefix) =>
        Assembly.GetManifestResourceNames()
            .Select(n => n.Replace('\\', '/'))
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
}
