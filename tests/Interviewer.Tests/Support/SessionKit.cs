using Interviewer.Core;
using Interviewer.Core.Evaluation;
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

    public const string PitchQuestion = "Tell me about yourself.";

    public const string PitchAnswer = "I am a backend engineer with eight years of experience.";

    public EvaluationService Evaluations => new(Ws.Paths, Clock);

    public Session NewSession(string? label = null) => Service.Create(label, force: false);

    /// <summary>Session in phase pitch with p1 asked and answered (ready for the pitch evaluation).</summary>
    public Session PitchAnswered(string? label = null)
    {
        var s = NewSession(label);
        Service.Ask(s.Id, new AskRequest(TurnPhase.Pitch, PitchQuestion));
        Service.Answer(s.Id, "p1", PitchAnswer, skip: false);
        return Service.Get(s.Id);
    }

    /// <summary>Session with the pitch asked and answered, phase forced to awaiting_jd (what `eval submit --phase pitch` does), without an evaluation file.</summary>
    public Session PitchDone(string? label = null)
    {
        var s = PitchAnswered(label);
        return SetPhase(s.Id, SessionPhase.AwaitingJd);
    }

    /// <summary>Session in phase interview with the job description set but no plan yet.</summary>
    public Session JdSet()
    {
        var s = PitchDone();
        Service.SetJd(s.Id, Fixtures.JdText);
        return Service.Get(s.Id);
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

    /// <summary>
    /// Every file under me/sessions (all session folders, so also any new or removed folder) with its bytes, keyed by
    /// relative path. There is no separate sessions index file: the folders are the index.
    /// </summary>
    public Dictionary<string, string> Snapshot() =>
        Directory.Exists(Ws.Paths.SessionsDir)
            ? Directory.EnumerateFiles(Ws.Paths.SessionsDir, "*", SearchOption.AllDirectories)
                .ToDictionary(
                    f => Path.GetRelativePath(Ws.Paths.SessionsDir, f).Replace('\\', '/'),
                    f => Convert.ToBase64String(File.ReadAllBytes(f)),
                    StringComparer.Ordinal)
            : [];

    /// <summary>Runs <paramref name="act"/> (which is expected to throw) and asserts the sessions tree is byte-identical afterwards.</summary>
    public void AssertUnchanged(Action act)
    {
        var before = Snapshot();
        try
        {
            act();
        }
        finally
        {
            Assert.Equal(before, Snapshot());
        }
    }

    /// <summary>Asserts the call is rejected with exit 4, a message containing <paramref name="contains"/>, and no file changed.</summary>
    public BlockedException AssertBlocked(Action act, string contains)
    {
        BlockedException? caught = null;
        AssertUnchanged(() => caught = Assert.Throws<BlockedException>(act));
        Assert.Contains(contains, caught!.Message, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Blocked, caught.ExitCode);
        return caught;
    }

    public void Dispose() => Ws.Dispose();
}
