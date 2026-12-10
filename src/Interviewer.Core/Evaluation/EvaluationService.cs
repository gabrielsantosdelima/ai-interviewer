using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;

namespace Interviewer.Core.Evaluation;

/// <summary>
/// Outcome of `eval submit`. Issues empty means the evaluation is valid: Score is set and Session is the session after
/// the submit (on a dry run, as it would be; nothing is written). With issues, Score is null and Session is unchanged.
/// </summary>
public sealed record SubmitResult(Session Session, IReadOnlyList<ValidationIssue> Issues, ScoreBreakdown? Score, bool DryRun)
{
    public bool Ok => Issues.Count == 0;
}

/// <summary>
/// Validates and records an evaluation, computes the scores and moves the session forward (spec 6.3). Phase guards
/// throw <see cref="BlockedException"/> before anything is read from the draft; validation issues are returned.
/// Nothing is written on a guard, on issues, or on a dry run.
/// </summary>
public sealed class EvaluationService(WorkspacePaths paths, TimeProvider clock)
{
    public SessionStore Store { get; } = new(paths);

    public SubmitResult Submit(string id, TurnPhase phase, string json, bool dryRun, bool force)
    {
        var session = Store.Load(id);
        var turns = Store.LoadTranscript(id);
        if (phase == TurnPhase.Pitch)
        {
            GuardPitch(session, turns, force);
        }
        else
        {
            GuardInterview(session, turns, force);
        }

        var rubric = RubricLoader.LoadEmbedded();
        var corpus = new EvaluationCorpus(
            turns,
            Store.ReadDoc(id, SessionStore.CvFileName) ?? string.Empty,
            session.Jd is null ? null : Store.ReadDoc(id, SessionStore.JdFileName),
            session.Extras is null ? null : Store.ReadDoc(id, SessionStore.ExtrasFileName));
        var (evaluation, issues) = EvaluationValidator.Validate(json, phase, session, rubric, corpus);
        if (evaluation is null)
        {
            return new SubmitResult(session, issues, null, dryRun);
        }

        var score = ScoreCalculator.Compute(evaluation, rubric.For(phase));
        var updated = Apply(session, phase, score.Total);
        if (!dryRun)
        {
            // Write order: the evaluation file first, then session.json. session.json (scores and phase) is the commit
            // point: "already evaluated" is decided from scores, not from the file. A crash in between leaves an
            // evaluation file with the old session; running the same submit again (no --force needed) overwrites the
            // file and completes. The reverse order could record a score whose evaluation file is missing.
            Store.SaveEvaluation(id, evaluation);
            Store.Save(updated);
        }

        return new SubmitResult(updated, issues, score, dryRun);
    }

    private Session Apply(Session session, TurnPhase phase, int total)
    {
        var scores = phase == TurnPhase.Pitch
            ? session.Scores with { Pitch = total }
            : session.Scores with { Interview = total };
        scores = scores with { Combined = ScoreCalculator.Combined(scores.Pitch, scores.Interview, session.ScoreWeights) };
        session = session with { Scores = scores };

        if (phase == TurnPhase.Pitch)
        {
            return session.Phase == SessionPhase.Pitch ? session with { Phase = SessionPhase.AwaitingJd } : session;
        }

        if (session.Phase != SessionPhase.Interview)
        {
            // A forced re-evaluation of a done (or abandoned) session keeps its phase and completion time.
            return session;
        }

        var now = Now();
        return session with
        {
            Phase = SessionPhase.Done,
            CompletedAt = now,
            // A pause still open when the session ends is closed, so time accounting never has an open pause.
            Pauses = session.PausedAt is { } pausedAt ? [.. session.Pauses, new Pause(pausedAt, now)] : session.Pauses,
            PausedAt = null,
        };
    }

    private static void GuardPitch(Session session, IReadOnlyList<Turn> turns, bool force)
    {
        var p1 = turns.FirstOrDefault(t => t.Id == SessionService.PitchTurnId);
        if (p1 is null || p1.IsOpen)
        {
            throw new BlockedException(
                $"the pitch ({SessionService.PitchTurnId}) must be asked and answered before it is evaluated");
        }

        if (session.Scores.Pitch is not null && !force)
        {
            throw new BlockedException("pitch already evaluated; use --force to replace");
        }

        if (session.Phase != SessionPhase.Pitch && !force)
        {
            throw new BlockedException(
                $"the pitch is evaluated in phase pitch (session is in phase {WireNames.Of(session.Phase)}); pass --force to replace it");
        }
    }

    private void GuardInterview(Session session, IReadOnlyList<Turn> turns, bool force)
    {
        if (session.Phase is SessionPhase.Pitch or SessionPhase.AwaitingJd)
        {
            throw new BlockedException(
                $"the interview is evaluated in phase interview (session is in phase {WireNames.Of(session.Phase)})");
        }

        if (session.IsTerminal && !force)
        {
            throw new BlockedException(
                session.Scores.Interview is not null
                    ? "interview already evaluated; use --force to replace"
                    : $"session {session.Id} is {WireNames.Of(session.Phase)}; pass --force to evaluate it anyway");
        }

        if (Store.LoadPlan(session.Id) is null)
        {
            throw new BlockedException($"no interview plan: run `interviewer plan set {session.Id} <file|->` first");
        }

        if (!turns.Any(t => t.Phase == TurnPhase.Interview))
        {
            throw new BlockedException("no interview questions were asked yet: there is nothing to evaluate");
        }

        if (turns.FirstOrDefault(t => t.IsOpen) is { } open)
        {
            throw new BlockedException(
                $"turn {open.Id} is still open: record the answer or skip it (`turn answer {session.Id} {open.Id} ...`) before the evaluation");
        }

        if (session.Scores.Interview is not null && !force)
        {
            throw new BlockedException("interview already evaluated; use --force to replace");
        }
    }

    /// <summary>The injected clock truncated to milliseconds, the precision of the stored timestamps.</summary>
    private DateTimeOffset Now()
    {
        var now = clock.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond));
    }
}
