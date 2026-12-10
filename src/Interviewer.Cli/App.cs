using Interviewer.Cli.Commands;
using Interviewer.Core;

namespace Interviewer.Cli;

public static class App
{
    public static IReadOnlyList<CommandSpec> Commands { get; } = [.. WorkspaceCommands.Specs, .. CvCommands.Specs, .. SessionCommands.Specs, .. TurnCommands.Specs, .. RubricCommands.Specs, .. EvalCommands.Specs];

    public static int Run(string[] args, CliContext ctx)
    {
        try
        {
            var parsed = ArgParser.Parse(Commands, args);
            if (parsed.VersionRequested)
            {
                ctx.Out.WriteLine($"interviewer {VersionInfo.Current}");
                return ExitCodes.Ok;
            }

            if (parsed.HelpRequested)
            {
                ctx.Out.Write(parsed.Command is null ? ArgParser.GeneralHelp(Commands) : ArgParser.CommandHelp(parsed.Command));
                return ExitCodes.Ok;
            }

            return parsed.Command!.Handler(parsed, ctx);
        }
        catch (InterviewerException ex)
        {
            ctx.Err.WriteLine($"error: {ex.Message}");
            if (ex is BlockedException blocked)
            {
                foreach (var detail in blocked.Details)
                {
                    ctx.Err.WriteLine($"  {detail}");
                }
            }

            return ex.ExitCode;
        }
        catch (OperationCanceledException)
        {
            return ExitCodes.Interrupted;
        }
        catch (Exception ex)
        {
            ctx.Err.WriteLine($"error: {ex.Message}");
            return ExitCodes.Error;
        }
    }
}
