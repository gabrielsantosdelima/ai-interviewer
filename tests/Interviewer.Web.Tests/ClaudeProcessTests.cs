using System.Diagnostics;
using Interviewer.Core.Sessions;
using Interviewer.Web.Errors;
using Interviewer.Web.Judgment;
using Interviewer.Web.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace Interviewer.Web.Tests;

/// <summary>
/// The process layer against a fake claude (Support/fake-claude.ps1 run by PowerShell): no network, no real claude.
/// The fake writes its argv and stdin into a temp folder used as both repository root and workspace parent.
/// </summary>
public sealed class ClaudeProcessTests : IDisposable
{
    private const string Secret = "SECRET-ANSWER-7f3a I used Kafka offsets";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "interviewer-claude-" + Guid.NewGuid().ToString("N"));

    public ClaudeProcessTests()
    {
        Directory.CreateDirectory(Home);
        var agents = Path.Combine(_root, ".claude", "agents");
        Directory.CreateDirectory(agents);
        var repo = WebApp.FindRepoRoot(AppContext.BaseDirectory)!;
        File.Copy(Path.Combine(repo, EvaluatorPrompt.RelativePath), Path.Combine(_root, EvaluatorPrompt.RelativePath));
    }

    private string Home => Path.Combine(_root, "me");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A killed child may still hold the folder for a moment; the temp folder is left behind.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public async Task Interviewer_passes_flags_as_arguments_and_user_text_only_on_stdin()
    {
        await using var interviewer = new ClaudeCodeInterviewer(Environment(), TimeProvider.System, NullLogger<ClaudeCodeInterviewer>.Instance);

        var first = await interviewer.SendAsync("s1", Secret, "RECONSTRUCT-STATE", TestContext.Current.CancellationToken);
        var second = await interviewer.SendAsync("s1", "second message", "RECONSTRUCT-STATE", TestContext.Current.CancellationToken);

        Assert.StartsWith("echo: RECONSTRUCT-STATE", first, StringComparison.Ordinal);
        Assert.Contains(Secret, first, StringComparison.Ordinal);
        Assert.Equal("echo: second message", second); // same process: no reconstruct the second time
        var args = File.ReadAllLines(Path.Combine(Home, "args.txt"));
        Assert.DoesNotContain(args, a => a.Contains("SECRET-ANSWER", StringComparison.Ordinal));
        Assert.Contains("--input-format", args);
        Assert.Contains("stream-json", args);
        Assert.Contains("--append-system-prompt", args);
        Assert.Contains("--disallowedTools", args);
        Assert.Contains("Read(me/**)", args);
        Assert.Contains("Grep", args);
        Assert.Contains(File.ReadAllLines(Path.Combine(Home, "stdin.txt")), l => l.Contains("SECRET-ANSWER", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Evaluator_gets_the_agent_file_body_and_the_issue_lines_only_on_stdin()
    {
        File.WriteAllText(Path.Combine(Home, "mode.txt"), "json");
        var runner = new ClaudeCodeEvaluatorRunner(Environment(), NullLogger<ClaudeCodeEvaluatorRunner>.Instance);
        string[] issues = [$"strengths[0].evidence[0].quote: not found in p1: \"{Secret}\""];

        await runner.RunAsync("20260101-0900-abcd", TurnPhase.Pitch, issues, TestContext.Current.CancellationToken);

        var args = File.ReadAllText(Path.Combine(Home, "args.txt"));
        Assert.DoesNotContain("SECRET-ANSWER", args, StringComparison.Ordinal);
        Assert.Contains("Edit(me/sessions/20260101-0900-abcd/**)", args, StringComparison.Ordinal);
        Assert.Contains("Bash(dotnet interviewer eval submit 20260101-0900-abcd:*)", args, StringComparison.Ordinal);
        Assert.DoesNotContain("Bash(dotnet interviewer:*)", args, StringComparison.Ordinal);
        Assert.Contains("You are the evaluator of an ai-interviewer session", args, StringComparison.Ordinal);
        Assert.DoesNotContain("name: interview-evaluator", args, StringComparison.Ordinal);
        var stdin = File.ReadAllText(Path.Combine(Home, "stdin.txt"));
        Assert.StartsWith("session 20260101-0900-abcd, phase pitch", stdin.TrimStart('﻿'), StringComparison.Ordinal);
        Assert.Contains(issues[0], stdin, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Timeout_kills_the_whole_process_tree()
    {
        File.WriteAllText(Path.Combine(Home, "mode.txt"), "hang");
        var run = ClaudeProcess.RunAsync(
            FakeCommand(),
            [],
            _root,
            new Dictionary<string, string> { ["INTERVIEWER_HOME"] = Home },
            string.Empty,
            TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);

        var ex = await Assert.ThrowsAsync<ApiException>(() => run);

        Assert.Equal("timeout", ex.Code);
        Assert.Equal(504, ProblemMapper.Map(ex).Status);
        var childFile = Path.Combine(Home, "child.txt");
        Assert.True(File.Exists(childFile), "the fake did not start its child within the timeout");
        var childId = int.Parse(File.ReadAllText(childFile).Trim(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(await GoneAsync(childId), "the child process survived the timeout");
    }

    [Fact]
    public void Parser_takes_the_last_json_block()
    {
        var reply = "```json\n{\"type\":\"question\",\"text\":\"old\",\"kind\":\"concept\"}\n```\nthen\n```json\n{\"type\":\"question\",\"text\":\"Why idempotency?\",\"kind\":\"follow_up\",\"topic\":\"kafka\",\"difficulty\":3,\"followUpOf\":\"q1\"}\n```";

        var parsed = AgentReplyParser.Parse(reply, "question");

        Assert.True(parsed.Ok);
        Assert.Equal("Why idempotency?", parsed.Question!.Text);
        Assert.Equal(TurnKind.FollowUp, parsed.Question.Kind);
        Assert.Equal("q1", parsed.Question.FollowUpOf);
    }

    [Theory]
    [InlineData("Just some text, no block.")]
    [InlineData("")]
    [InlineData("```json\n{not json}\n```")]
    [InlineData("```json\n[1, 2]\n```")]
    [InlineData("```json\n{\"type\":\"plan\",\"plan\":{}}\n```")]
    [InlineData("```json\n{\"type\":\"question\",\"text\":\"Q?\",\"kind\":\"pitch\"}\n```")]
    public void Parser_rejects_replies_without_a_valid_question_block(string reply)
    {
        var parsed = AgentReplyParser.Parse(reply, "question");

        Assert.False(parsed.Ok);
        Assert.NotEmpty(parsed.Issues);
    }

    [Fact]
    public void Judgment_errors_map_to_503_504_and_busy()
    {
        Assert.Equal(503, ProblemMapper.Map(ApiException.JudgmentUnavailable("x")).Status);
        Assert.Equal("judgment_unavailable", ProblemMapper.Map(ApiException.JudgmentUnavailable("x")).Code);
        Assert.Equal(504, ProblemMapper.Map(ApiException.Timeout("x")).Status);
        Assert.Equal(409, ProblemMapper.Map(ApiException.Busy("s", "j")).Status);
        Assert.Equal("busy", ProblemMapper.Map(ApiException.Busy("s", "j")).Code);
    }

    [Fact]
    public void Workspace_outside_the_repository_makes_judgment_unavailable()
    {
        var env = new JudgmentEnvironment(new WebOptions(Path.Combine(_root, "elsewhere"), _root, 5080, false), _ => null);

        Assert.False(env.WorkspaceInRepo);
        Assert.Contains("workspace", env.UnavailableReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stderr_is_never_logged_only_exit_code_and_length()
    {
        File.WriteAllText(Path.Combine(Home, "mode.txt"), "die");
        var logs = new ListLogger();
        await using var interviewer = new ClaudeCodeInterviewer(Environment(), TimeProvider.System, logs.For<ClaudeCodeInterviewer>());
        var runner = new ClaudeCodeEvaluatorRunner(Environment(), logs.For<ClaudeCodeEvaluatorRunner>());

        var asked = await Assert.ThrowsAsync<ApiException>(() => interviewer.SendAsync("s1", "hello", null, TestContext.Current.CancellationToken));
        var evaluated = await Assert.ThrowsAsync<ApiException>(() => runner.RunAsync("20260101-0900-abcd", TurnPhase.Pitch, null, TestContext.Current.CancellationToken));

        Assert.Equal("judgment_unavailable", asked.Code);
        Assert.Equal("judgment_unavailable", evaluated.Code);
        Assert.NotEmpty(logs.Lines);
        Assert.DoesNotContain(logs.Lines, l => l.Contains("SECRET-STDERR", StringComparison.Ordinal));
        Assert.Contains(logs.Lines, l => l.Contains("characters of stderr", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Evaluator_error_result_is_422_not_503()
    {
        File.WriteAllText(Path.Combine(Home, "mode.txt"), "jsonerror");
        var runner = new ClaudeCodeEvaluatorRunner(Environment(), NullLogger<ClaudeCodeEvaluatorRunner>.Instance);

        var ex = await Assert.ThrowsAsync<ApiException>(() => runner.RunAsync("20260101-0900-abcd", TurnPhase.Pitch, null, TestContext.Current.CancellationToken));

        Assert.Equal(422, ex.Status);
    }

    [Fact]
    public async Task A_cancelled_exchange_stops_the_process_so_no_stale_reply_is_read_later()
    {
        File.WriteAllText(Path.Combine(Home, "mode.txt"), "slow");
        await using var interviewer = new ClaudeCodeInterviewer(Environment(), TimeProvider.System, NullLogger<ClaudeCodeInterviewer>.Instance);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => interviewer.SendAsync("s1", "first", null, cancel.Token));
        var second = await interviewer.SendAsync("s1", "second", "RECONSTRUCT", TestContext.Current.CancellationToken);

        // A new process (it got the reconstruct message) answered the second message, not the first.
        Assert.Equal("echo: RECONSTRUCT\n\nsecond", second);
    }

    [Fact]
    public async Task Ended_conversation_restarts_with_the_reconstruct_message()
    {
        await using var interviewer = new ClaudeCodeInterviewer(Environment(), TimeProvider.System, NullLogger<ClaudeCodeInterviewer>.Instance);

        await interviewer.SendAsync("s1", "first", "RECONSTRUCT", TestContext.Current.CancellationToken);
        await interviewer.EndAsync("s1");
        var again = await interviewer.SendAsync("s1", "again", "RECONSTRUCT", TestContext.Current.CancellationToken);

        Assert.Equal("echo: RECONSTRUCT\n\nagain", again);
    }

    [Fact]
    public void A_batch_file_as_claude_path_makes_judgment_unavailable_on_Windows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "cmd.exe re-parsing only exists on Windows");
        var shim = Path.Combine(_root, "claude.cmd");
        File.WriteAllText(shim, "@echo off");

        var env = new JudgmentEnvironment(new WebOptions(Home, _root, 5080, false), name => name == JudgmentEnvironment.ClaudePathVariable ? shim : null);

        Assert.Contains("batch file", env.UnavailableReason, StringComparison.Ordinal);
    }

    private static ClaudeCommand FakeCommand()
    {
        var script = Path.Combine(AppContext.BaseDirectory, "Support", "fake-claude.ps1");
        return OperatingSystem.IsWindows()
            ? new ClaudeCommand("powershell.exe", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script])
            : new ClaudeCommand("pwsh", ["-NoProfile", "-NonInteractive", "-File", script]);
    }

    private static async Task<bool> GoneAsync(int pid)
    {
        for (var i = 0; i < 50; i++)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (p.HasExited)
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
                return true;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        return false;
    }

    private JudgmentEnvironment Environment() =>
        new(new WebOptions(Home, _root, 5080, false), _ => null, FakeCommand());
}
