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
    public void Tiny_fragment_elision_does_not_match()
    {
        // Every fragment occurs somewhere in order, but they are too short to prove anything.
        const string quote = "e ... a ... o ... de ... que ... um";
        const string text = "Eu sei que de fato a equipe fez o trabalho de que um cliente precisava.";

        Assert.False(QuoteMatcher.IsWellFormed(quote));
        Assert.False(QuoteMatcher.Matches(quote, text));
        Assert.Equal(["e", "a", "o", "de", "que", "um"], QuoteMatcher.ShortFragments(quote));
    }

    [Fact]
    public void Mostly_elision_quote_with_one_short_fragment_does_not_match()
    {
        Assert.False(QuoteMatcher.Matches("eu liderei a migração ... em", Answer));
        Assert.Equal(["em"], QuoteMatcher.ShortFragments("eu liderei a migração ... em"));
    }

    [Fact]
    public void At_most_three_elisions_are_allowed()
    {
        const string three = "eu liderei a ... para microsserviços ... o offset é commitado ... depois de processar";
        const string four = "eu liderei a ... migração para ... microsserviços em ... o offset é commitado ... depois de processar";

        Assert.Equal(QuoteMatcher.MaxElisions, QuoteMatcher.ElisionCount(three));
        Assert.True(QuoteMatcher.Matches(three, Answer));
        Assert.Equal(4, QuoteMatcher.ElisionCount(four));
        Assert.False(QuoteMatcher.Matches(four, Answer));
    }

    [Theory]
    [InlineData("liderei a migr")]
    [InlineData("iderei a migração")]
    [InlineData("eu liderei ... ommitado depois de")]
    public void Fragments_must_start_and_end_at_word_boundaries(string quote)
    {
        Assert.False(QuoteMatcher.Matches(quote, Answer));
    }

    [Fact]
    public void Word_boundary_search_skips_a_mid_word_occurrence()
    {
        // The first "commit after" is inside "recommit afterwards"; the second one is whole words.
        Assert.True(QuoteMatcher.Matches("commit after", "we recommit afterwards, then commit after the write"));
        Assert.True(QuoteMatcher.Matches("partition key per account.", "I would use a partition key per account."));
    }

    [Fact]
    public void Fragments_must_be_in_order_and_not_overlap()
    {
        Assert.False(QuoteMatcher.Matches("o offset é commitado ... eu liderei a migração", Answer));
        Assert.False(QuoteMatcher.Matches("migração para ... para microsserviços", Answer));
    }

    [Fact]
    public void Elision_cannot_join_fragments_of_two_answers()
    {
        const string q1 = "I would use a partition key per account.";
        const string q2 = "Consumers commit after the database write.";
        const string quote = "a partition key ... consumers commit after";

        Assert.True(QuoteMatcher.IsWellFormed(quote));
        Assert.False(QuoteMatcher.Matches(quote, q1));
        Assert.False(QuoteMatcher.Matches(quote, q2));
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
        Assert.Equal(8, QuoteMatcher.MinFragmentChars);
        Assert.Equal(3, QuoteMatcher.MaxElisions);
        Assert.True(QuoteMatcher.MeaningfulLength("o offset ... é") < QuoteMatcher.MinMeaningfulChars);
        Assert.True(QuoteMatcher.MeaningfulLength("o offset é commitado") >= QuoteMatcher.MinMeaningfulChars);
    }
}
