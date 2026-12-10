using Interviewer.Core;
using Interviewer.Core.Cv;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public class PdfTextExtractorTests
{
    [Fact]
    public void Two_pages_are_extracted_in_order()
    {
        var result = PdfTextExtractor.Extract(Fixtures.BuildPdf("Alpha page one", "Beta page two"));
        Assert.Equal(2, result.Pages);
        Assert.Contains("Alpha page one", result.Text, StringComparison.Ordinal);
        Assert.Contains("Beta page two", result.Text, StringComparison.Ordinal);
        Assert.True(result.Text.IndexOf("Alpha", StringComparison.Ordinal) < result.Text.IndexOf("Beta", StringComparison.Ordinal));
    }

    [Fact]
    public void Pdf_without_text_gives_empty_text()
    {
        var result = PdfTextExtractor.Extract(Fixtures.BuildEmptyPdf());
        Assert.Equal(1, result.Pages);
        Assert.True(string.IsNullOrWhiteSpace(result.Text));
    }

    [Fact]
    public void Garbage_bytes_are_exit_1()
    {
        var ex = Assert.Throws<InterviewerException>(() => PdfTextExtractor.Extract(new byte[] { 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 }));
        Assert.Equal(ExitCodes.Error, ex.ExitCode);
        Assert.Contains("encrypted or damaged", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Truncated_pdf_is_exit_1()
    {
        var bytes = Fixtures.BuildPdf("Some text here");
        var ex = Assert.Throws<InterviewerException>(() => PdfTextExtractor.Extract(bytes[..40]));
        Assert.Equal(ExitCodes.Error, ex.ExitCode);
    }
}
