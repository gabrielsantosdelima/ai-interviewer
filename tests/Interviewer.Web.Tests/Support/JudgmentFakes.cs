using System.Collections.Concurrent;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Interviewer.Web.Judgment;
using Microsoft.Extensions.DependencyInjection;

namespace Interviewer.Web.Tests.Support;

/// <summary>Judgment always available (the real gate needs claude and the workspace at &lt;repo&gt;/me).</summary>
public sealed class AvailableGate : IJudgmentGate
{
    public string? UnavailableReason => null;
}

/// <summary>Replies from a script, one per message; records what the host sent.</summary>
public sealed class FakeInterviewerAgent : IInterviewerAgent
{
    private readonly ConcurrentQueue<Func<string, string>> _replies = new();

    public List<(string Message, string? Reconstruct)> Received { get; } = [];

    public List<string> Ended { get; } = [];

    /// <summary>When set, every reply waits for it (to keep a job running).</summary>
    public TaskCompletionSource? Hold { get; set; }

    public FakeInterviewerAgent Reply(string text) => Reply(_ => text);

    public FakeInterviewerAgent Reply(Func<string, string> reply)
    {
        _replies.Enqueue(reply);
        return this;
    }

    public static string Plan(string planJson) => $"Here is the plan.\n```json\n{{\"type\":\"plan\",\"plan\":{planJson}}}\n```";

    public static string Question(string text, string kind = "concept", string topic = "kafka", int difficulty = 2, string? followUpOf = null) =>
        $"```json\n{{\"type\":\"question\",\"text\":\"{text}\",\"kind\":\"{kind}\",\"topic\":\"{topic}\",\"difficulty\":{difficulty},\"followUpOf\":{(followUpOf is null ? "null" : $"\"{followUpOf}\"")}}}\n```";

    public async Task<string> SendAsync(string sessionId, string message, string? reconstruct, CancellationToken cancellationToken)
    {
        lock (Received)
        {
            Received.Add((message, reconstruct));
        }

        if (Hold is { } hold)
        {
            await hold.Task.WaitAsync(cancellationToken);
        }

        return _replies.TryDequeue(out var reply) ? reply(message) : "no more scripted replies";
    }

    public Task EndAsync(string sessionId)
    {
        lock (Ended)
        {
            Ended.Add(sessionId);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Writes the next scripted draft where the evaluator would; records each launch's issue lines.</summary>
public sealed class FakeEvaluatorRunner(WorkspacePaths paths) : IEvaluatorRunner
{
    private readonly ConcurrentQueue<Func<string, string?>> _drafts = new();

    public List<IReadOnlyList<string>?> Launches { get; } = [];

    /// <summary>Queues a draft; null writes nothing.</summary>
    public FakeEvaluatorRunner Draft(Func<string, string?> draft)
    {
        _drafts.Enqueue(draft);
        return this;
    }

    public Task RunAsync(string sessionId, TurnPhase phase, IReadOnlyList<string>? issueLines, CancellationToken cancellationToken)
    {
        Launches.Add(issueLines);
        if (_drafts.TryDequeue(out var next) && next(sessionId) is { } json)
        {
            File.WriteAllText(Path.Combine(paths.SessionDir(sessionId), EvaluationPipeline.DraftFileName(phase)), json);
        }

        return Task.CompletedTask;
    }
}

public static class JudgmentHost
{
    /// <summary>A test host with the fakes in place of claude.</summary>
    public static async Task<(WebTestHost Host, FakeInterviewerAgent Agent, FakeEvaluatorRunner Evaluator)> StartAsync(int? minQuestions = null, int? maxQuestions = null)
    {
        var agent = new FakeInterviewerAgent();
        FakeEvaluatorRunner? evaluator = null;
        var host = await WebTestHost.StartAsync(
            overrides: services =>
            {
                services.AddSingleton<IJudgmentGate, AvailableGate>();
                services.AddSingleton<IInterviewerAgent>(agent);
                services.AddSingleton<IEvaluatorRunner>(sp => evaluator = new FakeEvaluatorRunner(sp.GetRequiredService<WorkspacePaths>()));
            },
            prepare: paths =>
            {
                if (minQuestions is null && maxQuestions is null)
                {
                    return;
                }

                var config = ConfigLoader.Load(paths);
                config.Budget.MinQuestions = minQuestions ?? config.Budget.MinQuestions;
                config.Budget.MaxQuestions = maxQuestions ?? config.Budget.MaxQuestions;
                File.WriteAllText(paths.ConfigFile, Core.Json.JsonDefaults.Serialize(config));
            });
        _ = host.Service<IEvaluatorRunner>();
        return (host, agent, evaluator!);
    }
}
