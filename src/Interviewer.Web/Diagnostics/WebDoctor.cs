using Interviewer.Core.Workspace;
using Interviewer.Web.Dtos;
using Interviewer.Web.Judgment;

namespace Interviewer.Web.Diagnostics;

/// <summary>
/// The checks of `interviewer doctor` (shared through <see cref="DoctorChecks"/>) plus the judgment engine: claude found,
/// the local tool the evaluator calls, and the workspace at &lt;repo&gt;/me. Nothing here checks speech: voice depends only
/// on the browser.
/// </summary>
public static class WebDoctor
{
    public static readonly TimeSpan ToolTimeout = TimeSpan.FromSeconds(30);

    public static async Task<IReadOnlyList<DoctorItem>> RunAsync(WorkspacePaths paths, JudgmentEnvironment judgment, CancellationToken cancellationToken)
    {
        var items = DoctorChecks.All(paths).Select(c => new DoctorItem(c.Name, c.Ok, c.Message, c.Fix)).ToList();
        items.Add(judgment.WorkspaceInRepo
            ? new DoctorItem("judgment-workspace", true, $"workspace is {judgment.Home}", null)
            : new DoctorItem(
                "judgment-workspace",
                false,
                judgment.RepoRoot is null
                    ? "repository root (ai-interviewer.slnx) not found: interviews and evaluations are unavailable"
                    : $"workspace {judgment.Home} is not {Path.Combine(judgment.RepoRoot, "me")}: interviews and evaluations are unavailable",
                "start the web host from the repository without --home / INTERVIEWER_HOME"));
        items.Add(judgment.ClaudePath is { } claude && File.Exists(claude)
            ? new DoctorItem("judgment-claude", true, $"claude found: {claude}", null)
            : new DoctorItem("judgment-claude", false, "claude (Claude Code) not found", $"install Claude Code and log in, or set {JudgmentEnvironment.ClaudePathVariable}"));
        items.Add(await LocalToolAsync(judgment, cancellationToken));
        return items;
    }

    /// <summary>`dotnet interviewer --version` from the repository root: the evaluator calls the CLI through it.</summary>
    private static async Task<DoctorItem> LocalToolAsync(JudgmentEnvironment judgment, CancellationToken cancellationToken)
    {
        const string fix = "run scripts/install-tool.ps1 (or .sh) from the repository root";
        if (judgment.RepoRoot is null)
        {
            return new DoctorItem("judgment-tool", false, "local tool not checked: repository root not found", fix);
        }

        try
        {
            var outcome = await ClaudeProcess.RunAsync(
                ClaudeCommand.Of("dotnet"),
                ["interviewer", "--version"],
                judgment.RepoRoot,
                judgment.ProcessEnvironment,
                string.Empty,
                ToolTimeout,
                cancellationToken);
            return outcome.ExitCode == 0
                ? new DoctorItem("judgment-tool", true, $"local tool: dotnet interviewer {outcome.Stdout.Trim()}", null)
                : new DoctorItem("judgment-tool", false, "local tool `dotnet interviewer` not available", fix);
        }
        catch (Errors.ApiException ex)
        {
            return new DoctorItem("judgment-tool", false, $"local tool check failed: {ex.Message}", fix);
        }
    }
}
