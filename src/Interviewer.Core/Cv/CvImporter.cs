using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Interviewer.Core.Json;
using Interviewer.Core.Safety;
using Interviewer.Core.Text;
using Interviewer.Core.Workspace;

namespace Interviewer.Core.Cv;

public static class CvImporter
{
    public const long DefaultMaxFileBytes = 20L * 1024 * 1024;
    public const int MinNonBlankChars = 200;

    public static CvImportResult Import(WorkspacePaths paths, string file, TimeProvider clock) =>
        Import(paths, file, clock, DefaultMaxFileBytes);

    internal static CvImportResult Import(WorkspacePaths paths, string file, TimeProvider clock, long maxFileBytes)
    {
        var ext = Path.GetExtension(file).ToLowerInvariant();
        if (ext is not (".pdf" or ".docx" or ".txt" or ".md"))
        {
            throw new UsageException(
                $"unsupported CV format '{ext}': save as PDF or DOCX (also accepted: .txt, .md)");
        }

        var info = new FileInfo(file);
        if (!info.Exists)
        {
            throw new InterviewerException($"file not found: {file}");
        }

        if (info.Length > maxFileBytes)
        {
            throw new BlockedException(
                $"CV file is larger than {maxFileBytes / (1024 * 1024)} MB: {file}",
                ["export a smaller PDF/DOCX or paste the text into a .md file"]);
        }

        var bytes = File.ReadAllBytes(file);
        var format = ext[1..];
        var extracted = format switch
        {
            "pdf" => PdfTextExtractor.Extract(bytes),
            "docx" => DocxTextExtractor.Extract(bytes),
            _ => new ExtractedText(DecodeText(bytes), 1),
        };

        var text = TextNormalizer.ForStorage(extracted.Text);
        var meta = new CvMeta(
            Path.GetFileName(file),
            format,
            Convert.ToHexStringLower(SHA256.HashData(bytes)),
            clock.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            extracted.Pages,
            text.Length,
            text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length);
        var hits = InjectionScanner.Scan(text);

        if (text.Count(ch => !char.IsWhiteSpace(ch)) < MinNonBlankChars)
        {
            return new CvImportResult(meta, hits, TooShort: true);
        }

        // Everything is written from the in-memory bytes (never from the source path, which may be the
        // stored original itself). Each file goes through a temp file + move, and cv.meta.json is last.
        Directory.CreateDirectory(paths.CvDir);
        var original = Path.Combine(paths.CvDir, $"original.{format}");
        var tmpOriginal = $"{original}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(tmpOriginal, bytes);
            File.Move(tmpOriginal, original, overwrite: true);
        }
        catch
        {
            TryDelete(tmpOriginal);
            throw;
        }

        AtomicFile.WriteAllText(paths.CvText, text);
        AtomicFile.WriteAllText(paths.CvMeta, JsonDefaults.Serialize(meta));

        foreach (var other in SupportedFormats.Where(f => f != format))
        {
            TryDelete(Path.Combine(paths.CvDir, $"original.{other}"));
        }

        return new CvImportResult(meta, hits, TooShort: false);
    }

    private static readonly string[] SupportedFormats = ["pdf", "docx", "txt", "md"];

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best effort cleanup.
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort cleanup.
        }
    }

    private static string DecodeText(byte[] bytes)
    {
        Encoding encoding;
        var skip = 0;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            encoding = new UTF8Encoding(false, true);
            skip = 3;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encoding = new UnicodeEncoding(false, false, true);
            skip = 2;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encoding = new UnicodeEncoding(true, false, true);
            skip = 2;
        }
        else
        {
            encoding = new UTF8Encoding(false, true);
        }

        try
        {
            return encoding.GetString(bytes, skip, bytes.Length - skip);
        }
        catch (DecoderFallbackException)
        {
            throw new BlockedException(
                "file is not valid UTF-8 text",
                ["save the CV as UTF-8 (or export it as PDF/DOCX)"]);
        }
    }
}
