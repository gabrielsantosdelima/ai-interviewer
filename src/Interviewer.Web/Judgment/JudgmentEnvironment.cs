using Interviewer.Web.Errors;

namespace Interviewer.Web.Judgment;

/// <summary>Whether judgment (interview questions, evaluations) can run; null reason means it can.</summary>
public interface IJudgmentGate
{
    /// <summary>Why judgment cannot run, with the fix, or null when it can.</summary>
    string? UnavailableReason { get; }

    /// <summary>Throws 503 <c>judgment_unavailable</c> with the reason.</summary>
    void EnsureAvailable()
    {
        if (UnavailableReason is { } reason)
        {
            throw ApiException.JudgmentUnavailable(reason);
        }
    }
}

/// <summary>
/// Where `claude` is and how it runs for this host: <c>INTERVIEWER_CLAUDE_PATH</c> or PATH, the optional model
/// (<c>INTERVIEWER_CLAUDE_MODEL</c>), the repository root as working directory and the workspace, which must be
/// <c>&lt;repo&gt;/me</c> because the agents use paths relative to the repository root.
/// </summary>
public sealed class JudgmentEnvironment : IJudgmentGate
{
    private readonly ClaudeCommand? _command;

    public const string ClaudePathVariable = "INTERVIEWER_CLAUDE_PATH";
    public const string ClaudeModelVariable = "INTERVIEWER_CLAUDE_MODEL";

    public JudgmentEnvironment(WebOptions options)
        : this(options, Environment.GetEnvironmentVariable)
    {
    }

    /// <summary>Tests pass <paramref name="command"/> to run a fake claude (a script host plus the script).</summary>
    internal JudgmentEnvironment(WebOptions options, Func<string, string?> environment, ClaudeCommand? command = null)
    {
        _command = command;
        Home = Path.GetFullPath(options.Home);
        RepoRoot = options.RepoRoot;
        Model = string.IsNullOrWhiteSpace(environment(ClaudeModelVariable)) ? null : environment(ClaudeModelVariable)!.Trim();
        var configured = environment(ClaudePathVariable);
        ClaudePath = string.IsNullOrWhiteSpace(configured) ? FindOnPath(environment("PATH")) : configured.Trim();
        WorkspaceInRepo = RepoRoot is not null && SamePath(Home, Path.Combine(RepoRoot, "me"));
        UnavailableReason = Reason(configured);
    }

    public string Home { get; }

    public string? RepoRoot { get; }

    public string? ClaudePath { get; }

    public string? Model { get; }

    public bool WorkspaceInRepo { get; }

    public string? UnavailableReason { get; }

    public ClaudeCommand Command => _command ?? (ClaudePath is null
        ? throw ApiException.JudgmentUnavailable(UnavailableReason ?? "claude not found")
        : ClaudeCommand.Of(ClaudePath));

    /// <summary>Environment of every claude process: the workspace the CLI and the agents use.</summary>
    public IReadOnlyDictionary<string, string> ProcessEnvironment => new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["INTERVIEWER_HOME"] = Home,
    };

    public string WorkingDirectory => RepoRoot ?? throw ApiException.JudgmentUnavailable(UnavailableReason ?? "repository root not found");

    /// <summary>--model when INTERVIEWER_CLAUDE_MODEL is set.</summary>
    public IEnumerable<string> ModelArguments => Model is null ? [] : ["--model", Model];

    /// <summary>
    /// The first claude on PATH. On Windows the npm shim is a .cmd that would re-parse our arguments through cmd.exe, so
    /// the native claude.exe it wraps is used instead.
    /// </summary>
    internal static string? FindOnPath(string? path)
    {
        var windows = OperatingSystem.IsWindows();
        foreach (var dir in (path ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (windows)
            {
                var exe = Path.Combine(dir, "claude.exe");
                if (File.Exists(exe))
                {
                    return exe;
                }

                if (File.Exists(Path.Combine(dir, "claude.cmd")))
                {
                    var wrapped = Path.Combine(dir, "node_modules", "@anthropic-ai", "claude-code", "bin", "claude.exe");
                    if (File.Exists(wrapped))
                    {
                        return wrapped;
                    }
                }
            }
            else if (File.Exists(Path.Combine(dir, "claude")))
            {
                return Path.Combine(dir, "claude");
            }
        }

        return null;
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private string? Reason(string? configured)
    {
        if (RepoRoot is null)
        {
            return "the repository root (ai-interviewer.slnx) was not found: start the web host from the repository";
        }

        if (!WorkspaceInRepo)
        {
            return $"judgment needs the workspace at {Path.Combine(RepoRoot, "me")} (the agents use paths relative to the repository); this host uses {Home}. Start it without --home / INTERVIEWER_HOME";
        }

        if (ClaudePath is null)
        {
            return "claude (Claude Code) was not found on PATH: install it and log in, or set INTERVIEWER_CLAUDE_PATH";
        }

        if (!File.Exists(ClaudePath))
        {
            return $"{ClaudePathVariable} points to a file that does not exist: {configured}";
        }

        if (OperatingSystem.IsWindows() && (ClaudePath.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || ClaudePath.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)))
        {
            return $"{ClaudePathVariable} points to a batch file ({ClaudePath}): cmd.exe would re-parse the arguments. Point it to claude.exe (for npm installs: node_modules\\@anthropic-ai\\claude-code\\bin\\claude.exe next to claude.cmd)";
        }

        return null;
    }
}
