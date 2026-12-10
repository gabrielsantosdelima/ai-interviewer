using Interviewer.Core.Safety;

namespace Interviewer.Core.Cv;

/// <summary>Contents of me/cv.meta.json.</summary>
public sealed record CvMeta(
    string SourceName,
    string Format,
    string Sha256,
    string ImportedAt,
    int Pages,
    int Chars,
    int Words);

public sealed record CvImportResult(CvMeta Meta, IReadOnlyList<InjectionHit> Hits, bool TooShort);

/// <summary>Shape of `cv import --json`.</summary>
public sealed record CvImportReport(
    string Format,
    int Pages,
    int Chars,
    int Words,
    string CvText,
    IReadOnlyList<InjectionHit> Hits);

public sealed record ExtractedText(string Text, int Pages);
