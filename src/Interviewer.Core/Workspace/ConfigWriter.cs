using Interviewer.Core.Json;

namespace Interviewer.Core.Workspace;

public static class ConfigWriter
{
    /// <summary>
    /// Validates <paramref name="config"/> with <see cref="ConfigLoader.Validate"/> and writes me/config.json atomically.
    /// Every issue becomes one "path: message" line in the <see cref="BlockedException"/> details; nothing is written then.
    /// </summary>
    public static void Save(WorkspacePaths paths, AppConfig config)
    {
        var issues = ConfigLoader.Validate(config);
        if (issues.Count > 0)
        {
            throw new BlockedException(
                $"config rejected: {issues.Count} issue(s); fix them and save again",
                [.. issues.Select(ToDetail)]);
        }

        AtomicFile.WriteAllText(paths.ConfigFile, JsonDefaults.Serialize(config) + "\n");
    }

    /// <summary>The validator messages start with the JSON path of the field ("budget.totalMinutes must be ..."): split it off.</summary>
    private static string ToDetail(string issue)
    {
        var space = issue.IndexOf(' ', StringComparison.Ordinal);
        return space <= 0 ? issue : $"{issue[..space]}: {issue[(space + 1)..]}";
    }
}
