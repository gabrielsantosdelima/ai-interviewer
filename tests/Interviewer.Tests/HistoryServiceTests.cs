using Interviewer.Core.Evaluation;
using Interviewer.Core.Reports;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public sealed class HistoryServiceTests : IDisposable
{
    private readonly SessionKit _kit = new(minQuestions: 2, maxQuestions: 4);

    public void Dispose() => _kit.Dispose();

    private void Submit(string id, TurnPhase phase, System.Text.Json.Nodes.JsonObject draft)
    {
        var result = _kit.Evaluations.Submit(id, phase, draft.ToJsonString(), dryRun: false, force: false);
        Assert.True(result.Ok, string.Join("\n", result.Issues));
    }

    /// <summary>
    /// Three sessions an hour apart: s1 done (pitch 70, interview 68, overall 68, weakest trap_handling, 90 s),
    /// s2 abandoned, s3 pitch only (73, weakest cv_consistency).
    /// </summary>
    private (Session S1, Session S2, Session S3) Build()
    {
        var s1 = EvalFixtures.InterviewAnswered(_kit, evaluatePitch: true);
        _kit.Clock.Advance(TimeSpan.FromSeconds(90));
        Submit(s1.Id, TurnPhase.Interview, EvalFixtures.Interview(s1.Id, 8, 7, 5, 4, 9, 9, 4));

        _kit.Clock.Advance(TimeSpan.FromHours(1));
        var s2 = _kit.NewSession("dropped");
        _kit.Service.Abandon(s2.Id);

        _kit.Clock.Advance(TimeSpan.FromHours(1));
        var s3 = _kit.PitchAnswered();
        Submit(s3.Id, TurnPhase.Pitch, EvalFixtures.Pitch(s3.Id, 8, 8, 8, 8, 8, 8, 3));
        return (_kit.Store.Load(s1.Id), _kit.Store.Load(s2.Id), _kit.Store.Load(s3.Id));
    }

    [Fact]
    public void Entries_are_ordered_by_creation_and_exclude_abandoned_sessions()
    {
        var (s1, _, s3) = Build();

        var data = new HistoryService(_kit.Ws.Paths).Build();

        Assert.Equal([s1.Id, s3.Id], data.Entries.Select(e => e.Id));
        Assert.Equal(2, data.MinQuestions[s1.Id]);
    }

    [Fact]
    public void Entries_carry_scores_questions_minutes_and_weakest_criterion()
    {
        var (s1, _, s3) = Build();

        var data = new HistoryService(_kit.Ws.Paths).Build();

        var first = data.Entries[0];
        Assert.Equal((70, 68, 68), (first.PitchScore, first.InterviewScore, first.CombinedScore));
        Assert.Equal(3, first.QuestionsAsked);
        Assert.Equal(1.5, first.ActiveMinutes);
        Assert.Equal("trap_handling", first.WeakestCriterion);
        Assert.Equal(SessionPhase.Done, first.Phase);

        var last = data.Entries[1];
        Assert.Equal((73, (int?)null, (int?)null), (last.PitchScore, last.InterviewScore, last.CombinedScore));
        Assert.Equal(0, last.QuestionsAsked);
        Assert.Equal("cv_consistency", last.WeakestCriterion);
        Assert.Equal(SessionPhase.AwaitingJd, last.Phase);
        Assert.Equal(s3.Id, last.Id);
        Assert.Equal(s1.Label, first.Label);
    }

    [Fact]
    public void Weakest_criterion_tie_goes_to_the_first_in_rubric_order()
    {
        var s = EvalFixtures.InterviewAnswered(_kit, evaluatePitch: true);
        Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id, 4, 4, 4, 4, 4, 4, 4));

        var entry = new HistoryService(_kit.Ws.Paths).Build().Entries.Single();

        Assert.Equal("technical_correctness", entry.WeakestCriterion);
    }

    [Fact]
    public void Session_without_evaluation_has_no_weakest_criterion()
    {
        _kit.NewSession();

        var entry = new HistoryService(_kit.Ws.Paths).Build().Entries.Single();

        Assert.Null(entry.WeakestCriterion);
        Assert.Null(entry.CombinedScore);
    }

    [Fact]
    public void Session_with_a_corrupt_transcript_is_skipped_with_a_message()
    {
        var (s1, _, s3) = Build();
        File.WriteAllText(_kit.Store.FilePath(s1.Id, SessionStore.TranscriptFileName), "{ not json");
        var unreadable = new List<string>();

        var data = new HistoryService(_kit.Ws.Paths).Build(unreadable);

        Assert.Equal([s3.Id], data.Entries.Select(e => e.Id));
        Assert.DoesNotContain(s1.Id, data.MinQuestions.Keys);
        Assert.Single(unreadable);
    }

    [Fact]
    public void Session_with_a_corrupt_evaluation_is_skipped_with_a_message()
    {
        var (s1, _, s3) = Build();
        File.WriteAllText(_kit.Store.FilePath(s1.Id, SessionStore.EvaluationFileName(TurnPhase.Interview)), "{ not json");
        var unreadable = new List<string>();

        var data = new HistoryService(_kit.Ws.Paths).Build(unreadable);

        Assert.Equal([s3.Id], data.Entries.Select(e => e.Id));
        Assert.Single(unreadable);
    }

    [Fact]
    public void Previous_completed_is_the_last_done_session_before_the_current_one()
    {
        var (s1, s2, s3) = Build();
        var all = _kit.Store.List();

        Assert.Null(HistoryService.PreviousCompleted(all, s1));
        Assert.Equal(s1.Id, HistoryService.PreviousCompleted(all, s2)!.Id);
        Assert.Equal(s1.Id, HistoryService.PreviousCompleted(all, s3)!.Id);
    }

    [Theory]
    [InlineData(70, 73, "+3")]
    [InlineData(73, 70, "-3")]
    [InlineData(70, 70, "0")]
    [InlineData(null, 70, "—")]
    [InlineData(70, null, "—")]
    public void Delta_is_signed_and_dashes_when_a_side_is_missing(int? previous, int? current, string expected)
    {
        Assert.Equal(expected, HistoryService.Delta(previous, current));
    }

    [Fact]
    public void Markdown_has_a_table_with_deltas_and_trend_lines()
    {
        var (s1, _, s3) = Build();
        var data = new HistoryService(_kit.Ws.Paths).Build();

        var md = HistoryService.Render(data, "en", TimeZoneInfo.Utc);

        Assert.StartsWith("# History\n", md, StringComparison.Ordinal);
        Assert.Contains("| Date | Id | Label | Overall | Δ | Pitch | Δ | Interview | Δ | Questions | Min | Weakest criterion |", md, StringComparison.Ordinal);
        Assert.Contains($"| 2026-12-09 14:30 | {s1.Id} | — | 68 | — | 70 | — | 68 | — | 3 | 2 | trap_handling |", md, StringComparison.Ordinal);
        Assert.Contains($"| 2026-12-09 16:31 | {s3.Id} | — | — | — | 73 | +3 | — | — | 0 | 2 | cv_consistency |", md, StringComparison.Ordinal);
        Assert.Contains("Overall: 68", md, StringComparison.Ordinal);
        Assert.Contains("Pitch: 70 → 73", md, StringComparison.Ordinal);
        Assert.Contains("Interview: 68  \n", md, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', md);
    }

    [Fact]
    public void Markdown_is_localized_and_handles_an_empty_history()
    {
        Build();
        var data = new HistoryService(_kit.Ws.Paths).Build();

        var pt = HistoryService.Render(data, "pt-BR", TimeZoneInfo.Utc);
        var empty = HistoryService.Render(new HistoryData([], new Dictionary<string, int>()), "en", TimeZoneInfo.Utc);

        Assert.StartsWith("# Histórico\n", pt, StringComparison.Ordinal);
        Assert.Contains("Tendência", pt, StringComparison.Ordinal);
        Assert.Contains("Critério mais fraco", pt, StringComparison.Ordinal);
        Assert.Equal("# History\n\nNo attempts yet.\n", empty);
    }

    [Fact]
    public void Table_cells_escape_pipes_in_labels()
    {
        _kit.NewSession("a|b");
        var data = new HistoryService(_kit.Ws.Paths).Build();

        var md = HistoryService.Render(data, "en", TimeZoneInfo.Utc);

        var withPipe = HistoryService.Render(new HistoryData([data.Entries[0] with { Label = "a|b" }], data.MinQuestions), "en", TimeZoneInfo.Utc);
        Assert.Contains("| a\\|b |", md, StringComparison.Ordinal);
        Assert.Contains("| a\\|b |", withPipe, StringComparison.Ordinal);
    }
}
