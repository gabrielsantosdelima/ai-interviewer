using Interviewer.Core.Budget;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public class ActiveSecondsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 14, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset At(int seconds) => T0.AddSeconds(seconds);

    private static Session WithPauses(DateTimeOffset? pausedAt, params (int From, int To)[] pauses)
    {
        using var kit = new SessionKit();
        var s = kit.NewSession();
        return s with { Pauses = [.. pauses.Select(p => new Pause(At(p.From), At(p.To)))], PausedAt = pausedAt };
    }

    [Fact]
    public void No_pauses_is_the_plain_difference() =>
        Assert.Equal(90, BudgetCalculator.ActiveSeconds(WithPauses(null), At(10), At(100)));

    [Theory]
    [InlineData(20, 40, 80)] // pause inside the window
    [InlineData(0, 30, 80)] // pause starts before the window
    [InlineData(80, 200, 70)] // pause ends after the window
    [InlineData(0, 200, 0)] // pause covers the window
    [InlineData(200, 300, 100)] // pause entirely after
    [InlineData(-50, -10, 100)] // pause entirely before
    public void Recorded_pauses_are_subtracted_by_intersection(int from, int to, int expected) =>
        Assert.Equal(expected, BudgetCalculator.ActiveSeconds(WithPauses(null, (from, to)), At(10), At(110)));

    [Fact]
    public void Several_pauses_add_up() =>
        Assert.Equal(60, BudgetCalculator.ActiveSeconds(WithPauses(null, (10, 30), (50, 70)), At(0), At(100)));

    [Fact]
    public void Open_pause_counts_until_the_end_of_the_window() =>
        Assert.Equal(40, BudgetCalculator.ActiveSeconds(WithPauses(At(40)), At(0), At(100)));

    [Fact]
    public void Open_pause_before_the_window_zeroes_it() =>
        Assert.Equal(0, BudgetCalculator.ActiveSeconds(WithPauses(At(-10)), At(0), At(100)));

    [Fact]
    public void Open_pause_after_the_window_changes_nothing() =>
        Assert.Equal(100, BudgetCalculator.ActiveSeconds(WithPauses(At(500)), At(0), At(100)));

    [Fact]
    public void Clock_going_backwards_or_zero_length_is_zero()
    {
        var s = WithPauses(null);

        Assert.Equal(0, BudgetCalculator.ActiveSeconds(s, At(100), At(50)));
        Assert.Equal(0, BudgetCalculator.ActiveSeconds(s, At(100), At(100)));
    }

    [Fact]
    public void Fractions_of_a_second_are_floored() =>
        Assert.Equal(1, BudgetCalculator.ActiveSeconds(WithPauses(null), T0, T0.AddMilliseconds(1900)));
}
