using Interviewer.Core;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;

namespace Interviewer.Cli.Commands;

public static class RubricCommands
{
    /// <summary>Schema names accepted by `schema`; each maps to the embedded schemas/&lt;name&gt;.schema.json.</summary>
    public static IReadOnlyList<string> SchemaNames { get; } = ["evaluation", "plan", "config"];

    private static readonly string[] Phases = [.. Enum.GetValues<TurnPhase>().Select(WireNames.Of)];

    public static IEnumerable<CommandSpec> Specs =>
    [
        new CommandSpec(
            "rubric show",
            "Show the scoring rubric: criteria, weights and score anchors (names in the config language).",
            [],
            [new OptionSpec("phase", "only this phase", "pitch|interview", Choices: Phases), new OptionSpec("json", "the rubric as JSON")],
            Show),
        new CommandSpec(
            "schema",
            $"Print an embedded JSON Schema ({string.Join(", ", SchemaNames)}).",
            [new PositionalSpec("name")],
            [],
            Schema),
    ];

    internal static int Show(ParsedArgs a, CliContext c)
    {
        var rubric = RubricLoader.LoadEmbedded();
        TurnPhase[] phases = a.Option("phase") is { } p
            ? [Enum.GetValues<TurnPhase>().First(x => WireNames.Of(x) == p)]
            : Enum.GetValues<TurnPhase>();
        var o = new Output(c);
        if (a.Flag("json"))
        {
            if (phases.Length == 1)
            {
                o.Json(rubric.For(phases[0]));
            }
            else
            {
                o.Json(rubric);
            }

            return ExitCodes.Ok;
        }

        var language = Language(a, c);
        foreach (var phase in phases)
        {
            var criteria = rubric.For(phase).Criteria;
            o.Line($"{(phase == TurnPhase.Pitch ? "Pitch" : "Interview")} (rubric v{rubric.Version}; each criterion scored {rubric.Scale.Min}-{rubric.Scale.Max}; weights sum to {criteria.Sum(x => x.Weight)})");
            foreach (var criterion in criteria)
            {
                o.Line($"  {criterion.Id}  {criterion.NameIn(language)}  weight {criterion.Weight}");
                o.Line($"    {criterion.Description}");
                foreach (var (score, anchor) in criterion.Anchors.OrderBy(x => int.TryParse(x.Key, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue))
                {
                    o.Line($"    {score,2}: {anchor}");
                }
            }

            o.Line();
        }

        return ExitCodes.Ok;
    }

    internal static int Schema(ParsedArgs a, CliContext c)
    {
        var name = a.Positional(0);
        if (!SchemaNames.Contains(name, StringComparer.Ordinal))
        {
            throw new UsageException($"unknown schema '{name}'; valid names: {string.Join(", ", SchemaNames)}");
        }

        var json = EmbeddedResources.TryReadText($"schemas/{name}.schema.json")
            ?? throw new InterviewerException($"schema '{name}' is not embedded in this build (expected schemas/{name}.schema.json)");
        c.Out.Write(json.EndsWith('\n') ? json : json + "\n");
        return ExitCodes.Ok;
    }

    /// <summary>The config language when the workspace has a config (an invalid one is an error); English otherwise.</summary>
    private static string Language(ParsedArgs a, CliContext c)
    {
        var paths = WorkspaceCommands.Paths(a, c);
        return File.Exists(paths.ConfigFile) ? ConfigLoader.Load(paths).Language : "en";
    }
}
