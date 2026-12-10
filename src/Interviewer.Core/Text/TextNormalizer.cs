using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Interviewer.Core.Text;

public static partial class TextNormalizer
{
    /// <summary>CRLF/CR to LF, trimmed at both ends; everything else verbatim.</summary>
    public static string ForStorage(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();

    /// <summary>Canonical form for quote matching. Accents are kept.</summary>
    public static string ForMatch(string text)
    {
        var s = text.Normalize(NormalizationForm.FormKC);
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            switch (ch)
            {
                case '­' or (>= '​' and <= '‍') or '﻿':
                    break;
                case '‘' or '’' or '‚' or '′':
                    sb.Append('\'');
                    break;
                case '“' or '”' or '„' or '″':
                    sb.Append('"');
                    break;
                case '–' or '—' or '−':
                    sb.Append('-');
                    break;
                case '…':
                    sb.Append("...");
                    break;
                default:
                    sb.Append(ch);
                    break;
            }
        }

        return Whitespace().Replace(sb.ToString().ToLowerInvariant(), " ").Trim();
    }

    /// <summary>Lowercase, no diacritics, non-alphanumerics collapsed to a single '-'.</summary>
    public static string Slug(string text, int max = 30)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var c = char.ToLowerInvariant(ch);
            sb.Append(c is (>= 'a' and <= 'z') or (>= '0' and <= '9') ? c : '-');
        }

        var slug = Dashes().Replace(sb.ToString(), "-").Trim('-');
        if (slug.Length > max)
        {
            slug = slug[..max].TrimEnd('-');
        }

        return slug;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex("-+")]
    private static partial Regex Dashes();
}
