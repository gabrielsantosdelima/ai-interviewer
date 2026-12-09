using Interviewer.Core.Json;

namespace Interviewer.Core.Workspace;

public static class WorkspaceInitializer
{
    /// <summary>Copies the embedded scaffold and creates cv/, sessions/ and tmp/. Returns the paths written.</summary>
    public static IReadOnlyList<string> Init(WorkspacePaths paths, bool force)
    {
        if (File.Exists(paths.ConfigFile) && !force)
        {
            throw new InterviewerException(
                $"workspace already initialized: {paths.ConfigFile} exists. Pass --force to overwrite config.json and README.md.");
        }

        var created = new List<string>();
        foreach (var dir in new[] { paths.Home, paths.CvDir, paths.SessionsDir, paths.TmpDir })
        {
            Directory.CreateDirectory(dir);
            created.Add(dir);
        }

        AtomicFile.WriteAllText(paths.ConfigFile, EmbeddedResources.ReadText("scaffold/config.json"));
        created.Add(paths.ConfigFile);
        AtomicFile.WriteAllText(paths.ReadmeFile, EmbeddedResources.ReadText("scaffold/README.md"));
        created.Add(paths.ReadmeFile);
        return created;
    }
}
