using System.Text.RegularExpressions;

namespace Interviewer.Core.Workspace;

public sealed class WorkspacePaths(string home)
{
    private static readonly Regex SessionIdPattern =
        new(@"^[0-9]{8}-[0-9]{4}(-[a-z0-9-]{1,40})?\z", RegexOptions.CultureInvariant);

    public string Home { get; } = home;
    public string ConfigFile => Path.Combine(Home, "config.json");
    public string ReadmeFile => Path.Combine(Home, "README.md");
    public string CvDir => Path.Combine(Home, "cv");
    public string CvText => Path.Combine(Home, "cv.txt");
    public string CvMeta => Path.Combine(Home, "cv.meta.json");
    public string TmpDir => Path.Combine(Home, "tmp");
    public string HistoryFile => Path.Combine(Home, "HISTORY.md");
    public string SessionsDir => Path.Combine(Home, "sessions");

    public static bool IsValidSessionId(string id) => SessionIdPattern.IsMatch(id);

    /// <summary>Validates the id (no traversal possible) and returns the session folder.</summary>
    public string SessionDir(string id)
    {
        if (!IsValidSessionId(id))
        {
            throw new UsageException(
                $"invalid session id '{id}': expected yyyyMMdd-HHmm or yyyyMMdd-HHmm-<slug> (e.g. 20261209-1430-acme)");
        }

        return Path.Combine(SessionsDir, id);
    }
}
