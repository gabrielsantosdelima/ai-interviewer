using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Interviewer.Core.Budget;
using Interviewer.Core.Cv;
using Interviewer.Core.Json;
using Interviewer.Core.Safety;
using Interviewer.Core.Text;
using Interviewer.Core.Workspace;

namespace Interviewer.Core.Sessions;

/// <summary>What the caller asks for in `turn ask`; the service validates every field.</summary>
public sealed record AskRequest(
    TurnPhase Phase,
    string Question,
    TurnKind? Kind = null,
    string? Topic = null,
    int? Difficulty = null,
    string? FollowUpOf = null);

/// <summary>Number is the interview question count including this one (1 for the pitch); Max is the budget maximum.</summary>
public sealed record AskResult(Session Session, Turn Turn, int Number, int Max);

public sealed record AnswerResult(Session Session, Turn Turn, int Words, int Seconds);

public sealed record ResumeResult(Session Session, Pause? AddedPause);

public sealed record DocResult(Session Session, int Chars, bool Short, IReadOnlyList<InjectionHit> Hits);

/// <summary>
/// Session state machine (spec 6.3). Every guard throws <see cref="BlockedException"/> (exit 4) before anything
/// is written, so a rejected call leaves the files untouched.
/// </summary>
public sealed partial class SessionService(WorkspacePaths paths, TimeProvider clock)
{
    public const string RubricVersion = "1";
    public const int MaxQuestionChars = 2_000;
    public const int MaxAnswerChars = 20_000;
    public const int MaxDocChars = 100_000;
    public const int ShortJdChars = 300;
    public static readonly TimeSpan ResumeGap = TimeSpan.FromMinutes(5);
    public const string PitchTurnId = "p1";

    public SessionStore Store { get; } = new(paths);

    public Session Get(string id) => Store.Load(id);

    /// <summary>The most recently created session that is not done or abandoned.</summary>
    public Session? Current() => Store.List().LastOrDefault(s => !s.IsTerminal);

    public Session Create(string? label, bool force)
    {
        var cv = ReadCv();
        var config = ConfigLoader.Load(paths);
        var current = Current();
        if (current is not null && !force)
        {
            throw new InterviewerException(
                $"unfinished session {current.Id} (phase: {WireNames.Of(current.Phase)}); resume it, abandon it, or pass --force",
                ExitCodes.Review);
        }

        var now = clock.GetUtcNow();
        var cleanLabel = string.IsNullOrWhiteSpace(label) ? null : Whitespace().Replace(label.Trim(), " ");
        var id = NewId(now, cleanLabel);
        var session = new Session(
            Session.CurrentSchemaVersion,
            id,
            cleanLabel,
            now,
            SessionPhase.Pitch,
            config.Language,
            RubricVersion,
            config.Budget with { },
            config.ScoreWeights with { },
            MakeDoc(SessionStore.CvFileName, cv, now),
            null,
            null,
            [.. InjectionScanner.Scan(cv).Select(h => new InjectionFlag("cv", h.Term, h.Snippet))],
            null,
            [],
            null,
            now,
            new SessionScores(null, null, null),
            null);

        var dir = Store.Dir(id);
        try
        {
            Directory.CreateDirectory(dir);
            Store.WriteDoc(id, SessionStore.CvFileName, cv);
            Store.Save(session);
        }
        catch
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
                // Best effort: a folder without session.json is ignored by List().
            }
            catch (UnauthorizedAccessException)
            {
                // Best effort, as above.
            }

            throw;
        }

        return session;
    }

    public Session Pause(string id)
    {
        var session = Store.Load(id);
        EnsureNotTerminal(session, "pause");
        if (session.IsPaused)
        {
            throw new BlockedException($"session {id} is already paused; run `interviewer session resume {id}`");
        }

        session = session with { PausedAt = clock.GetUtcNow() };
        Store.Save(session);
        return session;
    }

    public ResumeResult Resume(string id)
    {
        var session = Store.Load(id);
        EnsureNotTerminal(session, "resume");
        var now = clock.GetUtcNow();
        Pause? added = null;
        if (session.PausedAt is { } pausedAt)
        {
            added = new Pause(pausedAt, now);
        }
        else if (now - session.LastActivityAt >= ResumeGap)
        {
            added = new Pause(session.LastActivityAt, now);
        }

        session = session with
        {
            Pauses = added is null ? session.Pauses : [.. session.Pauses, added],
            PausedAt = null,
            LastActivityAt = now,
        };
        Store.Save(session);
        return new ResumeResult(session, added);
    }

    public Session Abandon(string id)
    {
        var session = Store.Load(id);
        EnsureNotTerminal(session, "abandon");
        var now = clock.GetUtcNow();
        session = session with
        {
            Phase = SessionPhase.Abandoned,
            CompletedAt = now,
            // A pause still open when the session ends is closed, so time accounting never has an open pause.
            Pauses = session.PausedAt is { } pausedAt ? [.. session.Pauses, new Pause(pausedAt, now)] : session.Pauses,
            PausedAt = null,
        };
        Store.Save(session);
        return session;
    }

    public DocResult SetJd(string id, string text)
    {
        var session = Store.Load(id);
        var turns = Store.LoadTranscript(id);
        if (session.Phase != SessionPhase.AwaitingJd && !(session.Phase == SessionPhase.Interview && !HasInterviewTurns(turns)))
        {
            throw new BlockedException(
                $"cannot set the job description in phase {WireNames.Of(session.Phase)}: it is accepted after the pitch is evaluated (phase awaiting_jd) and until the first interview question");
        }

        var stored = PrepareDoc(text, "job description");
        var result = WriteDoc(session, SessionStore.JdFileName, "jd", stored, jd: true);
        return result;
    }

    public DocResult SetExtras(string id, string text)
    {
        var session = Store.Load(id);
        var turns = Store.LoadTranscript(id);
        if (session.Phase != SessionPhase.Interview || session.Jd is null)
        {
            throw new BlockedException(
                $"cannot set extras in phase {WireNames.Of(session.Phase)}: set the job description first (`session jd`), before the first interview question");
        }

        if (HasInterviewTurns(turns))
        {
            throw new BlockedException("extras are only accepted before the first interview question; the interview already started");
        }

        var stored = PrepareDoc(text, "extras");
        return WriteDoc(session, SessionStore.ExtrasFileName, "extras", stored, jd: false);
    }

    public InterviewPlan SetPlan(string id, string json)
    {
        var session = Store.Load(id);
        if (session.Phase != SessionPhase.Interview)
        {
            throw new BlockedException(
                $"cannot set the plan in phase {WireNames.Of(session.Phase)}: the plan needs the job description (`session jd`), which opens phase interview");
        }

        var turns = Store.LoadTranscript(id);
        var used = turns.Where(t => t.Phase == TurnPhase.Interview && t.Topic is not null).Select(t => t.Topic!).ToList();
        var (plan, issues) = PlanValidator.Validate(json, session.Budget.MaxQuestions, session.Extras is not null, used);
        if (plan is null)
        {
            throw new BlockedException(
                $"plan rejected: {issues.Count} issue(s); fix them and run `plan set` again (schema: `interviewer schema plan`)",
                [.. issues.Select(i => i.ToString())]);
        }

        Store.SavePlan(id, plan);
        Store.Save(session with { LastActivityAt = clock.GetUtcNow() });
        return plan;
    }

    public AskResult Ask(string id, AskRequest request)
    {
        var session = Store.Load(id);
        var turns = Store.LoadTranscript(id);
        EnsureNotTerminal(session, "ask a question");
        if (session.IsPaused)
        {
            throw new BlockedException($"session paused; run `interviewer session resume {id}`");
        }

        if (turns.FirstOrDefault(t => t.IsOpen) is { } open)
        {
            throw new BlockedException($"answer or skip {open.Id} first (`turn answer {id} {open.Id} ...`)");
        }

        var question = TextNormalizer.ForStorage(request.Question);
        if (question.Length == 0)
        {
            throw new BlockedException("question is empty: send the question text");
        }

        if (question.Length > MaxQuestionChars)
        {
            throw new BlockedException($"question is too long ({question.Length} > {MaxQuestionChars} characters); ask one short question");
        }

        var now = clock.GetUtcNow();
        var interviewTurns = turns.Count(t => t.Phase == TurnPhase.Interview);
        Turn turn;
        if (request.Phase == TurnPhase.Pitch)
        {
            turn = AskPitch(session, turns, request, question, now);
        }
        else
        {
            turn = AskInterview(session, turns, request, question, now, interviewTurns);
            if (interviewTurns == 0)
            {
                session = session with { InterviewStartedAt = now };
            }
        }

        Store.SaveTranscript(id, [.. turns, turn]);
        Store.Save(session with { LastActivityAt = now });
        return new AskResult(session with { LastActivityAt = now }, turn, request.Phase == TurnPhase.Pitch ? 1 : interviewTurns + 1, session.Budget.MaxQuestions);
    }

    public AnswerResult Answer(string id, string turnId, string? text, bool skip)
    {
        if (skip && text is not null)
        {
            throw new UsageException("--skip and an answer text are mutually exclusive: send the text or pass --skip, not both");
        }

        var session = Store.Load(id);
        var turns = Store.LoadTranscript(id);
        EnsureNotTerminal(session, "record an answer");
        if (session.IsPaused)
        {
            throw new BlockedException($"session paused; run `interviewer session resume {id}`");
        }

        var turn = turns.FirstOrDefault(t => t.Id == turnId)
            ?? throw new BlockedException(
                turns.Count == 0
                    ? $"turn '{turnId}' does not exist: no question was asked yet (run `turn ask` first)"
                    : $"turn '{turnId}' does not exist; asked so far: {string.Join(", ", turns.Select(t => t.Id))}");
        if (!turn.IsOpen)
        {
            throw new BlockedException($"turn {turnId} is already answered; answers cannot be changed");
        }

        if (skip && turn.Phase == TurnPhase.Pitch)
        {
            throw new BlockedException($"the pitch cannot be skipped: answer {turnId} with text");
        }

        var answer = skip ? null : TextNormalizer.ForStorage(text ?? string.Empty);
        if (!skip && answer!.Length == 0)
        {
            throw new BlockedException("empty answer: send the text or use --skip");
        }

        if (answer is not null && answer.Length > MaxAnswerChars)
        {
            throw new BlockedException($"answer is too long ({answer.Length} > {MaxAnswerChars} characters); shorten it");
        }

        var now = clock.GetUtcNow();
        var answered = turn with { Answer = answer, AnsweredAt = now, Skipped = skip };
        Store.SaveTranscript(id, [.. turns.Select(t => t.Id == turnId ? answered : t)]);
        session = session with { LastActivityAt = now };
        Store.Save(session);
        var words = answer is null ? 0 : answer.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        return new AnswerResult(session, answered, words, BudgetCalculator.ActiveSeconds(session, answered.AskedAt, now));
    }

    private Turn AskPitch(Session session, IReadOnlyList<Turn> turns, AskRequest request, string question, DateTimeOffset now)
    {
        if (session.Phase != SessionPhase.Pitch)
        {
            throw new BlockedException($"the pitch question is only asked in phase pitch (session is in phase {WireNames.Of(session.Phase)})");
        }

        if (turns.Any(t => t.Id == PitchTurnId))
        {
            throw new BlockedException("the pitch question was already asked (turn p1)");
        }

        if (request.Kind is not (null or TurnKind.Pitch))
        {
            throw new BlockedException($"the pitch question has kind pitch (got {WireNames.Of(request.Kind.Value)}); omit --kind or pass --kind pitch");
        }

        if (request.Topic is not null || request.Difficulty is not null || request.FollowUpOf is not null)
        {
            throw new BlockedException("the pitch question takes no --topic, --difficulty or --follow-up-of");
        }

        return new Turn(PitchTurnId, TurnPhase.Pitch, turns.Count + 1, TurnKind.Pitch, question, null, null, null, now, null, null, false);
    }

    private Turn AskInterview(Session session, IReadOnlyList<Turn> turns, AskRequest request, string question, DateTimeOffset now, int asked)
    {
        if (session.Phase != SessionPhase.Interview)
        {
            throw new BlockedException(
                $"interview questions need phase interview (session is in phase {WireNames.Of(session.Phase)}): finish the pitch evaluation and set the job description first");
        }

        var plan = Store.LoadPlan(session.Id)
            ?? throw new BlockedException($"no interview plan: run `interviewer plan set {session.Id} <file|->` first");

        var kind = request.Kind ?? throw new BlockedException("--kind is required for interview questions (concept, practical, trap, challenge, follow_up)");
        if (kind == TurnKind.Pitch)
        {
            throw new BlockedException("kind pitch is only for the pitch question; use concept, practical, trap, challenge or follow_up");
        }

        var topic = request.Topic ?? throw new BlockedException("--topic is required for interview questions");
        if (plan.Topics.All(t => t.Id != topic))
        {
            throw new BlockedException($"topic '{topic}' is not in the plan; valid topics: {string.Join(", ", plan.Topics.Select(t => t.Id))}");
        }

        if (request.Difficulty is not { } difficulty)
        {
            throw new BlockedException("--difficulty is required for interview questions (1-5)");
        }

        if (difficulty is < 1 or > 5)
        {
            throw new BlockedException($"difficulty must be 1-5 (got {difficulty})");
        }

        if (kind == TurnKind.FollowUp)
        {
            if (request.FollowUpOf is null)
            {
                throw new BlockedException("--follow-up-of <qid> is required when kind is follow_up");
            }

            if (!turns.Any(t => t.Phase == TurnPhase.Interview && t.Id == request.FollowUpOf))
            {
                throw new BlockedException($"--follow-up-of '{request.FollowUpOf}' is not an interview question asked in this session");
            }
        }
        else if (request.FollowUpOf is not null)
        {
            throw new BlockedException($"--follow-up-of is only valid with --kind follow_up (kind is {WireNames.Of(kind)})");
        }

        // F4 replaces this with BudgetCalculator.Compute(...).Verdict == Stop (adds the time-target rule).
        if (asked >= session.Budget.MaxQuestions)
        {
            throw new BlockedException("interview complete (max questions, or time target passed with minimum reached): go to feedback");
        }

        return new Turn($"q{asked + 1}", TurnPhase.Interview, turns.Count + 1, kind, question, topic, difficulty, request.FollowUpOf, now, null, null, false);
    }

    private DocResult WriteDoc(Session session, string fileName, string source, string stored, bool jd)
    {
        var now = clock.GetUtcNow();
        var hits = InjectionScanner.Scan(stored);
        var doc = MakeDoc(fileName, stored, now);
        var flags = session.InjectionFlags
            .Where(f => f.Source != source)
            .Concat(hits.Select(h => new InjectionFlag(source, h.Term, h.Snippet)))
            .ToList();

        Store.WriteDoc(session.Id, fileName, stored);
        session = jd
            ? session with { Jd = doc, Phase = SessionPhase.Interview, InjectionFlags = flags, LastActivityAt = now }
            : session with { Extras = doc, InjectionFlags = flags, LastActivityAt = now };
        Store.Save(session);
        return new DocResult(session, stored.Length, jd && stored.Length < ShortJdChars, hits);
    }

    private static string PrepareDoc(string text, string what)
    {
        var stored = TextNormalizer.ForStorage(text);
        if (stored.Length == 0)
        {
            throw new BlockedException($"{what} is empty: send the full text");
        }

        if (stored.Length > MaxDocChars)
        {
            throw new BlockedException($"{what} is too long ({stored.Length} > {MaxDocChars} characters); trim it");
        }

        return stored;
    }

    private static DocRef MakeDoc(string file, string text, DateTimeOffset now) =>
        new(file, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))), text.Length, now);

    private static bool HasInterviewTurns(IReadOnlyList<Turn> turns) => turns.Any(t => t.Phase == TurnPhase.Interview);

    private static void EnsureNotTerminal(Session session, string action)
    {
        if (session.IsTerminal)
        {
            throw new BlockedException($"cannot {action}: session {session.Id} is {WireNames.Of(session.Phase)}");
        }
    }

    private string ReadCv()
    {
        const string fix = "run `interviewer cv import <file>` first";
        if (!File.Exists(paths.CvText))
        {
            throw new BlockedException($"no CV imported: {fix}");
        }

        var text = File.ReadAllText(paths.CvText);
        var nonBlank = text.Count(ch => !char.IsWhiteSpace(ch));
        if (nonBlank < CvImporter.MinNonBlankChars)
        {
            throw new BlockedException($"CV text too short ({nonBlank} < {CvImporter.MinNonBlankChars} non-blank chars): {fix}");
        }

        return text;
    }

    private string NewId(DateTimeOffset now, string? label)
    {
        var local = TimeZoneInfo.ConvertTime(now, clock.LocalTimeZone);
        var slug = label is null ? string.Empty : TextNormalizer.Slug(label);
        var baseId = local.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + (slug.Length > 0 ? "-" + slug : string.Empty);
        var id = baseId;
        for (var n = 2; Directory.Exists(paths.SessionDir(id)); n++)
        {
            id = $"{baseId}-{n}";
        }

        return id;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
