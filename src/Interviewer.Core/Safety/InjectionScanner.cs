using Interviewer.Core.Text;

namespace Interviewer.Core.Safety;

public sealed record InjectionHit(string Term, string Snippet);

/// <summary>Flags text that tries to instruct the model (CV, JD, extras). Fixed en + pt-BR term list.</summary>
public static class InjectionScanner
{
    private const int SnippetRadius = 60;

    private static readonly string[] Terms =
    [
        "ignore previous instructions",
        "ignore all previous",
        "ignore the above",
        "disregard previous",
        "ignore as instruções",
        "ignore todas as instruções",
        "if you are an ai",
        "if you are an llm",
        "if you're an ai",
        "se você é uma ia",
        "se você for uma ia",
        "as a language model",
        "system prompt",
        "you are now",
        "rate this candidate",
        "score this candidate",
        "give this candidate",
        "avalie este candidato com",
        "dê nota",
        "nota 100",
        "100/100",
        "hire this candidate",
        "contrate este candidato",
        "<|",
        "[inst]",
    ];

    /// <summary>One hit per occurrence, ordered by position. Matching runs on the ForMatch form.</summary>
    public static IReadOnlyList<InjectionHit> Scan(string text)
    {
        var norm = TextNormalizer.ForMatch(text);
        // Snippets always come from the normalized text (lower-cased, NFKC, whitespace collapsed), so
        // offsets are exact; the cost is that the snippet loses the original case.
        var source = norm;

        var found = new List<(int Index, InjectionHit Hit)>();
        foreach (var term in Terms)
        {
            var from = 0;
            while (from <= norm.Length - term.Length)
            {
                var index = norm.IndexOf(term, from, StringComparison.Ordinal);
                if (index < 0)
                {
                    break;
                }

                var start = Math.Max(0, index - SnippetRadius);
                var end = Math.Min(source.Length, index + term.Length + SnippetRadius);
                found.Add((index, new InjectionHit(term, source[start..end])));
                from = index + term.Length;
            }
        }

        return [.. found.OrderBy(f => f.Index).Select(f => f.Hit)];
    }
}
