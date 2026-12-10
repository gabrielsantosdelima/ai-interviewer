using System.Text.Json;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public class PlanValidatorTests
{
    private static string Topic(string id, string source = "jd", int priority = 2, string? name = null) =>
        $"{{ \"id\": \"{id}\", \"name\": \"{name ?? id}\", \"source\": \"{source}\", \"priority\": {priority} }}";

    private static string Plan(params string[] topics) =>
        $"{{ \"schemaVersion\": 1, \"topics\": [{string.Join(",", topics)}] }}";

    private static string Valid() => Plan(Topic("a", priority: 1), Topic("b"), Topic("c", "cv", 3));

    private static IReadOnlyList<string> Issues(string json, int max = 30, bool extras = false, params string[] used) =>
        [.. PlanValidator.Validate(json, max, extras, used).Issues.Select(i => i.ToString())];

    [Fact]
    public void Valid_plan_has_no_issues_and_is_returned()
    {
        var (plan, issues) = PlanValidator.Validate(Valid(), 30, hasExtras: false, []);

        Assert.Empty(issues);
        Assert.NotNull(plan);
        Assert.Equal(["a", "b", "c"], plan.Topics.Select(t => t.Id));
        Assert.Equal(PlanSource.Cv, plan.Topics[2].Source);
        Assert.Equal(3, PlanValidator.RequiredQuestions(plan));
    }

    [Fact]
    public void Fixture_plans_are_valid()
    {
        Assert.Empty(Issues(Fixtures.PlanJson()));
        Assert.Empty(Issues(Fixtures.PlanJson(withExtras: true), extras: true));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    [InlineData(3, 0)]
    public void Required_questions_by_priority(int priority, int expected) =>
        Assert.Equal(expected, PlanValidator.Required(new PlanTopic("x", "x", PlanSource.Jd, priority)));

    [Fact]
    public void Extras_topics_need_at_least_one_question_regardless_of_priority() =>
        Assert.Equal(1, PlanValidator.Required(new PlanTopic("x", "x", PlanSource.Extras, 3)));

    [Fact]
    public void Priority_1_extras_topic_needs_two()
    {
        Assert.Equal(2, PlanValidator.Required(new PlanTopic("x", "x", PlanSource.Extras, 1)));
    }

    [Fact]
    public void Topic_count_must_be_3_to_15()
    {
        Assert.Contains("topics: must have 3-15 topics (got 2)", Issues(Plan(Topic("a"), Topic("b"))));

        var many = Plan([.. Enumerable.Range(1, 16).Select(i => Topic($"t{i}", priority: 3))]);
        Assert.Contains("topics: must have 3-15 topics (got 16)", Issues(many));

        Assert.Empty(Issues(Plan([.. Enumerable.Range(1, 15).Select(i => Topic($"t{i}", priority: 3))])));
        Assert.Empty(Issues(Plan([.. Enumerable.Range(1, 3).Select(i => Topic($"t{i}", priority: 3))])));
    }

    [Fact]
    public void Wrong_topic_count_does_not_hide_cross_field_issues()
    {
        var issues = Issues(Plan(Topic("a", "cv"), Topic("b", "cv")), extras: true, used: "gone");

        Assert.Contains("topics: must have 3-15 topics (got 2)", issues);
        Assert.Contains(issues, i => i.Contains("at least one topic with source 'jd'", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Contains("source 'extras'", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Contains("'gone'", StringComparison.Ordinal));
    }

    [Fact]
    public void Wrong_topic_count_is_reported_once_and_the_plan_is_rejected()
    {
        var (plan, issues) = PlanValidator.Validate(Plan(Topic("a"), Topic("b")), 30, hasExtras: false, []);

        Assert.Null(plan);
        Assert.Single(issues, i => i.Message.Contains("3-15 topics", StringComparison.Ordinal));
    }

    [Fact]
    public void Check_on_a_parsed_plan_reports_count_and_cross_field_issues()
    {
        var plan = new InterviewPlan(1, [new PlanTopic("a", "a", PlanSource.Cv, 2)]);

        var issues = PlanValidator.Check(plan, 30, hasExtras: false, []).Select(i => i.ToString()).ToList();

        Assert.Contains("topics: must have 3-15 topics (got 1)", issues);
        Assert.Contains(issues, i => i.Contains("source 'jd'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Kafka")]
    [InlineData("-kafka")]
    [InlineData("kafka_x")]
    [InlineData("ka fka")]
    [InlineData("")]
    [InlineData("kafka-with-a-very-very-long-identifier-over-forty")]
    public void Invalid_ids_are_rejected(string id)
    {
        var issues = Issues(Plan(Topic(id, priority: 3), Topic("b", priority: 3), Topic("c", priority: 3)));

        Assert.Contains(issues, i => i.StartsWith("topics[0].id:", StringComparison.Ordinal));
    }

    [Fact]
    public void Id_of_40_chars_is_valid() =>
        Assert.Empty(Issues(Plan(Topic(new string('a', 40), priority: 3), Topic("b", priority: 3), Topic("c", priority: 3))));

    [Fact]
    public void Duplicate_ids_are_reported_with_the_first_position()
    {
        var issues = Issues(Plan(Topic("a", priority: 3), Topic("b", priority: 3), Topic("a", priority: 3)));

        Assert.Contains("topics[2].id: duplicate id 'a' (also topics[0])", issues);
    }

    [Fact]
    public void Name_must_be_1_to_80_chars()
    {
        Assert.Contains(Issues(Plan(Topic("a", name: "   ", priority: 3), Topic("b", priority: 3), Topic("c", priority: 3))), i => i.StartsWith("topics[0].name:", StringComparison.Ordinal));
        Assert.Contains(Issues(Plan(Topic("a", name: new string('n', 81), priority: 3), Topic("b", priority: 3), Topic("c", priority: 3))), i => i.StartsWith("topics[0].name:", StringComparison.Ordinal));
        Assert.Empty(Issues(Plan(Topic("a", name: new string('n', 80), priority: 3), Topic("b", priority: 3), Topic("c", priority: 3))));
    }

    [Fact]
    public void Source_must_be_jd_extras_or_cv()
    {
        var issues = Issues(Plan(Topic("a", "web", 3), Topic("b", priority: 3), Topic("c", priority: 3)));

        Assert.Contains("topics[0].source: must be one of jd, extras, cv (got 'web')", issues);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("4")]
    [InlineData("1.5")]
    [InlineData("\"1\"")]
    [InlineData("null")]
    public void Priority_must_be_integer_1_to_3(string value)
    {
        var json = Plan(
            $"{{ \"id\": \"a\", \"name\": \"a\", \"source\": \"jd\", \"priority\": {value} }}",
            Topic("b", priority: 3),
            Topic("c", priority: 3));

        Assert.Contains(Issues(json), i => i.StartsWith("topics[0].priority:", StringComparison.Ordinal));
    }

    [Fact]
    public void Plan_needs_at_least_one_jd_topic()
    {
        var issues = Issues(Plan(Topic("a", "cv", 3), Topic("b", "cv", 3), Topic("c", "cv", 3)));

        Assert.Contains("topics: needs at least one topic with source 'jd'", issues);
    }

    [Fact]
    public void Plan_needs_an_extras_topic_only_when_the_session_has_extras()
    {
        var json = Plan(Topic("a", priority: 3), Topic("b", priority: 3), Topic("c", priority: 3));

        Assert.Empty(Issues(json, extras: false));
        Assert.Contains(Issues(json, extras: true), i => i.Contains("source 'extras'", StringComparison.Ordinal));
        Assert.Empty(Issues(Plan(Topic("a", priority: 3), Topic("b", priority: 3), Topic("c", "extras", 3)), extras: true));
    }

    [Fact]
    public void Sum_of_required_questions_must_not_exceed_max()
    {
        // 2 + 2 + 2 = 6 required.
        var json = Plan(Topic("a", priority: 1), Topic("b", priority: 1), Topic("c", priority: 1));

        Assert.Contains(Issues(json, max: 5), i => i.StartsWith("topics: the topics need at least 6 questions", StringComparison.Ordinal));
        Assert.Empty(Issues(json, max: 6));
    }

    [Fact]
    public void Replacement_must_keep_topics_already_used()
    {
        var json = Plan(Topic("a", priority: 3), Topic("b", priority: 3), Topic("c", priority: 3));

        Assert.Contains("topics: topic 'z' was already used by asked questions and must stay in the plan", Issues(json, used: ["a", "z", "z"]));
        Assert.Empty(Issues(json, used: ["a", "c"]));
    }

    [Fact]
    public void Invalid_json_is_a_single_root_issue()
    {
        var issues = PlanValidator.Validate("{ nope", 30, false, []).Issues;

        Assert.Single(issues);
        Assert.Equal("$", issues[0].Path);
        Assert.Contains("invalid JSON", issues[0].Message, StringComparison.Ordinal);
        Assert.Equal("$", PlanValidator.Validate(string.Empty, 30, false, []).Issues.Single().Path);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"plan\"")]
    [InlineData("null")]
    public void Root_must_be_an_object(string json) =>
        Assert.Equal("$", PlanValidator.Validate(json, 30, false, []).Issues.Single().Path);

    [Fact]
    public void Missing_and_wrong_typed_root_fields_are_reported_together()
    {
        var issues = Issues("{ \"schemaVersion\": 2 }");

        Assert.Contains(issues, i => i.StartsWith("schemaVersion:", StringComparison.Ordinal));
        Assert.Contains("topics: is required (an array of topics)", issues);
        Assert.Contains("topics: must be an array", Issues("{ \"schemaVersion\": 1, \"topics\": {} }"));
        Assert.Contains("schemaVersion: is required (must be 1)", Issues("{ \"topics\": [] }"));
    }

    [Fact]
    public void Unknown_properties_are_rejected_at_every_level()
    {
        var json = "{ \"schemaVersion\": 1, \"extra\": 1, \"topics\": ["
            + "{ \"id\": \"a\", \"name\": \"a\", \"source\": \"jd\", \"priority\": 3, \"weight\": 5 }, "
            + Topic("b", priority: 3) + "," + Topic("c", priority: 3) + "] }";

        var issues = Issues(json);

        Assert.Contains(issues, i => i.StartsWith("extra: unknown property", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.StartsWith("topics[0].weight: unknown property", StringComparison.Ordinal));
    }

    [Fact]
    public void Topic_items_must_be_objects_with_all_fields()
    {
        var issues = Issues("{ \"schemaVersion\": 1, \"topics\": [ 5, { \"id\": 1, \"name\": [] } ] }");

        Assert.Contains("topics[0]: must be an object with id, name, source and priority", issues);
        Assert.Contains("topics[1].id: must be a string", issues);
        Assert.Contains("topics[1].name: must be a string", issues);
        Assert.Contains("topics[1].source: is required", issues);
        Assert.Contains(issues, i => i.StartsWith("topics[1].priority: is required", StringComparison.Ordinal));
    }

    [Fact]
    public void Multiple_problems_are_collected_not_just_the_first()
    {
        var json = Plan(Topic("A", "web", 9), Topic("b", priority: 3));

        Assert.True(Issues(json).Count >= 3);
    }

    [Fact]
    public void Embedded_schema_matches_the_validator_constants()
    {
        using var doc = JsonDocument.Parse(EmbeddedResources.ReadText("schemas/plan.schema.json"));
        var root = doc.RootElement;
        var topics = root.GetProperty("properties").GetProperty("topics");
        var item = topics.GetProperty("items");
        var props = item.GetProperty("properties");

        Assert.Equal("https://json-schema.org/draft/2020-12/schema", root.GetProperty("$schema").GetString());
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        Assert.False(item.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(["schemaVersion", "topics"], root.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["id", "name", "source", "priority"], item.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(PlanValidator.MinTopics, topics.GetProperty("minItems").GetInt32());
        Assert.Equal(PlanValidator.MaxTopics, topics.GetProperty("maxItems").GetInt32());
        Assert.Equal(PlanValidator.Sources, props.GetProperty("source").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(PlanValidator.MinPriority, props.GetProperty("priority").GetProperty("minimum").GetInt32());
        Assert.Equal(PlanValidator.MaxPriority, props.GetProperty("priority").GetProperty("maximum").GetInt32());
        Assert.Equal(PlanValidator.MaxNameChars, props.GetProperty("name").GetProperty("maxLength").GetInt32());
        Assert.Equal(
            Enum.GetValues<PlanSource>().Select(WireNames.Of),
            props.GetProperty("source").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["id", "name", "source", "priority"], props.EnumerateObject().Select(p => p.Name));
    }
}
