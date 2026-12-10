using System.Globalization;
using System.Text;
using Interviewer.Core.Budget;
using Interviewer.Core.Sessions;

namespace Interviewer.Core.Reports;

/// <summary>Markdown transcript for the agent and the evaluator (spec 6.3).</summary>
public static class TranscriptRenderer
{
    public static string Render(Session session, IReadOnlyList<Turn> turns, TurnPhase? phase)
    {
        var sb = new StringBuilder();
        sb.Append("# Transcript ").Append(session.Id).Append(" (phase: ").Append(phase is { } p ? WireNames.Of(p) : "all").Append(")\n");
        sb.Append("Only the candidate's answers (A:) are valid sources for `answer` quotes.\n");

        foreach (var turn in Select(turns, phase))
        {
            sb.Append('\n').Append("## ").Append(turn.Id).Append(" · ").Append(WireNames.Of(turn.Kind));
            if (turn.Topic is not null)
            {
                sb.Append(" · topic=").Append(turn.Topic);
            }

            if (turn.Difficulty is { } difficulty)
            {
                sb.Append(" · difficulty=").Append(difficulty);
            }

            if (turn.AnsweredAt is { } answeredAt)
            {
                var words = turn.Answer is null ? 0 : turn.Answer.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
                sb.Append(" · ").Append(BudgetCalculator.ActiveSeconds(session, turn.AskedAt, answeredAt)).Append("s · ").Append(words).Append(" words");
            }

            if (turn.Voice is { } voice)
            {
                sb.Append(" · voice ").Append(voice.AudioSeconds / 60).Append(':').Append((voice.AudioSeconds % 60).ToString("00", CultureInfo.InvariantCulture)).Append(" spoken");
                if (voice.Edited)
                {
                    sb.Append(" · edited after transcription");
                }
            }

            sb.Append('\n');
            sb.Append("**Q:** ").Append(turn.Question).Append('\n');
            sb.Append("**A:** ").Append(turn.Skipped ? "(skipped)" : turn.IsOpen ? "(no answer yet)" : turn.Answer).Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>The turns of one phase (all when <paramref name="phase"/> is null), in asked order.</summary>
    public static IReadOnlyList<Turn> Select(IReadOnlyList<Turn> turns, TurnPhase? phase) =>
        [.. turns.Where(t => phase is null || t.Phase == phase).OrderBy(t => t.Seq)];
}
