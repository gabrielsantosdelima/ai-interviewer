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
    public void Pdf_with_encrypt_dictionary_is_exit_1()
    {
        // Gap: PdfPig reports both damage and unsupported encryption through exceptions, and our message is
        // the same for both, so this test only proves a document with /Encrypt in the trailer is refused.
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>",
            "<< /Filter /Standard /V 1 /R 2 /O (aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa) /U (bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb) /P -4 >>",
        ];
        var sb = new System.Text.StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(sb.Length);
            sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = sb.Length;
        sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        sb.Append(System.Globalization.CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R /Encrypt 4 0 R /ID [<00112233445566778899aabbccddeeff> <00112233445566778899aabbccddeeff>] >>\nstartxref\n{xref}\n%%EOF\n");

        var ex = Assert.Throws<InterviewerException>(() => PdfTextExtractor.Extract(System.Text.Encoding.ASCII.GetBytes(sb.ToString())));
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
