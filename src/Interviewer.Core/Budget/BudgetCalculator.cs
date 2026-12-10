using Interviewer.Core.Sessions;

namespace Interviewer.Core.Budget;

/// <summary>Pace and time arithmetic (spec 6.3). Pure: the caller passes the clock reading.</summary>
public static class BudgetCalculator
{
    /// <summary>Answered questions needed before the measured pace replaces the configured default.</summary>
    public const int MinAnswersForAverage = 3;

    /// <summary>Wrap up when this many questions or fewer remain in the projection.</summary>
    public const int WrapUpWindow = 2;

    /// <summary>
    /// Time and question accounting at <paramref name="now"/> (or at CompletedAt for a finished session). The time
    /// target is a guide: Stop needs max questions, or the target passed with at least min questions asked.
    /// </summary>
    public static BudgetStatus Compute(Session session, IReadOnlyList<Turn> turns, InterviewPlan? plan, DateTimeOffset now)
    {
        var budget = session.Budget;
        var end = session.IsTerminal ? session.CompletedAt ?? now : now;
        var elapsed = ActiveSeconds(session, session.CreatedAt, end);
        var total = budget.TotalMinutes * 60;
        var reserve = budget.FeedbackReserveMinutes * 60;
        var remaining = total - reserve - elapsed;

        var questions = turns.Where(t => t.Phase == TurnPhase.Interview).ToList();
        var asked = questions.Count;
        var answered = questions.Count(t => !t.IsOpen);
        var skipped = questions.Count(t => t.Skipped);

        var avg = answered >= MinAnswersForAverage && session.InterviewStartedAt is { } started
            ? Math.Max(1, ActiveSeconds(session, started, end) / answered)
            : budget.DefaultSecondsPerQuestion;

        var fit = Math.Clamp(Math.Max(remaining, 0) / avg, 0, Math.Max(0, budget.MaxQuestions - asked));
        var projected = Math.Min(budget.MaxQuestions, Math.Max(asked + fit, budget.MinQuestions));

        var interviewing = session.Phase is SessionPhase.Interview or SessionPhase.Done or SessionPhase.Abandoned;
        var verdict = interviewing && (asked >= budget.MaxQuestions || (remaining <= 0 && asked >= budget.MinQuestions))
            ? BudgetVerdict.Stop
            : projected - asked <= WrapUpWindow
                ? BudgetVerdict.WrapUp
                : BudgetVerdict.Continue;

        var pace = remaining <= 0 && asked < budget.MinQuestions
            ? BudgetPace.OverTime
            : asked + fit < budget.MinQuestions
                ? BudgetPace.SpeedUp
                : BudgetPace.Ok;

        var uncovered = plan is null
            ? []
            : plan.Topics
                .Where(t => questions.Count(q => q.Topic == t.Id) < PlanValidator.Required(t))
                .Select(t => t.Id)
                .ToList();

        var kinds = new Dictionary<string, int>();
        foreach (var kind in Enum.GetValues<TurnKind>())
        {
            var count = questions.Count(q => q.Kind == kind);
            if (count > 0)
            {
                kinds[WireNames.Of(kind)] = count;
            }
        }

        return new BudgetStatus(
            session.Id,
            session.Phase,
            session.IsPaused,
            elapsed,
            total,
            reserve,
            remaining,
            Math.Max(0, -remaining),
            asked,
            answered,
            skipped,
            avg,
            fit,
            projected,
            budget.MinQuestions,
            budget.MaxQuestions,
            verdict,
            pace,
            uncovered,
            kinds);
    }

    /// <summary>
    /// Seconds between <paramref name="from"/> and <paramref name="to"/> that were not paused: recorded pauses
    /// plus the open pause (PausedAt until <paramref name="to"/>) are subtracted. Never negative.
    /// </summary>
    public static int ActiveSeconds(Session session, DateTimeOffset from, DateTimeOffset to)
    {
        if (to <= from)
        {
            return 0;
        }

        var total = (to - from).TotalSeconds;
        var paused = 0.0;
        foreach (var pause in session.Pauses)
        {
            paused += Overlap(from, to, pause.From, pause.To);
        }

        if (session.PausedAt is { } open)
        {
            paused += Overlap(from, to, open, DateTimeOffset.MaxValue);
        }

        return (int)Math.Max(0, Math.Floor(total - paused));
    }

    private static double Overlap(DateTimeOffset from, DateTimeOffset to, DateTimeOffset pauseFrom, DateTimeOffset pauseTo)
    {
        var start = pauseFrom > from ? pauseFrom : from;
        var end = pauseTo < to ? pauseTo : to;
        return end > start ? (end - start).TotalSeconds : 0;
    }
}
