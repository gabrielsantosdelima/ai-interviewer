using Interviewer.Core.Workspace;

namespace Interviewer.Tests.Support;

public sealed class TempWorkspace : IDisposable
{
    public TempWorkspace(bool init = true)
    {
        Root = Path.Combine(Path.GetTempPath(), "interviewer-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Paths = new WorkspacePaths(Path.Combine(Root, "me"));
        if (init)
        {
            WorkspaceInitializer.Init(Paths, force: false);
        }
    }

    public string Root { get; }

    public WorkspacePaths Paths { get; }

    public string Home => Paths.Home;

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Best effort cleanup of a temp folder.
        }
    }
}
