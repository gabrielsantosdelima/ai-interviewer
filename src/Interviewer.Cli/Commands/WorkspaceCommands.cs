using Interviewer.Core;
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
        var checks = DoctorChecks.All(paths);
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
}
