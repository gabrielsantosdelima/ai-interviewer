using System.Text.RegularExpressions;
using Interviewer.Cli;
using Xunit;

namespace Interviewer.Tests;

// Distribution and docs checks (spec 9 and 10, phase F8): links resolve, the CLI reference is complete, the scripts exist.
public partial class RepoConsistencyTests
{
    private static readonly string[] DocFiles =
    [
        "README.md", "CONTRIBUTING.md", "SECURITY.md", "CHANGELOG.md", "AGENTS.md", "CLAUDE.md",
        "docs/ARCHITECTURE.md", "docs/HOW-TO-RUN.md", "docs/cli.md",
    ];

    private static IEnumerable<string> LinkedMarkdownFiles()
    {
        foreach (var file in DocFiles)
        {
            yield return file;
        }

        foreach (var dir in new[] { "workflows", ".claude/commands", ".claude/agents" })
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, dir), "*.md").Order(StringComparer.Ordinal))
            {
                yield return Path.GetRelativePath(Root, file).Replace('\\', '/');
            }
        }
    }

    [GeneratedRegex(@"\[[^\]]*\]\(([^)\s]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"`((?:docs|scripts|workflows|rubric|schemas|\.claude)/[A-Za-z0-9_./-]+\.(?:md|ps1|sh|json))`|\b(CONTRIBUTING|SECURITY|README|CHANGELOG|LICENSE)(\.md)?\b", RegexOptions.CultureInvariant)]
    private static partial Regex PathMention();

    [Fact]
    public void Every_relative_markdown_link_resolves_to_an_existing_file()
    {
        var broken = new List<string>();
        foreach (var file in LinkedMarkdownFiles())
        {
            var dir = Path.GetDirectoryName(Path.Combine(Root, file))!;
            foreach (Match m in MarkdownLink().Matches(Read(file)))
            {
                var target = m.Groups[1].Value;
                if (target.StartsWith("http", StringComparison.OrdinalIgnoreCase) || target.StartsWith('#') || target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var path = target.Split('#')[0];
                if (!File.Exists(Path.GetFullPath(Path.Combine(dir, path))) && !Directory.Exists(Path.GetFullPath(Path.Combine(dir, path))))
                {
                    broken.Add($"{file}: {target}");
                }
            }
        }

        Assert.Empty(broken);
    }

    [Fact]
    public void Repo_paths_mentioned_in_backticks_by_the_agent_files_exist()
    {
        var missing = new List<string>();
        foreach (var file in LinkedMarkdownFiles())
        {
            foreach (Match m in PathMention().Matches(Read(file)))
            {
                var relative = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value + (m.Groups[2].Value == "LICENSE" ? string.Empty : ".md");
                if (relative.Contains('<', StringComparison.Ordinal) || relative.Contains('*', StringComparison.Ordinal))
                {
                    continue;
                }

                if (!File.Exists(Path.Combine(Root, relative)))
                {
                    missing.Add($"{file}: {relative}");
                }
            }
        }

        Assert.Empty(missing.Distinct());
    }

    [Fact]
    public void Cli_reference_documents_every_command_and_option()
    {
        var doc = Normalize(Read("docs/cli.md"));
        var missing = new List<string>();
        foreach (var command in App.Commands)
        {
            if (!doc.Contains($"interviewer {command.Path}", StringComparison.Ordinal))
            {
                missing.Add($"command: {command.Path}");
            }

            foreach (var option in command.Options)
            {
                if (!doc.Contains($"--{option.Name}", StringComparison.Ordinal))
                {
                    missing.Add($"option: {command.Path} --{option.Name}");
                }
            }
        }

        foreach (var code in new[] { "| 0 |", "| 1 |", "| 2 |", "| 3 |", "| 4 |", "| 130 |" })
        {
            if (!doc.Contains(code, StringComparison.Ordinal))
            {
                missing.Add($"exit code row: {code}");
            }
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void Changelog_has_an_entry_for_the_current_version()
    {
        var version = System.Xml.Linq.XDocument.Parse(Read("Directory.Build.props")).Descendants("Version").Single().Value;

        Assert.Contains($"## [{version}]", Read("CHANGELOG.md"), StringComparison.Ordinal);
        Assert.Contains("## Unreleased", Read("CHANGELOG.md"), StringComparison.Ordinal);
    }

    [Fact]
    public void Install_scripts_exist_and_fail_loudly()
    {
        var ps1 = Read("scripts/install-tool.ps1");
        var sh = Normalize(Read("scripts/install-tool.sh"));

        Assert.Contains("$ErrorActionPreference = 'Stop'", ps1, StringComparison.Ordinal);
        Assert.StartsWith("#!/usr/bin/env bash\n", sh, StringComparison.Ordinal);
        Assert.Contains("set -euo pipefail", sh, StringComparison.Ordinal);
        foreach (var script in new[] { ps1, sh })
        {
            Assert.Contains("dotnet pack src/Interviewer.Cli -c Release -o artifacts/nupkg", script, StringComparison.Ordinal);
            Assert.Contains("aiinterviewer.cli", script, StringComparison.Ordinal);
            Assert.Contains("dotnet tool restore", script, StringComparison.Ordinal);
            Assert.Contains("dotnet interviewer --version", script, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Gitattributes_keeps_shell_scripts_on_lf_and_powershell_on_crlf()
    {
        var text = Normalize(Read(".gitattributes"));

        Assert.Contains("*.sh text eol=lf", text, StringComparison.Ordinal);
        Assert.Contains("*.ps1 text eol=crlf", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Ci_smoke_tests_the_installed_tool_on_both_operating_systems()
    {
        var ci = Normalize(Read(".github/workflows/ci.yml"));

        Assert.Contains("scripts/install-tool.sh", ci, StringComparison.Ordinal);
        Assert.Contains("scripts/install-tool.ps1", ci, StringComparison.Ordinal);
        Assert.Contains("dotnet interviewer doctor", ci, StringComparison.Ordinal);
        Assert.Contains("dotnet interviewer --version", ci, StringComparison.Ordinal);
    }

    [Fact]
    public void License_is_mit_for_2026()
    {
        var license = Read("LICENSE");

        Assert.StartsWith("MIT License", license, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) 2026 ", license, StringComparison.Ordinal);
    }
}
