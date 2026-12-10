using System.Text.Json;
using Interviewer.Core;
using Interviewer.Core.Rubric;
using Interviewer.Core.Workspace;

namespace Interviewer.Cli.Commands;

public static class WorkspaceCommands
{
    public static IEnumerable<CommandSpec> Specs =>
    [
        new CommandSpec(
            "init",
            "Create the private workspace (me/) from the embedded scaffold.",
            [],
            [new OptionSpec("force", "overwrite an existing config.json and README.md")],
            Init),
        new CommandSpec(
            "doctor",
            "Check .NET, workspace, config, CV and rubric; prints ok/fix per check.",
            [],
            [new OptionSpec("json", "machine-readable output")],
            Doctor),
    ];

    internal static WorkspacePaths Paths(ParsedArgs a, CliContext c) =>
        new(WorkspaceLocator.ResolveHome(a.Home, c.GetEnv, c.CurrentDirectory));

    internal static int Init(ParsedArgs a, CliContext c)
    {
        var paths = Paths(a, c);
        var created = WorkspaceInitializer.Init(paths, a.Flag("force"));
        var o = new Output(c);
        o.Ok($"Workspace ready at {paths.Home}");
        foreach (var path in created)
        {
            o.Line($"  {path}");
        }

        o.Line();
        o.Line("Next: 1) dotnet interviewer cv import <file>  2) open Claude Code and run /setup");
        return ExitCodes.Ok;
    }

    internal static int Doctor(ParsedArgs a, CliContext c)
    {
        var paths = Paths(a, c);
        var checks = new List<DoctorCheck>
        {
            CheckRuntime(),
            CheckWorkspace(paths),
            CheckConfig(paths),
            CheckCv(paths),
            CheckRubric(),
            CheckSessions(paths),
        };
        var report = new DoctorReport(checks.All(x => x.Ok), checks);
        var o = new Output(c);
        if (a.Flag("json"))
        {
            o.Json(report);
        }
        else
        {
            foreach (var check in checks)
            {
                if (check.Ok)
                {
                    o.Ok($"ok  {check.Message}");
                }
                else
                {
                    o.Bad($"fix {check.Message}" + (check.Fix is null ? string.Empty : $" -> {check.Fix}"));
                }
            }
        }

        return report.Ok ? ExitCodes.Ok : ExitCodes.Error;
    }

    private static DoctorCheck CheckRuntime() =>
        Environment.Version.Major >= 10
            ? new("dotnet", true, $".NET runtime {Environment.Version}", null)
            : new("dotnet", false, $".NET runtime {Environment.Version} is older than 10", "install the .NET 10 SDK");

    private static DoctorCheck CheckWorkspace(WorkspacePaths p) =>
        Directory.Exists(p.Home) && Directory.Exists(p.SessionsDir)
            ? new("workspace", true, $"workspace at {p.Home}", null)
            : new("workspace", false, $"workspace not found at {p.Home}", "run `dotnet interviewer init`");

    private static DoctorCheck CheckConfig(WorkspacePaths p)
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

    private static DoctorCheck CheckCv(WorkspacePaths p)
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

    private static DoctorCheck CheckRubric()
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

    private static DoctorCheck CheckSessions(WorkspacePaths p)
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
