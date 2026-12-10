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
            _ => new ExtractedText(new UTF8Encoding(false, false).GetString(bytes).TrimStart('﻿'), 1),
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

        Directory.CreateDirectory(paths.CvDir);
        foreach (var old in Directory.EnumerateFileSystemEntries(paths.CvDir))
        {
            if (Directory.Exists(old))
            {
                Directory.Delete(old, recursive: true);
            }
            else
            {
                File.Delete(old);
            }
        }

        File.Copy(file, Path.Combine(paths.CvDir, $"original.{format}"), overwrite: true);
        AtomicFile.WriteAllText(paths.CvText, text);
        AtomicFile.WriteAllText(paths.CvMeta, JsonDefaults.Serialize(meta));
        return new CvImportResult(meta, hits, TooShort: false);
    }
}
