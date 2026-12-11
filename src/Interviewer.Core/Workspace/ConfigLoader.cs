using System.Text.Json;
using Interviewer.Core.Json;

namespace Interviewer.Core.Workspace;

public static class ConfigLoader
{
    public static readonly IReadOnlyList<string> Languages = ["en", "pt-BR"];

    public static AppConfig Load(WorkspacePaths paths)
    {
        if (!File.Exists(paths.ConfigFile))
        {
            throw new InterviewerException(
                $"config not found: {paths.ConfigFile}. Run `interviewer init` first.");
        }

        return Parse(File.ReadAllText(paths.ConfigFile), paths.ConfigFile);
    }

    public static AppConfig Parse(string json, string source)
    {
        AppConfig? config;
        try
        {
            config = JsonDefaults.Deserialize<AppConfig>(json);
        }
        catch (JsonException ex)
        {
            throw new InterviewerException(
                $"{source}: invalid config at {ex.Path ?? "$"}: {ex.Message} (unknown fields and wrong types are not allowed; see `interviewer schema config`)");
        }

        if (config is null)
        {
            throw new InterviewerException($"{source}: config must be a JSON object");
        }

        var issues = Validate(config);
        if (issues.Count > 0)
        {
            throw new InterviewerException(
                $"{source}: invalid config:{Environment.NewLine}  - {string.Join(Environment.NewLine + "  - ", issues)}");
        }

        return config;
    }

    /// <summary>Applies the 5.1 rules; returns one message per violation.</summary>
    public static IReadOnlyList<string> Validate(AppConfig config)
    {
        var issues = new List<string>();
        if (config.SchemaVersion != 1)
        {
            issues.Add($"schemaVersion must be 1 (got {config.SchemaVersion})");
        }

        if (!Languages.Contains(config.Language))
        {
            issues.Add($"language must be one of {string.Join(", ", Languages)} (got '{config.Language}')");
        }

        if (config.Budget is null)
        {
            issues.Add("budget must be an object");
        }
        else
        {
            var b = config.Budget;
            if (b.TotalMinutes is < 10 or > 120)
            {
                issues.Add($"budget.totalMinutes must be 10-120 (got {b.TotalMinutes})");
            }

            if (b.FeedbackReserveMinutes < 0 || b.FeedbackReserveMinutes > b.TotalMinutes / 2)
            {
                issues.Add($"budget.feedbackReserveMinutes must be 0-{b.TotalMinutes / 2} (totalMinutes / 2) (got {b.FeedbackReserveMinutes})");
            }

            if (b.MinQuestions < 1 || b.MinQuestions > b.MaxQuestions || b.MaxQuestions > 60)
            {
                issues.Add($"budget needs 1 <= minQuestions <= maxQuestions <= 60 (got min {b.MinQuestions}, max {b.MaxQuestions})");
            }

            if (b.DefaultSecondsPerQuestion is < 15 or > 300)
            {
                issues.Add($"budget.defaultSecondsPerQuestion must be 15-300 (got {b.DefaultSecondsPerQuestion})");
            }
        }

        if (config.ScoreWeights is null)
        {
            issues.Add("scoreWeights must be an object");
        }
        else
        {
            var w = config.ScoreWeights;
            if (w.Pitch < 0 || w.Interview < 0)
            {
                issues.Add($"scoreWeights.pitch and scoreWeights.interview must be integers >= 0 (got {w.Pitch}, {w.Interview})");
            }
            else if (w.Pitch + w.Interview != 100)
            {
                issues.Add($"scoreWeights.pitch + scoreWeights.interview must equal 100 (got {w.Pitch + w.Interview})");
            }
        }

        if (config.Voice is null)
        {
            issues.Add("voice must be an object");
        }

        return issues;
    }
}
