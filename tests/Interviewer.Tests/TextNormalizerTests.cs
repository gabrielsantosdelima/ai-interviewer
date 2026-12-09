using Interviewer.Core.Text;
using Xunit;

namespace Interviewer.Tests;

public class TextNormalizerTests
{
    [Fact]
    public void ForStorage_converts_line_endings_and_trims()
    {
        Assert.Equal("a\nb\nc", TextNormalizer.ForStorage("  a\r\nb\rc \n"));
        Assert.Equal("x  y", TextNormalizer.ForStorage("\n x  y \n"));
    }

    [Fact]
    public void ForMatch_applies_nfkc_ligatures() =>
        Assert.Equal("official file", TextNormalizer.ForMatch("oﬃcial ﬁle"));

    [Theory]
    [InlineData("it’s", "it's")]
    [InlineData("“quoted”", "\"quoted\"")]
    [InlineData("a–b—c−d", "a-b-c-d")]
    [InlineData("wait…", "wait...")]
    [InlineData("‚a‚", "'a'")]
    [InlineData("„a”", "\"a\"")]
    [InlineData("a″", "a''")] // NFKC decomposes ″ into two ′ before the quote mapping runs
    public void ForMatch_normalizes_typographic_characters(string input, string expected) =>
        Assert.Equal(expected, TextNormalizer.ForMatch(input));

    [Fact]
    public void ForMatch_collapses_whitespace_and_lowers() =>
        Assert.Equal("hello big world", TextNormalizer.ForMatch("  HELLO \t big\n\n world  "));

    [Fact]
    public void ForMatch_removes_invisible_characters() =>
        Assert.Equal("cooperate", TextNormalizer.ForMatch("co­op​erate‌‍﻿"));

    [Fact]
    public void ForMatch_keeps_accents() =>
        Assert.NotEqual(TextNormalizer.ForMatch("nao"), TextNormalizer.ForMatch("não"));

    [Theory]
    [InlineData("Acme Corp!", "acme-corp")]
    [InlineData("Ação & Emoção", "acao-emocao")]
    [InlineData("  --Hello__World--  ", "hello-world")]
    [InlineData("!!!", "")]
    public void Slug_removes_diacritics_and_symbols(string input, string expected) =>
        Assert.Equal(expected, TextNormalizer.Slug(input));

    [Fact]
    public void Slug_respects_max_length()
    {
        var slug = TextNormalizer.Slug(new string('a', 50));
        Assert.Equal(30, slug.Length);
        Assert.Equal("abc", TextNormalizer.Slug("abc-def", 3));
        Assert.Equal("abc", TextNormalizer.Slug("abc-def", 4));
    }
}
