using Interviewer.Core.Rubric;
using Interviewer.Core.Workspace;

namespace Interviewer.Core.Evaluation;

/// <summary>Deterministic scores (spec 5.7): decimal arithmetic, MidpointRounding.AwayFromZero.</summary>
public static class ScoreCalculator
{
    /// <summary>
    /// total = round(Σ weight × score / 10). Criteria follow the rubric order; the evaluation must already be valid
    /// (every rubric criterion scored once), otherwise this throws.
    /// </summary>
    public static ScoreBreakdown Compute(PhaseEvaluation evaluation, RubricPhase rubricPhase)
    {
        var points = new List<CriterionPoints>(rubricPhase.Criteria.Count);
        foreach (var criterion in rubricPhase.Criteria)
        {
            var scored = evaluation.Criteria.SingleOrDefault(c => c.Id == criterion.Id)
                ?? throw new InvalidOperationException($"criterion '{criterion.Id}' is not scored; validate the evaluation first");
            points.Add(new CriterionPoints(criterion.Id, criterion.Weight, scored.Score, criterion.Weight * (decimal)scored.Score / 10m));
        }

        return new ScoreBreakdown(Round(points.Sum(p => p.Points)), points);
    }

    /// <summary>combined = round((pitch × w_pitch + interview × w_interview) / 100), or null unless both scores exist.</summary>
    public static int? Combined(int? pitch, int? interview, ScoreWeights weights) =>
        pitch is { } p && interview is { } i
            ? Round(((decimal)p * weights.Pitch + (decimal)i * weights.Interview) / 100m)
            : null;

    public static int Round(decimal value) => (int)Math.Round(value, 0, MidpointRounding.AwayFromZero);
}
