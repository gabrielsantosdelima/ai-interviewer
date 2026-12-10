using System.Globalization;
using System.Text.RegularExpressions;

namespace Interviewer.Core.Text;

/// <summary>
/// Checks that a quote occurs literally in a text (spec 6.3). Both sides go through <see cref="TextNormalizer.ForMatch"/>,
/// so typography, case and whitespace never matter, but accents and words do. " ... ", "..." and "[...]" elide parts:
/// every remaining fragment must occur, in order and without overlapping, after the previous one.
/// Elision is restricted so it cannot stitch a quote out of scattered letters: at most <see cref="MaxElisions"/> markers,
/// every fragment at least <see cref="MinFragmentChars"/> long, and fragments match whole words only (a fragment that
/// starts or ends with a letter or digit cannot start or end in the middle of a word of the text).
/// </summary>
public static partial class QuoteMatcher
{
    public const int MinMeaningfulChars = 15;

    /// <summary>Minimum normalized length of each fragment of a quote (between elision markers).</summary>
    public const int MinFragmentChars = 8;

    /// <summary>Maximum number of elision markers in one quote (so at most MaxElisions + 1 fragments).</summary>
    public const int MaxElisions = 3;

    /// <summary>Length of the normalized quote without the elision separators.</summary>
    public static int MeaningfulLength(string quote) => Segments(quote).Sum(s => s.Length);

    /// <summary>Number of elision markers (" ... ", "...", "[...]", "…") in the quote.</summary>
    public static int ElisionCount(string quote) => Elision().Count(TextNormalizer.ForMatch(quote));

    /// <summary>The normalized fragments shorter than <see cref="MinFragmentChars"/>.</summary>
    public static IReadOnlyList<string> ShortFragments(string quote) =>
        [.. Segments(quote).Where(s => s.Length < MinFragmentChars)];

    /// <summary>True when the elision rules hold: at least one fragment, every fragment long enough, few enough markers.</summary>
    public static bool IsWellFormed(string quote) => IsWellFormed(Segments(quote), ElisionCount(quote));

    public static bool Matches(string quote, string haystack) =>
        IsWellFormed(quote) && MatchesNormalized(Segments(quote), TextNormalizer.ForMatch(haystack));

    /// <summary>The non-empty normalized segments of a quote, split at the elision markers.</summary>
    internal static IReadOnlyList<string> Segments(string quote) =>
        [.. Elision().Split(TextNormalizer.ForMatch(quote)).Select(s => s.Trim()).Where(s => s.Length > 0)];

    private static bool IsWellFormed(IReadOnlyList<string> segments, int elisions) =>
        segments.Count > 0 && elisions <= MaxElisions && segments.All(s => s.Length >= MinFragmentChars);

    /// <summary>
    /// Ordered, non-overlapping, whole-word ordinal search of pre-normalized segments in a pre-normalized haystack.
    /// Callers are responsible for the elision rules (<see cref="IsWellFormed(string)"/>).
    /// </summary>
    internal static bool MatchesNormalized(IReadOnlyList<string> segments, string normalizedHaystack)
    {
        if (segments.Count == 0)
        {
            return false;
        }

        var from = 0;
        foreach (var segment in segments)
        {
            var at = IndexOfWholeWords(normalizedHaystack, segment, from);
            if (at < 0)
            {
                return false;
            }

            from = at + segment.Length;
        }

        return true;
    }

    /// <summary>First occurrence at or after <paramref name="from"/> that does not start or end inside a word.</summary>
    private static int IndexOfWholeWords(string haystack, string segment, int from)
    {
        var checkStart = IsWordChar(segment[0]);
        var checkEnd = IsWordChar(segment[^1]);
        while (from <= haystack.Length)
        {
            var at = haystack.IndexOf(segment, from, StringComparison.Ordinal);
            if (at < 0)
            {
                return -1;
            }

            var end = at + segment.Length;
            var startOk = !checkStart || at == 0 || !IsWordChar(haystack[at - 1]);
            var endOk = !checkEnd || end == haystack.Length || !IsWordChar(haystack[end]);
            if (startOk && endOk)
            {
                return at;
            }

            from = at + 1;
        }

        return -1;
    }

    private static bool IsWordChar(char c) =>
        char.IsLetterOrDigit(c)
        || CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    // After ForMatch, "…" is already "..." and whitespace is single spaces.
    [GeneratedRegex(@"\[\.{3}\]|\.{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex Elision();
}
