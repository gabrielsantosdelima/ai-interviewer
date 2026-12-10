namespace Interviewer.Web;

/// <summary>Resolved host settings: where the workspace is, where the repository is (null when not found) and which port serves the app.</summary>
public sealed record WebOptions(string Home, string? RepoRoot, int Port, bool Development)
{
    public const int MinPort = 1024;
    public const int MaxPort = 65535;
    public const int DefaultPort = 5080;

    /// <summary>Host header values accepted (DNS rebinding guard).</summary>
    public IReadOnlyList<string> AllowedHosts => [$"127.0.0.1:{Port}", $"localhost:{Port}"];

    /// <summary>Origins allowed to call the API; the Vite dev server is allowed in Development only.</summary>
    public IReadOnlyList<string> AllowedOrigins =>
        Development
            ? [$"http://127.0.0.1:{Port}", $"http://localhost:{Port}", "http://127.0.0.1:5173", "http://localhost:5173"]
            : [$"http://127.0.0.1:{Port}", $"http://localhost:{Port}"];
}
