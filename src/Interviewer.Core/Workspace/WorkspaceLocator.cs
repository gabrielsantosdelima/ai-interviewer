namespace Interviewer.Core.Workspace;

public static class WorkspaceLocator
{
    public const string HomeEnvVar = "INTERVIEWER_HOME";

    /// <summary>--home, then INTERVIEWER_HOME, then &lt;cwd&gt;/me; absolute and normalized.</summary>
    public static string ResolveHome(string? homeOverride, Func<string, string?> getEnv, string cwd)
    {
        var fromEnv = getEnv(HomeEnvVar);
        var chosen = !string.IsNullOrWhiteSpace(homeOverride) ? homeOverride
            : !string.IsNullOrWhiteSpace(fromEnv) ? fromEnv
            : "me";
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(chosen, cwd));
    }
}
