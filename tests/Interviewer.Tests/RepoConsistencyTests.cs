using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Interviewer.Cli;
using Interviewer.Core.Rubric;
using Interviewer.Core.Workspace;
using Xunit;

namespace Interviewer.Tests;

/// <summary>
/// Checks that files of the repo agree with each other and with the code (spec 9). Checks about files that arrive in
/// later phases (the tool manifest) run only once the file exists, so they start guarding the moment it is added.
/// </summary>
public partial class RepoConsistencyTests
{
    private static readonly string Root = FindRoot();

    // Built from two pieces so this file never contains the forbidden name itself.
    private static readonly string ForbiddenName = "job" + "-hunt";

    private static readonly string[] SkippedDirectories = ["bin", "obj", ".git", ".vs", ".idea", "me", ".pipeline", "TestResults", "artifacts", "node_modules", "wwwroot", ".review", "dist", ".taste-skill", "shots", "test-results", "playwright-report"];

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

    // ---- Judgment layer (spec 4): the agent files must only use what the CLI really offers. ----

    private static readonly string[] GlobalOptions = ["home", "version", "help"];

    /// <summary>AGENTS.md, CLAUDE.md, workflows, slash commands and subagents: every file the agent follows.</summary>
    private static IEnumerable<string> JudgmentFiles()
    {
        yield return "AGENTS.md";
        yield return "CLAUDE.md";
        foreach (var dir in new[] { "workflows", ".claude/commands", ".claude/agents" })
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, dir), "*.md").Order(StringComparer.Ordinal))
            {
                yield return Path.GetRelativePath(Root, file).Replace('\\', '/');
            }
        }
    }

    [Fact]
    public void Judgment_layer_files_exist()
    {
        string[] expected =
        [
            "AGENTS.md", "CLAUDE.md", ".claude/settings.json", ".claude/agents/interview-evaluator.md",
            "workflows/setup.md", "workflows/pitch.md", "workflows/interview.md", "workflows/feedback.md",
            ".claude/commands/setup.md", ".claude/commands/pitch.md", ".claude/commands/interview.md",
            ".claude/commands/feedback.md", ".claude/commands/history.md",
        ];

        var missing = expected.Where(f => !File.Exists(Path.Combine(Root, f))).ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void Every_cli_command_and_option_referenced_by_the_agent_files_exists()
    {
        var commands = App.Commands.ToDictionary(c => c.Path, StringComparer.Ordinal);
        var problems = new List<string>();
        var seen = 0;
        foreach (var file in JudgmentFiles())
        {
            foreach (var line in Normalize(Read(file)).Split('\n'))
            {
                foreach (Match m in CliInvocation().Matches(line))
                {
                    seen++;
                    var two = m.Groups[2].Success ? $"{m.Groups[1].Value} {m.Groups[2].Value}" : null;
                    var spec = two is not null && commands.TryGetValue(two, out var s2) ? s2
                        : commands.TryGetValue(m.Groups[1].Value, out var s1) ? s1
                        : null;
                    if (spec is null)
                    {
                        problems.Add($"{file}: unknown command `{m.Value}`");
                        continue;
                    }

                    // Options written after the command, up to the end of the inline code span or line.
                    var rest = line[(m.Index + m.Length)..];
                    var end = rest.IndexOf('`', StringComparison.Ordinal);
                    var segment = end >= 0 ? rest[..end] : rest;
                    foreach (Match o in CliOption().Matches(segment))
                    {
                        var name = o.Groups[1].Value;
                        if (!spec.Options.Any(x => x.Name == name) && !GlobalOptions.Contains(name))
                        {
                            problems.Add($"{file}: `{spec.Path}` has no option --{name}");
                        }
                    }
                }
            }
        }

        Assert.True(seen > 20, $"expected the agent files to reference the CLI, found {seen} invocations");
        Assert.Empty(problems);
    }

    [Fact]
    public void Every_cli_command_is_documented_for_the_agent()
    {
        var agents = Normalize(Read("AGENTS.md"));
        var missing = App.Commands.Select(c => c.Path).Where(p => !agents.Contains($"dotnet interviewer {p}", StringComparison.Ordinal)
            && !agents.Contains($"`{p} ", StringComparison.Ordinal)).ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void Every_slash_command_maps_to_an_existing_workflow_or_cli_command()
    {
        var problems = new List<string>();
        var referencedWorkflows = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, ".claude", "commands"), "*.md"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var text = Normalize(File.ReadAllText(file));
            if (!text.StartsWith("---\n", StringComparison.Ordinal) || !FrontMatterDescription().IsMatch(text))
            {
                problems.Add($"{name}: missing front matter with a description");
            }

            var workflows = WorkflowReference().Matches(text).Select(m => m.Groups[1].Value).ToList();
            referencedWorkflows.UnionWith(workflows);
            if (workflows.Count == 0 && !CliInvocation().IsMatch(text))
            {
                problems.Add($"{name}: points to no workflow and no CLI command");
            }

            if (!Normalize(Read("CLAUDE.md")).Contains($"/{name}", StringComparison.Ordinal))
            {
                problems.Add($"{name}: not listed in CLAUDE.md");
            }
        }

        foreach (var workflow in Directory.EnumerateFiles(Path.Combine(Root, "workflows"), "*.md").Select(Path.GetFileNameWithoutExtension))
        {
            if (!referencedWorkflows.Contains(workflow!))
            {
                problems.Add($"workflows/{workflow}.md: no slash command leads to it");
            }
        }

        Assert.Empty(problems);
    }

    [Fact]
    public void Every_workflow_referenced_by_the_agent_files_exists()
    {
        var missing = JudgmentFiles()
            .SelectMany(f => WorkflowReference().Matches(Read(f)).Select(m => (File: f, Workflow: m.Groups[1].Value)))
            .Where(r => !File.Exists(Path.Combine(Root, "workflows", r.Workflow + ".md")))
            .Select(r => $"{r.File}: workflows/{r.Workflow}.md")
            .Distinct()
            .ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void Workflows_follow_the_common_format()
    {
        var problems = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "workflows"), "*.md"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var text = Normalize(File.ReadAllText(file));
            foreach (var required in new[] { $"# Workflow: {name}\n", "\n**Goal:** ", "\n**Input:** ", "\n**Done when:** ", "\n## Steps\n", "\n1. **" })
            {
                if (!text.Contains(required, StringComparison.Ordinal) && !text.StartsWith(required.TrimStart('\n'), StringComparison.Ordinal))
                {
                    problems.Add($"{name}: missing '{required.Trim()}'");
                }
            }
        }

        Assert.Empty(problems);
    }

    [Fact]
    public void Evaluator_subagent_is_declared_and_used_by_name()
    {
        var text = Normalize(Read(".claude/agents/interview-evaluator.md"));

        Assert.StartsWith("---\nname: interview-evaluator\n", text, StringComparison.Ordinal);
        Assert.Contains("\ntools: Read, Write, Bash\n", text, StringComparison.Ordinal);
        Assert.Contains("--dry-run", text, StringComparison.Ordinal);
        Assert.Contains("interview-evaluator", Read("CLAUDE.md"), StringComparison.Ordinal);
        Assert.Contains("interview-evaluator", Read("workflows/pitch.md"), StringComparison.Ordinal);
        Assert.Contains("interview-evaluator", Read("workflows/feedback.md"), StringComparison.Ordinal);
    }

    [Fact]
    public void Claude_settings_disable_ai_attribution_and_allow_the_cli()
    {
        using var settings = JsonDocument.Parse(Read(".claude/settings.json"));
        var root = settings.RootElement;
        var permissions = root.GetProperty("permissions");
        var allow = permissions.GetProperty("allow").EnumerateArray().Select(e => e.GetString()).Order(StringComparer.Ordinal).ToList();
        string[] expected =
        [
            "Bash(dotnet interviewer:*)",
            "Bash(dotnet tool run interviewer:*)",
            "Bash(dotnet build:*)",
            "Bash(dotnet test:*)",
            "Bash(dotnet format:*)",
            "Read(me/**)",
            "Edit(me/**)",
            "Bash(npm run:*)",
            "Bash(npm test:*)",
            "Bash(npx playwright:*)",
        ];

        Assert.Equal(JsonValueKind.False, root.GetProperty("includeCoAuthoredBy").ValueKind);
        Assert.Equal(expected.Order(StringComparer.Ordinal), allow);

        // Spec 4.3 is exact: only these top-level keys and only `allow` under permissions (no deny, hooks or mode overrides).
        Assert.Equal(
            new[] { "$schema", "includeCoAuthoredBy", "permissions" },
            root.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "allow" }, permissions.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public void Claude_md_imports_agents_md_and_keeps_the_authorship_rule()
    {
        var text = Normalize(Read("CLAUDE.md"));

        Assert.StartsWith("@AGENTS.md\n", text, StringComparison.Ordinal);
        Assert.Contains("commits are authored by the maintainer only", text, StringComparison.Ordinal);
        Assert.Contains("Never add `Co-Authored-By: Claude`", text, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"dotnet interviewer ([a-z]+)(?: ([a-z]+))?", RegexOptions.CultureInvariant)]
    private static partial Regex CliInvocation();

    [GeneratedRegex(@"(?<![\w-])--([a-z][a-z-]*)", RegexOptions.CultureInvariant)]
    private static partial Regex CliOption();

    [GeneratedRegex(@"workflows/([a-z-]+)\.md", RegexOptions.CultureInvariant)]
    private static partial Regex WorkflowReference();

    [GeneratedRegex(@"^description: \S", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex FrontMatterDescription();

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
