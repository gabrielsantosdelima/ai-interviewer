using Interviewer.Core;
using Interviewer.Core.Cv;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public class DocxTextExtractorTests
{
    private static string Text(string body) => DocxTextExtractor.Extract(Fixtures.BuildDocxFromBody(body)).Text;

    [Fact]
    public void Paragraphs_become_lines()
    {
        var result = DocxTextExtractor.Extract(Fixtures.BuildDocx("First line", "Second & <third>"));
        Assert.Equal("First line\nSecond & <third>\n", result.Text);
    }

    [Fact]
    public void Tab_and_break_are_kept()
    {
        var text = Text("<w:p><w:r><w:t>A</w:t><w:tab/><w:t>B</w:t><w:br/><w:t>C</w:t></w:r></w:p>");
        Assert.Equal("A\tB\nC\n", text);
    }

    [Fact]
    public void Table_cells_are_read_in_order()
    {
        var text = Text("<w:tbl><w:tr><w:tc><w:p><w:r><w:t>Role</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Engineer</w:t></w:r></w:p></w:tc></w:tr></w:tbl>");
        Assert.Equal("Role\nEngineer\n", text);
    }

    [Fact]
    public void Textbox_fallback_is_not_duplicated()
    {
        var body = "<w:p><w:r><mc:AlternateContent><mc:Choice Requires=\"wps\"><w:txbxContent><w:p><w:r><w:t>Boxed</w:t></w:r></w:p></w:txbxContent></mc:Choice>"
            + "<mc:Fallback><w:txbxContent><w:p><w:r><w:t>Boxed</w:t></w:r></w:p></w:txbxContent></mc:Fallback></mc:AlternateContent></w:r></w:p>";
        var text = Text(body);
        Assert.Equal(1, text.Split("Boxed").Length - 1);
    }

    [Fact]
    public void Missing_document_xml_is_exit_1()
    {
        var ex = Assert.Throws<InterviewerException>(() => DocxTextExtractor.Extract(Fixtures.BuildZipWithout("word/other.xml")));
        Assert.Equal(ExitCodes.Error, ex.ExitCode);
    }

    [Fact]
    public void Non_zip_bytes_are_exit_1()
    {
        var ex = Assert.Throws<InterviewerException>(() => DocxTextExtractor.Extract([1, 2, 3, 4, 5, 6, 7, 8]));
        Assert.Equal(ExitCodes.Error, ex.ExitCode);
        Assert.Contains("password-protected or damaged", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Dtd_is_rejected()
    {
        var xml = "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY x \"boom\">]>" + Fixtures.Document("<w:p><w:r><w:t>&x;</w:t></w:r></w:p>");
        var ex = Assert.Throws<InterviewerException>(() => DocxTextExtractor.Extract(Fixtures.BuildDocxRaw(xml)));
        Assert.Equal(ExitCodes.Error, ex.ExitCode);
    }

    [Fact]
    public void Part_over_limit_is_blocked()
    {
        var docx = Fixtures.BuildDocx(new string('x', 500));
        var ex = Assert.Throws<BlockedException>(() => DocxTextExtractor.Extract(docx, 100));
        Assert.Equal(ExitCodes.Blocked, ex.ExitCode);
    }
}
