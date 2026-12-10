using System.Globalization;
using System.Text;
using Interviewer.Core;

namespace Interviewer.Cli;

/// <summary>A flag (ValueName null) or a value option.</summary>
public sealed record OptionSpec(
    string Name,
    string Description,
    string? ValueName = null,
    bool Required = false,
    string[]? Choices = null)
{
    public bool IsFlag => ValueName is null;
}

public sealed record PositionalSpec(string Name, bool Required = true);

public sealed record CommandSpec(
    string Path,
    string Summary,
    IReadOnlyList<PositionalSpec> Positionals,
    IReadOnlyList<OptionSpec> Options,
    Func<ParsedArgs, CliContext, int> Handler)
{
    public string Usage
    {
        get
        {
            var sb = new StringBuilder("interviewer ").Append(Path);
            foreach (var p in Positionals)
            {
                sb.Append(p.Required ? $" <{p.Name}>" : $" [<{p.Name}>]");
            }

            foreach (var o in Options)
            {
                var text = o.IsFlag ? $"--{o.Name}" : $"--{o.Name} <{o.ValueName}>";
                sb.Append(o.Required ? $" {text}" : $" [{text}]");
            }

            return sb.Append(" [--home <dir>]").ToString();
        }
    }
}

public sealed class ParsedArgs
{
    public CommandSpec? Command { get; init; }
    public List<string> Positionals { get; } = [];
    public Dictionary<string, string> Options { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Flags { get; } = new(StringComparer.Ordinal);
    public string? Home { get; init; }
    public bool HelpRequested { get; init; }
    public bool VersionRequested { get; init; }

    public string Positional(int index) => Positionals[index];

    public string? PositionalOrNull(int index) => index < Positionals.Count ? Positionals[index] : null;

    public bool Flag(string name) => Flags.Contains(name);

    public string? Option(string name) => Options.GetValueOrDefault(name);

    public int? IntOption(string name, int min, int max)
    {
        if (!Options.TryGetValue(name, out var raw))
        {
            return null;
        }

        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < min || value > max)
        {
            throw new UsageException($"--{name} must be an integer between {min} and {max} (got '{raw}')");
        }

        return value;
    }
}

public static class ArgParser
{
    public const string Epilogue =
        "Typical loop: session new -> turn ask / turn answer (repeat) -> eval submit -> report\n" +
        "Exit codes: 0 ok, 1 error, 2 usage, 3 review/stop, 4 blocked. Docs: docs/cli.md";

    public static ParsedArgs Parse(IReadOnlyList<CommandSpec> commands, string[] args)
    {
        var dashIndex = Array.IndexOf(args, "--");
        var before = dashIndex < 0 ? args : args[..dashIndex];
        var after = dashIndex < 0 ? [] : args[(dashIndex + 1)..];

        string? home = null;
        bool help = false, version = false;
        var tokens = new List<string>();
        for (var i = 0; i < before.Length; i++)
        {
            var t = before[i];
            if (t == "--version")
            {
                version = true;
            }
            else if (t is "-h" or "--help")
            {
                help = true;
            }
            else if (t == "--home")
            {
                home = i + 1 < before.Length ? before[++i] : throw new UsageException("--home requires a directory");
            }
            else if (t.StartsWith("--home=", StringComparison.Ordinal))
            {
                home = t["--home=".Length..];
            }
            else
            {
                tokens.Add(t);
            }
        }

        if (version)
        {
            return new ParsedArgs { VersionRequested = true, Home = home };
        }

        var words = tokens.TakeWhile(t => !t.StartsWith('-')).ToList();
        CommandSpec? command = null;
        for (var n = words.Count; n >= 1 && command is null; n--)
        {
            var candidate = string.Join(' ', words.Take(n));
            command = commands.FirstOrDefault(c => c.Path == candidate);
            if (command is not null)
            {
                tokens.RemoveRange(0, n);
            }
        }

        if (command is null)
        {
            if (help)
            {
                return new ParsedArgs { HelpRequested = true, Home = home };
            }

            if (tokens.Count == 0)
            {
                throw new UsageException("no command given. Run `interviewer -h` for the list of commands.");
            }

            throw words.Count == 0
                ? new UsageException($"unknown option '{tokens[0]}'. Run `interviewer -h`.")
                : new UsageException($"unknown command '{string.Join(' ', words)}'. Run `interviewer -h` for the list of commands.");
        }

        if (help)
        {
            return new ParsedArgs { Command = command, HelpRequested = true, Home = home };
        }

        var parsed = new ParsedArgs { Command = command, Home = home };
        for (var i = 0; i < tokens.Count; i++)
        {
            var t = tokens[i];
            if (t == "-" || !t.StartsWith('-'))
            {
                parsed.Positionals.Add(t);
                continue;
            }

            var name = t.StartsWith("--", StringComparison.Ordinal) ? t[2..] : throw Fail(command, $"unknown option '{t}'");
            string? inline = null;
            var eq = name.IndexOf('=', StringComparison.Ordinal);
            if (eq >= 0)
            {
                inline = name[(eq + 1)..];
                name = name[..eq];
            }

            var spec = command.Options.FirstOrDefault(o => o.Name == name)
                ?? throw Fail(command, $"unknown option '--{name}'");
            if (spec.IsFlag)
            {
                if (inline is not null)
                {
                    throw Fail(command, $"option '--{name}' does not take a value");
                }

                parsed.Flags.Add(name);
                continue;
            }

            var value = inline ?? (i + 1 < tokens.Count ? tokens[++i] : throw Fail(command, $"option '--{name}' requires a value"));
            if (spec.Choices is not null && !spec.Choices.Contains(value, StringComparer.Ordinal))
            {
                throw Fail(command, $"invalid value '{value}' for --{name}; valid values: {string.Join(", ", spec.Choices)}");
            }

            parsed.Options[name] = value;
        }

        parsed.Positionals.AddRange(after);

        foreach (var o in command.Options.Where(o => o.Required && !parsed.Options.ContainsKey(o.Name)))
        {
            throw Fail(command, $"missing required option --{o.Name}");
        }

        var required = command.Positionals.Count(p => p.Required);
        if (parsed.Positionals.Count < required)
        {
            throw Fail(command, $"missing required argument <{command.Positionals[parsed.Positionals.Count].Name}>");
        }

        if (parsed.Positionals.Count > command.Positionals.Count)
        {
            throw Fail(command, $"unexpected argument '{parsed.Positionals[command.Positionals.Count]}'");
        }

        return parsed;
    }

    public static string GeneralHelp(IReadOnlyList<CommandSpec> commands)
    {
        var sb = new StringBuilder();
        sb.AppendLine("interviewer: personal technical interviewer CLI (no network access)");
        sb.AppendLine();
        sb.AppendLine("Usage: interviewer <command> [args] [options]");
        sb.AppendLine();
        sb.AppendLine("Commands:");
        var width = commands.Count == 0 ? 0 : commands.Max(c => c.Path.Length);
        foreach (var c in commands)
        {
            sb.AppendLine($"  {c.Path.PadRight(width)}  {c.Summary}");
        }

        sb.AppendLine();
        sb.AppendLine("Global options:");
        sb.AppendLine("  --home <dir>   workspace folder (default: $INTERVIEWER_HOME, else ./me)");
        sb.AppendLine("  --version      print the version");
        sb.AppendLine("  -h, --help     show help (also per command)");
        sb.AppendLine();
        sb.AppendLine(Epilogue);
        return sb.ToString();
    }

    public static string CommandHelp(CommandSpec command)
    {
        var sb = new StringBuilder();
        sb.AppendLine(command.Summary);
        sb.AppendLine();
        sb.AppendLine($"Usage: {command.Usage}");
        if (command.Options.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Options:");
            foreach (var o in command.Options)
            {
                var left = o.IsFlag ? $"--{o.Name}" : $"--{o.Name} <{o.ValueName}>";
                sb.AppendLine($"  {left.PadRight(28)}{o.Description}{(o.Required ? " (required)" : string.Empty)}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("Global: --home <dir>, -h|--help, --version");
        sb.AppendLine(Epilogue);
        return sb.ToString();
    }

    private static UsageException Fail(CommandSpec command, string message) =>
        new($"{message}\nUsage: {command.Usage}");
}
