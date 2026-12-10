using System.Text.RegularExpressions;

namespace Interviewer.Core.Text;

/// <summary>
/// Checks that a quote occurs literally in a text (spec 6.3). Both sides go through <see cref="TextNormalizer.ForMatch"/>,
/// so typography, case and whitespace never matter, but accents and words do. " ... ", "..." and "[...]" elide parts:
/// every remaining segment must occur, in order, after the previous one.
/// </summary>
public static partial class QuoteMatcher
{
    public const int MinMeaningfulChars = 15;

    /// <summary>Length of the normalized quote without the elision separators.</summary>
    public static int MeaningfulLength(string quote) => Segments(quote).Sum(s => s.Length);

    public static bool Matches(string quote, string haystack) =>
        MatchesNormalized(Segments(quote), TextNormalizer.ForMatch(haystack));

    /// <summary>The non-empty normalized segments of a quote, split at the elision markers.</summary>
    internal static IReadOnlyList<string> Segments(string quote) =>
        [.. Elision().Split(TextNormalizer.ForMatch(quote)).Select(s => s.Trim()).Where(s => s.Length > 0)];

    /// <summary>Ordered ordinal search of pre-normalized segments in a pre-normalized haystack.</summary>
    internal static bool MatchesNormalized(IReadOnlyList<string> segments, string normalizedHaystack)
    {
        if (segments.Count == 0)
        {
            return false;
        }

        var from = 0;
        foreach (var segment in segments)
        {
            var at = normalizedHaystack.IndexOf(segment, from, StringComparison.Ordinal);
            if (at < 0)
            {
                return false;
            }

            from = at + segment.Length;
        }

        return true;
    }

    // After ForMatch, "…" is already "..." and whitespace is single spaces.
    [GeneratedRegex(@"\[\.{3}\]|\.{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex Elision();
}
