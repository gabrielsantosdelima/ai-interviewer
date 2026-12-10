using System.Text.Json;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Json;
using Interviewer.Core.Workspace;

namespace Interviewer.Core.Sessions;

/// <summary>Reads and writes the files of a session folder. Every write is atomic.</summary>
public sealed class SessionStore(WorkspacePaths paths)
{
    public const string SessionFileName = "session.json";
    public const string TranscriptFileName = "transcript.json";
    public const string PlanFileName = "plan.json";
    public const string CvFileName = "cv.txt";
    public const string JdFileName = "jd.md";
    public const string ExtrasFileName = "extras.md";

    /// <summary>Validates the id (malformed: exit 2) and returns the session folder path.</summary>
    public string Dir(string id) => paths.SessionDir(id);

    public string FilePath(string id, string fileName) => Path.Combine(Dir(id), fileName);

    public bool Exists(string id) => File.Exists(FilePath(id, SessionFileName));

    public Session Load(string id)
    {
        var file = FilePath(id, SessionFileName);
        if (!File.Exists(file))
        {
            throw new InterviewerException($"session not found: {id} (no {file}). Run `interviewer session list`.");
        }

        var session = Read<Session>(file);
        var problem = session.Id != id ? $"id is '{session.Id}' but the folder is '{id}'"
            : session.SchemaVersion != Session.CurrentSchemaVersion ? $"schemaVersion must be {Session.CurrentSchemaVersion} (got {session.SchemaVersion})"
            : session.Budget is null || session.ScoreWeights is null || session.Cv is null || session.Scores is null
                || session.Pauses is null || session.InjectionFlags is null || session.Language is null ? "required fields are missing (budget, scoreWeights, cv, scores, pauses, injectionFlags, language)"
            : null;
        if (problem is not null)
        {
            throw new InterviewerException($"{file}: invalid session: {problem}");
        }

        return session;
    }

    public void Save(Session session) =>
        AtomicFile.WriteAllText(FilePath(session.Id, SessionFileName), JsonDefaults.Serialize(session) + "\n");

    /// <summary>The transcript; a missing file means no turns yet.</summary>
    public IReadOnlyList<Turn> LoadTranscript(string id)
    {
        var file = FilePath(id, TranscriptFileName);
        if (!File.Exists(file))
        {
            return [];
        }

        var turns = Read<IReadOnlyList<Turn>>(file);
        if (turns.Any(t => t is null || t.Id is null || t.Question is null))
        {
            throw new InterviewerException($"{file}: invalid transcript: every turn needs at least id and question");
        }

        return turns;
    }

    public void SaveTranscript(string id, IReadOnlyList<Turn> turns) =>
        AtomicFile.WriteAllText(FilePath(id, TranscriptFileName), JsonDefaults.Serialize(turns) + "\n");

    /// <summary>The plan, or null when none was set.</summary>
    public InterviewPlan? LoadPlan(string id)
    {
        var file = FilePath(id, PlanFileName);
        if (!File.Exists(file))
        {
            return null;
        }

        var plan = Read<InterviewPlan>(file);
        if (plan.Topics is null)
        {
            throw new InterviewerException($"{file}: invalid plan: topics is missing");
        }

        return plan;
    }

    public void SavePlan(string id, InterviewPlan plan) =>
        AtomicFile.WriteAllText(FilePath(id, PlanFileName), JsonDefaults.Serialize(plan) + "\n");

    /// <summary>evaluation.pitch.json or evaluation.interview.json (the validated evaluation written by `eval submit`).</summary>
    public static string EvaluationFileName(TurnPhase phase) => $"evaluation.{WireNames.Of(phase)}.json";

    /// <summary>The submitted evaluation of a phase, or null when none was submitted.</summary>
    public PhaseEvaluation? LoadEvaluation(string id, TurnPhase phase)
    {
        var file = FilePath(id, EvaluationFileName(phase));
        return File.Exists(file) ? Read<PhaseEvaluation>(file) : null;
    }

    public void SaveEvaluation(string id, PhaseEvaluation evaluation) =>
        AtomicFile.WriteAllText(FilePath(id, EvaluationFileName(evaluation.Phase)), JsonDefaults.Serialize(evaluation) + "\n");

    /// <summary>A session document (cv.txt, jd.md, extras.md), or null when absent.</summary>
    public string? ReadDoc(string id, string fileName)
    {
        var file = FilePath(id, fileName);
        return File.Exists(file) ? File.ReadAllText(file) : null;
    }

    public void WriteDoc(string id, string fileName, string text) =>
        AtomicFile.WriteAllText(FilePath(id, fileName), text);

    /// <summary>
    /// All sessions ordered by creation time. Folders with a non-id name or no session.json are ignored.
    /// A session whose session.json cannot be read is skipped (so one corrupt session never blocks list, current or new);
    /// its error message is added to <paramref name="unreadable"/> when given.
    /// </summary>
    public IReadOnlyList<Session> List(ICollection<string>? unreadable = null)
    {
        if (!Directory.Exists(paths.SessionsDir))
        {
            return [];
        }

        var sessions = new List<Session>();
        foreach (var dir in Directory.EnumerateDirectories(paths.SessionsDir))
        {
            var id = Path.GetFileName(dir);
            if (!WorkspacePaths.IsValidSessionId(id) || !Exists(id))
            {
                continue;
            }

            try
            {
                sessions.Add(Load(id));
            }
            catch (InterviewerException ex)
            {
                unreadable?.Add(ex.Message);
            }
        }

        return [.. sessions.OrderBy(s => s.CreatedAt).ThenBy(s => s.Id, StringComparer.Ordinal)];
    }

    private static T Read<T>(string file)
    {
        try
        {
            return JsonDefaults.Deserialize<T>(File.ReadAllText(file))
                ?? throw new InterviewerException($"{file}: file is empty or null; fix or delete it");
        }
        catch (JsonException ex)
        {
            throw new InterviewerException($"{file}: invalid JSON at {ex.Path ?? "$"}: {ex.Message}");
        }
    }
}
