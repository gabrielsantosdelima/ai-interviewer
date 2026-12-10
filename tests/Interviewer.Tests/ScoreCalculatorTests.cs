using System.Text.Json.Nodes;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public class ScoreCalculatorTests
{
    private static PhaseEvaluation PitchEval(params int[] scores) =>
        new(
            1,
            "20261209-1430",
            TurnPhase.Pitch,
            "1",
            "s",
            [.. RubricLoader.LoadEmbedded().Pitch.Criteria.Select((c, i) => new CriterionScore(c.Id, scores[i], "j", []))],
            [],
            [],
            [],
            []);

    private static ScoreBreakdown Pitch(params int[] scores) =>
        ScoreCalculator.Compute(PitchEval(scores), RubricLoader.LoadEmbedded().Pitch);

    [Fact]
    public void All_tens_is_100_and_all_zeros_is_0()
    {
        Assert.Equal(100, Pitch(10, 10, 10, 10, 10, 10, 10).Total);
        Assert.Equal(0, Pitch(0, 0, 0, 0, 0, 0, 0).Total);
    }

    [Fact]
    public void Mixed_scores_match_the_hand_computation_and_round_half_up()
    {
        // weights 10,10,20,15,15,15,15: 7 + 6 + 16 + 7.5 + 10.5 + 6 + 13.5 = 66.5 -> 67 (away from zero)
        var score = Pitch(7, 6, 8, 5, 7, 4, 9);

        Assert.Equal(67, score.Total);
        Assert.Equal([7.0m, 6.0m, 16.0m, 7.5m, 10.5m, 6.0m, 13.5m], score.Criteria.Select(c => c.Points));
    }

    [Fact]
    public void Below_half_rounds_down()
    {
        // 7 + 6 + 16 + 7.5 + 10.5 + 6 + 12 = 65
        Assert.Equal(65, Pitch(7, 6, 8, 5, 7, 4, 8).Total);

        // 1 + 0 + 0 + 1.5 + 0 + 0 + 0 = 2.5 -> 3; 0 + 0 + 0 + 1.5 = 1.5 -> 2
        Assert.Equal(3, Pitch(1, 0, 0, 1, 0, 0, 0).Total);
        Assert.Equal(2, Pitch(0, 0, 0, 1, 0, 0, 0).Total);
    }

    [Fact]
    public void Points_per_criterion_follow_rubric_order_with_weights()
    {
        var eval = PitchEval(1, 2, 3, 4, 5, 6, 7);
        var reversed = eval with { Criteria = [.. eval.Criteria.Reverse()] };

        var score = ScoreCalculator.Compute(reversed, RubricLoader.LoadEmbedded().Pitch);

        Assert.Equal(EvalFixtures.PitchIds, score.Criteria.Select(c => c.Id));
        Assert.Equal(new CriterionPoints("seniority", 20, 3, 6m), score.Criteria[2]);
    }

    [Theory]
    [InlineData(68, 61, 20, 80, 62)]
    [InlineData(55, 50, 20, 80, 51)]
    [InlineData(50, 51, 50, 50, 51)] // 50.5 -> 51
    [InlineData(68, 61, 0, 100, 61)]
    [InlineData(68, 61, 100, 0, 68)]
    [InlineData(0, 0, 20, 80, 0)]
    [InlineData(100, 100, 20, 80, 100)]
    public void Combined_uses_weights_and_rounds_half_up(int pitch, int interview, int wp, int wi, int expected)
    {
        Assert.Equal(expected, ScoreCalculator.Combined(pitch, interview, new ScoreWeights { Pitch = wp, Interview = wi }));
    }

    [Fact]
    public void Combined_is_null_when_a_part_is_missing()
    {
        var weights = new ScoreWeights();
        Assert.Null(ScoreCalculator.Combined(68, null, weights));
        Assert.Null(ScoreCalculator.Combined(null, 61, weights));
        Assert.Null(ScoreCalculator.Combined(null, null, weights));
    }

    [Fact]
    public void Combined_is_recalculated_when_an_evaluation_is_replaced_with_force()
    {
        using var kit = new SessionKit();
        var s = EvalFixtures.InterviewAnswered(kit, evaluatePitch: true, 7, 6, 8, 5, 7, 4, 9);
        Assert.Equal(67, kit.Service.Get(s.Id).Scores.Pitch);

        kit.Evaluations.Submit(s.Id, TurnPhase.Interview, EvalFixtures.Interview(s.Id, 6, 6, 6, 6, 6, 6, 6).ToJsonString(), false, false);
        Assert.Equal(new SessionScores(67, 60, 61), kit.Service.Get(s.Id).Scores); // 13.4 + 48 = 61.4

        JsonNode pitch = EvalFixtures.Pitch(s.Id, 10, 10, 10, 10, 10, 10, 10);
        var replaced = kit.Evaluations.Submit(s.Id, TurnPhase.Pitch, pitch.ToJsonString(), dryRun: false, force: true);

        Assert.True(replaced.Ok);
        Assert.Equal(new SessionScores(100, 60, 68), kit.Service.Get(s.Id).Scores); // 20 + 48
        Assert.Equal(SessionPhase.Done, kit.Service.Get(s.Id).Phase);
    }
}
