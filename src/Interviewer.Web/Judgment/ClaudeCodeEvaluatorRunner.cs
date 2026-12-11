using System.Text.Json;
using Interviewer.Core.Sessions;
using Interviewer.Web.Errors;

namespace Interviewer.Web.Judgment;

/// <summary>
/// Runs the evaluator once: it writes <c>me/sessions/&lt;id&gt;/evaluation.&lt;phase&gt;.draft.json</c>. It never saves
/// the evaluation: the host submits the draft through the Core.
/// </summary>
public interface IEvaluatorRunner
{
    /// <summary>
    /// First launch when <paramref name="issueLines"/> is null; otherwise a re-launch that receives the Core's issue
    /// lines verbatim (as in CLAUDE.md).
    /// </summary>
    Task RunAsync(string sessionId, TurnPhase phase, IReadOnlyList<string>? issueLines, CancellationToken cancellationToken);
}

/// <summary>
/// A fresh `claude -p` per evaluation (a clean context: the separate judge of AGENTS.md principle 6). The system prompt is
/// the body of <c>.claude/agents/interview-evaluator.md</c>, read from the repository at run time: there is no copy of it
/// in code.
/// </summary>
public sealed class ClaudeCodeEvaluatorRunner(JudgmentEnvironment environment, ILogger<ClaudeCodeEvaluatorRunner> logger) : IEvaluatorRunner
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(6);

    /// <summary>
    /// The flags of the evaluator process. The input ("session &lt;id&gt;, phase &lt;phase&gt;" plus any issue lines,
    /// which may quote answers) goes on stdin, never in argv.
    /// </summary>
    public IReadOnlyList<string> Arguments(string sessionId, string repoRoot) =>
    [
        "-p",
        "--output-format", "json",
        "--no-session-persistence",
        "--append-system-prompt", EvaluatorPrompt.Load(repoRoot),
        // Writes are granted by an Edit rule scoped to the session folder: Claude Code checks file-writing tools against
        // Edit(...) rules (a Write(path) rule, the spec's first form, was denied in the manual run).
        "--allowedTools", "Read", $"Edit(me/sessions/{sessionId}/**)", "Bash(dotnet interviewer:*)",
        .. environment.ModelArguments,
    ];

    /// <summary>The evaluator's input, as the main agent passes it in CLAUDE.md.</summary>
    public static string Input(string sessionId, TurnPhase phase, IReadOnlyList<string>? issueLines) =>
        $"session {sessionId}, phase {WireNames.Of(phase)}"
        + (issueLines is null || issueLines.Count == 0 ? string.Empty : "\n" + string.Join('\n', issueLines))
        + "\n";

    public async Task RunAsync(string sessionId, TurnPhase phase, IReadOnlyList<string>? issueLines, CancellationToken cancellationToken)
    {
        var root = environment.WorkingDirectory;
        var outcome = await ClaudeProcess.RunAsync(
            environment.Command,
            Arguments(sessionId, root),
            root,
            environment.ProcessEnvironment,
            Input(sessionId, phase, issueLines),
            Timeout,
            cancellationToken);
        if (outcome.ExitCode != 0 || IsError(outcome.Stdout))
        {
            logger.LogWarning("Evaluator for session {Session} exited with {ExitCode}; stderr (truncated): {Stderr}", sessionId, outcome.ExitCode, outcome.Stderr);
            throw ApiException.JudgmentUnavailable($"the evaluator (claude) failed with exit code {outcome.ExitCode}; check that Claude Code is installed and logged in");
        }
    }

    private static bool IsError(string stdout)
    {
        try
        {
            using var doc = JsonDocument.Parse(stdout);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("is_error", out var e)
                && e.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

/// <summary>Reads the evaluator prompt from the repository: the single source is .claude/agents/interview-evaluator.md.</summary>
public static class EvaluatorPrompt
{
    public const string RelativePath = ".claude/agents/interview-evaluator.md";

    /// <summary>The agent file without its YAML frontmatter.</summary>
    public static string Load(string repoRoot)
    {
        var path = Path.Combine(repoRoot, RelativePath);
        if (!File.Exists(path))
        {
            throw ApiException.JudgmentUnavailable($"the evaluator prompt {RelativePath} is missing from the repository");
        }

        return StripFrontmatter(File.ReadAllText(path));
    }

    public static string StripFrontmatter(string text)
    {
        text = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (!text.StartsWith("---\n", StringComparison.Ordinal))
        {
            return text.Trim();
        }

        var end = text.IndexOf("\n---\n", 3, StringComparison.Ordinal);
        return end < 0 ? text.Trim() : text[(end + 5)..].Trim();
    }
}
