using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Interviewer.Core.Cv;

public static class PdfTextExtractor
{
    public static ExtractedText Extract(byte[] pdf)
    {
        try
        {
            using var document = PdfDocument.Open(pdf);
            var pages = new List<string>();
            foreach (var page in document.GetPages())
            {
                pages.Add(PageText(page));
            }

            return new ExtractedText(string.Join("\n\n", pages), document.NumberOfPages);
        }
        catch (Exception ex) when (ex is not InterviewerException and not OutOfMemoryException)
        {
            throw new InterviewerException("PDF is encrypted or damaged; export it again");
        }
    }

    private static string PageText(UglyToad.PdfPig.Content.Page page)
    {
        try
        {
            return ContentOrderTextExtractor.GetText(page);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return page.Text;
        }
    }
}
