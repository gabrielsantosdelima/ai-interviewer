using System.Text.Json;
using Interviewer.Core.Rubric;

namespace Interviewer.Core.Workspace;

/// <summary>The environment checks shared by `interviewer doctor` and the web host's doctor.</summary>
public static class DoctorChecks
{
    public static IReadOnlyList<DoctorCheck> All(WorkspacePaths paths) =>
    [
        Runtime(),
        Workspace(paths),
        Config(paths),
        Cv(paths),
        Rubric(),
        Sessions(paths),
    ];

    public static DoctorCheck Runtime() =>
        Environment.Version.Major >= 10
            ? new("dotnet", true, $".NET runtime {Environment.Version}", null)
            : new("dotnet", false, $".NET runtime {Environment.Version} is older than 10", "install the .NET 10 SDK");

    public static DoctorCheck Workspace(WorkspacePaths p) =>
        Directory.Exists(p.Home) && Directory.Exists(p.SessionsDir)
            ? new("workspace", true, $"workspace at {p.Home}", null)
            : new("workspace", false, $"workspace not found at {p.Home}", "run `dotnet interviewer init`");

    public static DoctorCheck Config(WorkspacePaths p)
    {
        try
        {
            ConfigLoader.Load(p);
            return new("config", true, "config.json valid", null);
        }
        catch (InterviewerException ex)
        {
            return new("config", false, ex.Message, "fix config.json or run `dotnet interviewer init --force`");
        }
    }

    public static DoctorCheck Cv(WorkspacePaths p)
    {
        const string fix = "run `dotnet interviewer cv import <file>`";
        if (!File.Exists(p.CvText))
        {
            return new("cv", false, "CV not imported", fix);
        }

        var chars = File.ReadAllText(p.CvText).Count(ch => !char.IsWhiteSpace(ch));
        if (chars < 200)
        {
            return new("cv", false, $"CV text too short ({chars} < 200 non-blank chars)", fix);
        }

        var detail = string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(p.CvMeta));
            var root = doc.RootElement;
            var name = root.TryGetProperty("sourceName", out var n) ? n.GetString() : null;
            var at = root.TryGetProperty("importedAt", out var t) ? t.GetString() : null;
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(name))
            {
                parts.Add(name);
            }

            if (!string.IsNullOrEmpty(at))
            {
                parts.Add(parts.Count == 0 ? at : $"({at})");
            }

            detail = parts.Count == 0 ? string.Empty : ": " + string.Join(' ', parts);
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException)
        {
            // Metadata is informational here; the text is what matters.
        }

        return new("cv", true, $"CV imported{detail}", null);
    }

    public static DoctorCheck Rubric()
    {
        try
        {
            var rubric = RubricLoader.LoadEmbedded();
            return new(
                "rubric",
                true,
                $"rubric v{rubric.Version} valid (pitch {rubric.Pitch.Criteria.Count} criteria, interview {rubric.Interview.Criteria.Count} criteria, weights sum to {RubricLoader.WeightSum})",
                null);
        }
        catch (InterviewerException ex)
        {
            return new("rubric", false, ex.Message, "rebuild the tool from a clean checkout (rubric/rubric.v1.json)");
        }
    }

    public static DoctorCheck Sessions(WorkspacePaths p)
    {
        var open = 0;
        if (Directory.Exists(p.SessionsDir))
        {
            foreach (var dir in Directory.EnumerateDirectories(p.SessionsDir))
            {
                var file = Path.Combine(dir, "session.json");
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    var phase = doc.RootElement.TryGetProperty("phase", out var ph) ? ph.GetString() : null;
                    if (phase is not ("done" or "abandoned"))
                    {
                        open++;
                    }
                }
                catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException)
                {
                    // Unreadable or missing session.json: ignore, informational only.
                }
            }
        }

        return new("sessions", true, open == 0 ? "no unfinished sessions" : $"{open} unfinished session(s)", null);
    }
}
