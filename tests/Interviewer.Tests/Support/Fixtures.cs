using System.IO.Compression;
using System.Text;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Interviewer.Tests.Support;

public static class Fixtures
{
    public const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    public const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Fictional CV (persona "Sam Carter"), well over 200 non-blank characters.</summary>
    public static readonly string[] CvLines =
    [
        "Sam Carter - Senior Backend Engineer",
        "Eight years building payment systems in C# and .NET, with Kafka and PostgreSQL in production.",
        "Led a team of five engineers migrating a monolith to event-driven services at Northwind Pay.",
        "Designed idempotent consumers, outbox publishing and a replay tool that cut incident time by half.",
        "Skills: C#, ASP.NET Core, Kafka, PostgreSQL, Docker, Kubernetes, Azure, observability.",
    ];

    public static string CvText => string.Join("\n", CvLines);

    /// <summary>Fictional job description, over 300 characters.</summary>
    public static readonly string JdText = string.Join(
        "\n",
        "Senior Backend Engineer - Contoso Payments",
        "We run payment processing on .NET and need an engineer who owns services end to end.",
        "Must have: C#, ASP.NET Core, Kafka (consumers, partitions, offsets), PostgreSQL, Kubernetes.",
        "Nice to have: Azure, observability, domain-driven design.",
        "You will design idempotent consumers, review code and mentor two mid-level engineers.");

    /// <summary>A valid plan: required questions = 3 (kafka 2, k8s 1), plus 1 with the extras topic.</summary>
    public static string PlanJson(bool withExtras = false) =>
        "{ \"schemaVersion\": 1, \"topics\": ["
        + "{ \"id\": \"kafka\", \"name\": \"Kafka: consumers and partitions\", \"source\": \"jd\", \"priority\": 1 },"
        + "{ \"id\": \"k8s\", \"name\": \"Kubernetes basics\", \"source\": \"jd\", \"priority\": 2 },"
        + "{ \"id\": \"sql\", \"name\": \"PostgreSQL indexing\", \"source\": \"jd\", \"priority\": 3 },"
        + "{ \"id\": \"outbox\", \"name\": \"Outbox claim from the CV\", \"source\": \"cv\", \"priority\": 3 }"
        + (withExtras ? ",{ \"id\": \"ddd\", \"name\": \"Domain-driven design\", \"source\": \"extras\", \"priority\": 3 }" : string.Empty)
        + "] }";

    public static byte[] BuildDocx(params string[] paragraphs)
    {
        var body = string.Concat(paragraphs.Select(p => $"<w:p><w:r><w:t xml:space=\"preserve\">{Esc(p)}</w:t></w:r></w:p>"));
        return Zip(("word/document.xml", Document(body)));
    }

    public static byte[] BuildDocxFromBody(string bodyXml) => Zip(("word/document.xml", Document(bodyXml)));

    public static byte[] BuildDocxRaw(string documentXml) => Zip(("word/document.xml", documentXml));

    public static byte[] BuildZipWithout(string entryName) => Zip((entryName, "<x/>"));

    public static string Document(string bodyXml) =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:document xmlns:w=\"{W}\" xmlns:mc=\"{Mc}\"><w:body>{bodyXml}</w:body></w:document>";

    public static byte[] BuildPdf(params string[] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var text in pages)
        {
            var page = builder.AddPage(595, 842);
            var y = 780.0;
            foreach (var line in text.Split('\n'))
            {
                page.AddText(line, 11, new PdfPoint(40, y), font);
                y -= 16;
            }
        }

        return builder.Build();
    }

    public static byte[] BuildEmptyPdf()
    {
        var builder = new PdfDocumentBuilder();
        builder.AddPage(595, 842);
        return builder.Build();
    }

    private static string Esc(string s) => s.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal);

    private static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = zip.CreateEntry(name);
                using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                w.Write(content);
            }
        }

        return ms.ToArray();
    }
}
