using Interviewer.Core.Sessions;

namespace Interviewer.Core.Budget;

/// <summary>Pace and time arithmetic. F3 only ships ActiveSeconds; F4 adds Compute and BudgetStatus.</summary>
public static class BudgetCalculator
{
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
