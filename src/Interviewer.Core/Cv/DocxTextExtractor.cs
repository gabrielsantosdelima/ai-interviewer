using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Interviewer.Core.Cv;

public static class DocxTextExtractor
{
    public const long DefaultMaxPartBytes = 20L * 1024 * 1024;

    private const string WordNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string McNs = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    public static ExtractedText Extract(byte[] docx) => Extract(docx, DefaultMaxPartBytes);

    internal static ExtractedText Extract(byte[] docx, long maxPartBytes)
    {
        byte[] xml;
        try
        {
            using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
            var entry = zip.GetEntry("word/document.xml")
                ?? throw new InterviewerException("DOCX has no word/document.xml; export it again");
            xml = ReadBounded(entry, maxPartBytes);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            throw new InterviewerException("DOCX is password-protected or damaged");
        }

        try
        {
            return new ExtractedText(ParseText(xml), 1);
        }
        catch (XmlException ex)
        {
            throw new InterviewerException($"DOCX is damaged or contains a DTD (not allowed): {ex.Message}");
        }
    }

    private static byte[] ReadBounded(ZipArchiveEntry entry, long max)
    {
        if (entry.Length > max)
        {
            throw TooLarge(max);
        }

        // The declared length can lie, so the real read is bounded as well.
        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > max)
            {
                throw TooLarge(max);
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static BlockedException TooLarge(long max) =>
        new($"DOCX content is larger than {max / (1024 * 1024)} MB; export a smaller file");

    private static string ParseText(byte[] xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new MemoryStream(xml), settings);
        var output = new StringBuilder();
        var paragraphs = new Stack<StringBuilder>();
        StringBuilder Target() => paragraphs.Count > 0 ? paragraphs.Peek() : output;

        var more = reader.Read();
        while (more)
        {
            // true: the current node is consumed, read the next. false: the reader already sits on an unprocessed node.
            var consumed = true;
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == McNs && reader.LocalName == "Fallback")
            {
                reader.Skip();
                consumed = false;
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == WordNs)
            {
                switch (reader.LocalName)
                {
                    case "p" when reader.IsEmptyElement:
                        output.Append('\n');
                        break;
                    case "p":
                        paragraphs.Push(new StringBuilder());
                        break;
                    case "t":
                        if (!reader.IsEmptyElement)
                        {
                            // Reading the content moves the reader past </w:t>.
                            Target().Append(reader.ReadElementContentAsString());
                            consumed = false;
                        }

                        break;
                    case "tab":
                        Target().Append('\t');
                        break;
                    case "br" or "cr":
                        Target().Append('\n');
                        break;
                }
            }
            else if (reader.NodeType == XmlNodeType.EndElement && reader.NamespaceURI == WordNs && reader.LocalName == "p")
            {
                if (paragraphs.Count > 0)
                {
                    output.Append(paragraphs.Pop()).Append('\n');
                }
            }

            more = consumed ? reader.Read() : !reader.EOF;
        }

        return output.ToString();
    }
}
