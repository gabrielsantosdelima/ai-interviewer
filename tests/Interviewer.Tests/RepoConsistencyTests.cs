using System.Text.Json;
using System.Xml.Linq;
using Interviewer.Core.Rubric;
using Interviewer.Core.Workspace;
using Xunit;

namespace Interviewer.Tests;

/// <summary>
/// Checks that files of the repo agree with each other and with the code (spec 9). Checks about files that arrive in
/// later phases (the tool manifest) run only once the file exists, so they start guarding the moment it is added.
/// </summary>
public class RepoConsistencyTests
{
    private static readonly string Root = FindRoot();

    // Built from two pieces so this file never contains the forbidden name itself.
    private static readonly string ForbiddenName = "job" + "-hunt";

    private static readonly string[] SkippedDirectories = ["bin", "obj", ".git", ".vs", ".idea", "me", ".pipeline", "TestResults", "artifacts"];

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ai-interviewer.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("ai-interviewer.slnx not found above " + AppContext.BaseDirectory);
    }

    private static string Read(string relativePath) => File.ReadAllText(Path.Combine(Root, relativePath));

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    [Fact]
    public void Tool_manifest_version_matches_the_build_version()
    {
        Assert.SkipUnless(File.Exists(Path.Combine(Root, ".config", "dotnet-tools.json")), "the tool manifest is added with the distribution phase; this check starts guarding once it exists");

        var version = XDocument.Parse(Read("Directory.Build.props")).Descendants("Version").Single().Value;
        using var manifest = JsonDocument.Parse(Read(".config/dotnet-tools.json"));
        var tool = manifest.RootElement.GetProperty("tools").GetProperty("aiinterviewer.cli");

        Assert.Equal(version, tool.GetProperty("version").GetString());
        Assert.Contains("interviewer", tool.GetProperty("commands").EnumerateArray().Select(c => c.GetString()));
    }

    [Fact]
    public void Build_version_is_the_runtime_version()
    {
        var version = XDocument.Parse(Read("Directory.Build.props")).Descendants("Version").Single().Value;

        Assert.StartsWith(version, Interviewer.Core.VersionInfo.Current, StringComparison.Ordinal);
    }

    [Fact]
    public void Rubric_file_is_the_embedded_resource()
    {
        Assert.Equal(Normalize(Read("rubric/rubric.v1.json")), Normalize(EmbeddedResources.ReadText(RubricLoader.EmbeddedName)));
    }

    [Fact]
    public void Every_schema_file_is_embedded_unchanged_and_reachable_through_the_schema_command()
    {
        var files = Directory.EnumerateFiles(Path.Combine(Root, "schemas"), "*.schema.json").Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal).ToList();
        var expected = Interviewer.Cli.Commands.RubricCommands.SchemaNames.Select(n => $"{n}.schema.json").Order(StringComparer.Ordinal).ToList();

        Assert.Equal(expected, files);
        foreach (var file in files)
        {
            Assert.Equal(Normalize(Read($"schemas/{file}")), Normalize(EmbeddedResources.ReadText($"schemas/{file}")));
            using var doc = JsonDocument.Parse(Read($"schemas/{file}"));
            Assert.Equal("https://json-schema.org/draft/2020-12/schema", doc.RootElement.GetProperty("$schema").GetString());
        }
    }

    [Fact]
    public void Gitignore_keeps_the_private_workspace_and_pipeline_files_out_of_git()
    {
        var lines = Read(".gitignore").Split('\n').Select(l => l.Trim()).ToList();

        Assert.Contains("/me/", lines);
        Assert.Contains("/.pipeline/", lines);
    }

    [Fact]
    public void No_repo_file_mentions_the_forbidden_project_name()
    {
        var offenders = new List<string>();
        foreach (var file in RepoFiles(Root))
        {
            var text = File.ReadAllText(file);
            if (text.Contains(ForbiddenName, StringComparison.OrdinalIgnoreCase) || file.Contains(ForbiddenName, StringComparison.OrdinalIgnoreCase))
            {
                offenders.Add(Path.GetRelativePath(Root, file));
            }
        }

        Assert.Empty(offenders);
    }

    private static IEnumerable<string> RepoFiles(string directory)
    {
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            if (!IsBinary(file))
            {
                yield return file;
            }
        }

        foreach (var sub in Directory.EnumerateDirectories(directory))
        {
            if (SkippedDirectories.Contains(Path.GetFileName(sub), StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var file in RepoFiles(sub))
            {
                yield return file;
            }
        }
    }

    private static bool IsBinary(string file)
    {
        using var stream = File.OpenRead(file);
        var buffer = new byte[Math.Min(4096, stream.Length)];
        var read = stream.Read(buffer, 0, buffer.Length);
        return buffer.Take(read).Contains((byte)0);
    }
}
