using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Interviewer.Web.Errors;

namespace Interviewer.Web.Judgment;

/// <summary>
/// The interviewer as a long-lived `claude -p` process per session in stream-json mode (spec 1.2): read-only tools,
/// working directory = repository root, <c>prompts/web-interviewer.md</c> appended to the system prompt. A conversation
/// idle for <see cref="IdleTimeout"/> is shut down; a lost one is started again and receives the reconstruct message.
/// </summary>
public sealed class ClaudeCodeInterviewer : IInterviewerAgent, IAsyncDisposable
{
    public const string PromptResource = "prompts/web-interviewer.md";
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ReplyTimeout = TimeSpan.FromMinutes(4);

    private static readonly string[] DisallowedTools = ["Bash", "Write", "Edit", "NotebookEdit", "WebFetch", "WebSearch", "Task"];

    private readonly JudgmentEnvironment _environment;
    private readonly TimeProvider _clock;
    private readonly ILogger<ClaudeCodeInterviewer> _logger;
    private readonly ConcurrentDictionary<string, Conversation> _conversations = new(StringComparer.Ordinal);
    private readonly ITimer _sweeper;

    public ClaudeCodeInterviewer(JudgmentEnvironment environment, TimeProvider clock, ILogger<ClaudeCodeInterviewer> logger)
    {
        _environment = environment;
        _clock = clock;
        _logger = logger;
        _sweeper = clock.CreateTimer(_ => _ = SweepAsync(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    /// <summary>The prompt of the web host mode, embedded in this assembly.</summary>
    public static string Prompt
    {
        get
        {
            using var stream = typeof(ClaudeCodeInterviewer).Assembly.GetManifestResourceStream(PromptResource)
                ?? throw new InvalidOperationException($"embedded resource {PromptResource} not found");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }

    /// <summary>The flags of the interviewer process (spec 1.2, confirmed against `claude --help`; see docs/web.md).</summary>
    public IReadOnlyList<string> Arguments() =>
    [
        "-p",
        "--input-format", "stream-json",
        "--output-format", "stream-json",
        "--verbose",
        "--no-session-persistence",
        "--append-system-prompt", Prompt,
        "--allowedTools", "Read",
        "--disallowedTools", .. DisallowedTools,
        .. _environment.ModelArguments,
    ];

    public async Task<string> SendAsync(string sessionId, string message, string? reconstruct, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var conversation = _conversations.GetOrAdd(sessionId, _ => new Conversation());
            await conversation.Gate.WaitAsync(cancellationToken);
            try
            {
                var fresh = false;
                if (conversation.Process is null || conversation.Process.HasExited)
                {
                    if (conversation.Process is not null)
                    {
                        _logger.LogWarning("Interviewer process of session {Session} was lost (stderr: {Stderr}); starting a new one", sessionId, conversation.Process.Stderr);
                        await conversation.Process.DisposeAsync();
                    }

                    conversation.Process = ClaudeProcess.Start(_environment.Command, Arguments(), _environment.WorkingDirectory, _environment.ProcessEnvironment);
                    fresh = true;
                }

                conversation.LastUsed = _clock.GetUtcNow();
                var text = fresh && reconstruct is not null ? reconstruct + "\n\n" + message : message;
                var reply = await ExchangeAsync(conversation.Process, text, cancellationToken);
                conversation.LastUsed = _clock.GetUtcNow();
                if (reply is not null)
                {
                    return reply;
                }

                // The process died mid-exchange: start over once with the reconstruct message.
                _logger.LogWarning("Interviewer process of session {Session} exited without a result (stderr: {Stderr})", sessionId, conversation.Process.Stderr);
                await conversation.Process.DisposeAsync();
                conversation.Process = null;
                if (attempt >= 1)
                {
                    throw ApiException.JudgmentUnavailable("the interviewer process (claude) exited without answering; check that Claude Code is installed and logged in (`claude` in a terminal)");
                }
            }
            catch (ApiException ex) when (ex.Code == "timeout")
            {
                await StopAsync(conversation);
                throw;
            }
            finally
            {
                conversation.Gate.Release();
            }
        }
    }

    public async Task EndAsync(string sessionId)
    {
        if (_conversations.TryRemove(sessionId, out var conversation))
        {
            await conversation.Gate.WaitAsync();
            try
            {
                await StopAsync(conversation);
            }
            finally
            {
                conversation.Gate.Release();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _sweeper.Dispose();
        foreach (var id in _conversations.Keys)
        {
            await EndAsync(id);
        }
    }

    /// <summary>One user message in, lines out until the result event. Null when the process ended first.</summary>
    private async Task<string?> ExchangeAsync(ClaudeProcess process, string text, CancellationToken cancellationToken)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timer.CancelAfter(ReplyTimeout);
        try
        {
            await process.WriteLineAsync(UserMessage(text), timer.Token);
            while (await process.ReadLineAsync(timer.Token) is { } line)
            {
                if (ResultOf(line) is { } result)
                {
                    return result.IsError
                        ? throw ApiException.JudgmentFailed($"the interviewer (claude) returned an error: {Truncate(result.Text, 300)}")
                        : result.Text;
                }
            }

            return null;
        }
        catch (IOException)
        {
            return null; // stdin closed: the process is gone
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw ApiException.Timeout($"the interviewer did not answer within {ReplyTimeout.TotalMinutes:0} minutes; its process was stopped");
        }
    }

    /// <summary>A stream-json input line: <c>{"type":"user","message":{"role":"user","content":"..."}}</c>.</summary>
    internal static string UserMessage(string text)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "user");
            writer.WriteStartObject("message");
            writer.WriteString("role", "user");
            writer.WriteString("content", text);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>The text of a <c>{"type":"result",...}</c> event, or null for any other line.</summary>
    internal static (string Text, bool IsError)? ResultOf(string line)
    {
        if (!line.Contains("\"result\"", StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) || type.GetString() != "result")
            {
                return null;
            }

            var text = root.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString()! : string.Empty;
            var isError = root.TryGetProperty("is_error", out var e) && e.ValueKind == JsonValueKind.True;
            return (text, isError);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max] + "...";

    private static async Task StopAsync(Conversation conversation)
    {
        if (conversation.Process is not null)
        {
            await conversation.Process.DisposeAsync();
            conversation.Process = null;
        }
    }

    private async Task SweepAsync()
    {
        var now = _clock.GetUtcNow();
        foreach (var (id, conversation) in _conversations)
        {
            if (now - conversation.LastUsed > IdleTimeout && conversation.Gate.CurrentCount == 1)
            {
                _logger.LogInformation("Stopping the idle interviewer process of session {Session}", id);
                await EndAsync(id);
            }
        }
    }

    private sealed class Conversation
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public ClaudeProcess? Process { get; set; }

        public DateTimeOffset LastUsed { get; set; }
    }
}
