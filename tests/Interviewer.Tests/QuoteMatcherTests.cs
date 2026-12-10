using Interviewer.Core.Text;
using Xunit;

namespace Interviewer.Tests;

public class QuoteMatcherTests
{
    private const string Answer = "Eu liderei a migração para microsserviços em 2021.\nO offset é commitado  depois de processar — sempre.";

    [Fact]
    public void Literal_quote_matches()
    {
        Assert.True(QuoteMatcher.Matches("liderei a migração para microsserviços", Answer));
    }

    [Theory]
    [InlineData("EU LIDEREI A MIGRAÇÃO")]
    [InlineData("o offset é commitado depois de processar")]
    [InlineData("em 2021. o offset é commitado")]
    [InlineData("  migração   para\tmicrosserviços  ")]
    public void Case_and_whitespace_differences_match(string quote)
    {
        Assert.True(QuoteMatcher.Matches(quote, Answer));
    }

    [Theory]
    [InlineData("depois de processar - sempre")]
    [InlineData("depois de processar – sempre")]
    public void Typographic_dashes_match_both_ways(string quote)
    {
        Assert.True(QuoteMatcher.Matches(quote, Answer));
        Assert.True(QuoteMatcher.Matches(quote, "o offset é commitado depois de processar - sempre"));
    }

    [Fact]
    public void Typographic_quotes_ellipsis_and_ligatures_match()
    {
        const string text = "It’s the “outbox” pattern… with eﬃcient retries";

        Assert.True(QuoteMatcher.Matches("it's the \"outbox\" pattern", text));
        Assert.True(QuoteMatcher.Matches("efficient retries", text));
        Assert.True(QuoteMatcher.Matches("It’s the “outbox”", "it's the \"outbox\" pattern"));
    }

    [Fact]
    public void Double_prime_is_symmetric()
    {
        // NFKC turns ″ into two primes, then each prime becomes ': both sides normalize the same way.
        Assert.True(QuoteMatcher.Matches("a 27″ monitor for reviews", "I bought a 27″ monitor for reviews"));
        Assert.True(QuoteMatcher.Matches("a 27'' monitor for reviews", "I bought a 27″ monitor for reviews"));
    }

    [Fact]
    public void Zero_width_and_soft_hyphen_are_ignored()
    {
        Assert.True(QuoteMatcher.Matches("microsserviços em 2021", "micros­servi​ços em 2021"));
    }

    [Theory]
    [InlineData("eu liderei ... depois de processar")]
    [InlineData("eu liderei...depois de processar")]
    [InlineData("eu liderei [...] depois de processar")]
    [InlineData("eu liderei … depois de processar")]
    public void Elision_in_order_matches(string quote)
    {
        Assert.True(QuoteMatcher.Matches(quote, Answer));
    }

    [Fact]
    public void Elision_out_of_order_does_not_match()
    {
        Assert.False(QuoteMatcher.Matches("depois de processar ... eu liderei", Answer));
    }

    [Fact]
    public void Missing_segment_fails()
    {
        Assert.False(QuoteMatcher.Matches("eu liderei ... kubernetes em produção", Answer));
        Assert.False(QuoteMatcher.Matches("liderei a migração para serverless", Answer));
    }

    [Fact]
    public void Accents_are_not_removed()
    {
        Assert.False(QuoteMatcher.Matches("o offset nao é commitado", "o offset não é commitado"));
        Assert.False(QuoteMatcher.Matches("a migracao para microsservicos", Answer));
    }

    [Fact]
    public void Quote_spanning_two_answers_does_not_match_either()
    {
        const string q1 = "I would use a partition key per account.";
        const string q2 = "Consumers commit after the database write.";

        Assert.False(QuoteMatcher.Matches("per account. consumers commit", q1));
        Assert.False(QuoteMatcher.Matches("per account. consumers commit", q2));
    }

    [Fact]
    public void Empty_or_elision_only_quote_never_matches()
    {
        Assert.False(QuoteMatcher.Matches(string.Empty, Answer));
        Assert.False(QuoteMatcher.Matches(" ... ", Answer));
    }

    [Theory]
    [InlineData("eu liderei a migração", 21)]
    [InlineData("  EU   liderei  ", 10)]
    [InlineData("eu liderei ... a migração", 20)]
    [InlineData("abc [...] def", 6)]
    [InlineData("…", 0)]
    public void MeaningfulLength_counts_normalized_text_without_elisions(string quote, int expected)
    {
        Assert.Equal(expected, QuoteMatcher.MeaningfulLength(quote));
    }

    [Fact]
    public void Short_quotes_are_detected()
    {
        Assert.Equal(15, QuoteMatcher.MinMeaningfulChars);
        Assert.True(QuoteMatcher.MeaningfulLength("o offset ... é") < QuoteMatcher.MinMeaningfulChars);
        Assert.True(QuoteMatcher.MeaningfulLength("o offset é commitado") >= QuoteMatcher.MinMeaningfulChars);
    }
}
