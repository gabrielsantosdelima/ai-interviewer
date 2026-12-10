using System.Text.Json.Nodes;
using Interviewer.Core;
using Interviewer.Core.Rubric;
using Interviewer.Core.Workspace;
using Xunit;

namespace Interviewer.Tests;

public class RubricTests
{
    private static JsonObject EmbeddedJson() =>
        JsonNode.Parse(EmbeddedResources.ReadText(RubricLoader.EmbeddedName))!.AsObject();

    private static IReadOnlyList<string> Issues(JsonObject json) =>
        [.. RubricLoader.Validate(RubricLoader.Parse(json.ToJsonString(), "test")).Select(i => i.ToString())];

    private static JsonObject PitchCriterion(JsonObject json, int index) =>
        json["pitch"]!["criteria"]![index]!.AsObject();

    [Fact]
    public void Embedded_rubric_loads_and_validates()
    {
        var rubric = RubricLoader.LoadEmbedded();

        Assert.Empty(RubricLoader.Validate(rubric));
        Assert.Equal("1", rubric.Version);
        Assert.Equal(0, rubric.Scale.Min);
        Assert.Equal(10, rubric.Scale.Max);
        Assert.Equal(100, rubric.Pitch.Criteria.Sum(c => c.Weight));
        Assert.Equal(100, rubric.Interview.Criteria.Sum(c => c.Weight));
    }

    [Fact]
    public void Embedded_rubric_has_the_spec_criteria_and_weights()
    {
        var rubric = RubricLoader.LoadEmbedded();

        Assert.Equal(
            ["structure:10", "concision:10", "seniority:20", "confidence:15", "coverage:15", "impact:15", "cv_consistency:15"],
            rubric.Pitch.Criteria.Select(c => $"{c.Id}:{c.Weight}"));
        Assert.Equal(
            ["technical_correctness:25", "depth:20", "problem_solving:15", "trap_handling:10", "communication:10", "seniority_fit:10", "cv_consistency:10"],
            rubric.Interview.Criteria.Select(c => $"{c.Id}:{c.Weight}"));
        Assert.Equal("Estrutura e clareza", rubric.Pitch.Criteria[0].NameIn("pt-BR"));
        Assert.Equal("Structure and clarity", rubric.Pitch.Criteria[0].NameIn("en"));
        Assert.Equal("Structure and clarity", rubric.Pitch.Criteria[0].NameIn("fr"));
        Assert.Equal("Falls for traps, bluffs", rubric.Interview.Criteria[3].Anchors["0"]);
        Assert.All(
            rubric.Pitch.Criteria.Concat(rubric.Interview.Criteria),
            c => Assert.Equal(["0", "5", "10"], c.Anchors.Keys));
    }

    [Fact]
    public void Weights_summing_to_99_are_an_issue()
    {
        var json = EmbeddedJson();
        PitchCriterion(json, 0)["weight"] = 9;

        Assert.Contains("pitch.criteria: weights must sum to exactly 100 (got 99)", Issues(json));
    }

    [Fact]
    public void Zero_weight_is_an_issue()
    {
        var json = EmbeddedJson();
        PitchCriterion(json, 0)["weight"] = 0;
        PitchCriterion(json, 1)["weight"] = 20;

        Assert.Contains(Issues(json), i => i.StartsWith("pitch.criteria[0].weight: must be an integer > 0", StringComparison.Ordinal));
    }

    [Fact]
    public void Duplicate_and_malformed_ids_are_issues()
    {
        var json = EmbeddedJson();
        PitchCriterion(json, 1)["id"] = "structure";
        PitchCriterion(json, 2)["id"] = "Seniority-1";

        var issues = Issues(json);

        Assert.Contains("pitch.criteria[1].id: duplicate id 'structure' (also pitch.criteria[0])", issues);
        Assert.Contains(issues, i => i.StartsWith("pitch.criteria[2].id: 'Seniority-1' is not a valid id", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_anchor_and_missing_name_language_are_issues()
    {
        var json = EmbeddedJson();
        PitchCriterion(json, 0)["anchors"]!.AsObject().Remove("5");
        json["interview"]!["criteria"]![0]!["name"]!.AsObject().Remove("pt-BR");

        var issues = Issues(json);

        Assert.Contains(issues, i => i.StartsWith("pitch.criteria[0].anchors: needs anchor \"5\"", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.StartsWith("interview.criteria[0].name: needs a name in 'pt-BR'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(0, 100)]
    [InlineData(1, 10)]
    public void Scale_other_than_0_to_10_is_an_issue(int min, int max)
    {
        // The total (spec 5.7) divides by 10, so a rubric with another scale would score wrongly.
        var json = EmbeddedJson();
        json["scale"] = new JsonObject { ["min"] = min, ["max"] = max };

        Assert.Contains($"scale: must be 0-10 (got {min}-{max})", Issues(json));
    }

    [Fact]
    public void Several_issues_are_reported_together()
    {
        var json = EmbeddedJson();
        PitchCriterion(json, 0)["weight"] = 9;
        PitchCriterion(json, 1)["id"] = "structure";
        json["interview"]!["criteria"]![0]!["anchors"]!.AsObject().Remove("10");

        Assert.Equal(3, Issues(json).Count);
    }

    [Fact]
    public void Unknown_field_or_bad_json_is_an_error_1()
    {
        var json = EmbeddedJson();
        json["extra"] = true;

        var ex = Assert.Throws<InterviewerException>(() => RubricLoader.Parse(json.ToJsonString(), "r.json"));
        Assert.Equal(ExitCodes.Error, ex.ExitCode);
        Assert.Contains("r.json", ex.Message, StringComparison.Ordinal);
        Assert.Throws<InterviewerException>(() => RubricLoader.Parse("{", "r.json"));
    }

    [Fact]
    public void Rubric_file_in_repo_is_the_embedded_resource()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ai-interviewer.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var onDisk = File.ReadAllText(Path.Combine(dir.FullName, "rubric", "rubric.v1.json"));
        Assert.Equal(onDisk.ReplaceLineEndings("\n"), EmbeddedResources.ReadText(RubricLoader.EmbeddedName).ReplaceLineEndings("\n"));
    }
}
