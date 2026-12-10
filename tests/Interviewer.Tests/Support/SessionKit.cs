using Interviewer.Core;
using Interviewer.Core.Json;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Xunit;

namespace Interviewer.Tests.Support;

/// <summary>A workspace with an imported CV, a fake clock and a session service, for session tests.</summary>
public sealed class SessionKit : IDisposable
{
    public SessionKit(int minQuestions = 2, int maxQuestions = 4, bool importCv = true)
    {
        Ws = new TempWorkspace();
        Clock = new FakeClock();
        Service = new SessionService(Ws.Paths, Clock);
        var config = ConfigLoader.Load(Ws.Paths);
        config.Budget.MinQuestions = minQuestions;
        config.Budget.MaxQuestions = maxQuestions;
        File.WriteAllText(Ws.Paths.ConfigFile, JsonDefaults.Serialize(config));
        if (importCv)
        {
            File.WriteAllText(Ws.Paths.CvText, Fixtures.CvText);
        }
    }

    public TempWorkspace Ws { get; }

    public FakeClock Clock { get; }

    public SessionService Service { get; }

    public SessionStore Store => Service.Store;

    public Session NewSession(string? label = null) => Service.Create(label, force: false);

    /// <summary>Session with the pitch asked and answered, phase forced to awaiting_jd (F5 does this on eval submit).</summary>
    public Session PitchDone(string? label = null)
    {
        var s = NewSession(label);
        Service.Ask(s.Id, new AskRequest(TurnPhase.Pitch, "Tell me about yourself."));
        Service.Answer(s.Id, "p1", "I am a backend engineer with eight years of experience.", skip: false);
        return SetPhase(s.Id, SessionPhase.AwaitingJd);
    }

    /// <summary>Session ready for interview questions: jd set, plan set, optional extras.</summary>
    public Session InterviewReady(bool extras = false)
    {
        var s = PitchDone();
        Service.SetJd(s.Id, Fixtures.JdText);
        if (extras)
        {
            Service.SetExtras(s.Id, "Domain-driven design: aggregates and bounded contexts, worth revisiting.");
        }

        Service.SetPlan(s.Id, Fixtures.PlanJson(withExtras: extras));
        return Service.Get(s.Id);
    }

    public Turn AskQ(string id, string topic = "kafka", TurnKind kind = TurnKind.Concept, int difficulty = 2, string? followUpOf = null) =>
        Service.Ask(id, new AskRequest(TurnPhase.Interview, $"Question about {topic}?", kind, topic, difficulty, followUpOf)).Turn;

    public Session SetPhase(string id, SessionPhase phase)
    {
        var session = Store.Load(id) with { Phase = phase };
        Store.Save(session);
        return session;
    }

    /// <summary>Every file of the session folder with its bytes, to prove a rejected call changed nothing.</summary>
    public Dictionary<string, string> Snapshot(string id) =>
        Directory.EnumerateFiles(Store.Dir(id))
            .ToDictionary(f => Path.GetFileName(f), f => Convert.ToBase64String(File.ReadAllBytes(f)), StringComparer.Ordinal);

    /// <summary>Asserts the call is rejected with exit 4, a message containing <paramref name="contains"/>, and no file changed.</summary>
    public BlockedException Guard(string id, Action act, string contains)
    {
        var before = Snapshot(id);
        var ex = Assert.Throws<BlockedException>(act);
        Assert.Contains(contains, ex.Message, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Blocked, ex.ExitCode);
        Assert.Equal(before, Snapshot(id));
        return ex;
    }

    public void Dispose() => Ws.Dispose();
}
