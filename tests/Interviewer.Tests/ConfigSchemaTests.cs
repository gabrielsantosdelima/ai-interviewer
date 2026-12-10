using System.Text.Json;
using Interviewer.Core.Workspace;
using Xunit;

namespace Interviewer.Tests;

/// <summary>schemas/config.schema.json must agree with AppConfig and the ConfigLoader rules (spec 5.1).</summary>
public class ConfigSchemaTests
{
    private static JsonElement Schema()
    {
        using var doc = JsonDocument.Parse(EmbeddedResources.ReadText("schemas/config.schema.json"));
        return doc.RootElement.Clone();
    }

    private static string Camel(string name) => JsonNamingPolicy.CamelCase.ConvertName(name);

    private static IEnumerable<string> PropertyNames(Type type) => type.GetProperties().Select(p => Camel(p.Name));

    private static IEnumerable<string> Names(JsonElement properties) => properties.EnumerateObject().Select(p => p.Name);

    private static bool Valid(Action<AppConfig> change)
    {
        var config = new AppConfig();
        change(config);
        return ConfigLoader.Validate(config).Count == 0;
    }

    [Fact]
    public void Properties_match_the_config_records()
    {
        var root = Schema();
        var props = root.GetProperty("properties");

        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(PropertyNames(typeof(AppConfig)).Order(), Names(props).Order());
        Assert.Equal(PropertyNames(typeof(BudgetConfig)).Order(), Names(props.GetProperty("budget").GetProperty("properties")).Order());
        Assert.Equal(PropertyNames(typeof(ScoreWeights)).Order(), Names(props.GetProperty("scoreWeights").GetProperty("properties")).Order());
        Assert.False(props.GetProperty("budget").GetProperty("additionalProperties").GetBoolean());
        Assert.False(props.GetProperty("scoreWeights").GetProperty("additionalProperties").GetBoolean());
        Assert.False(root.TryGetProperty("required", out _), "every field is optional: a missing field falls back to its default");
    }

    [Fact]
    public void Languages_and_defaults_match_the_loader()
    {
        var props = Schema().GetProperty("properties");
        var budget = props.GetProperty("budget").GetProperty("properties");
        var weights = props.GetProperty("scoreWeights").GetProperty("properties");
        var defaults = new AppConfig();

        Assert.Equal(ConfigLoader.Languages, props.GetProperty("language").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(defaults.Language, props.GetProperty("language").GetProperty("default").GetString());
        Assert.Equal(defaults.SchemaVersion, props.GetProperty("schemaVersion").GetProperty("const").GetInt32());
        Assert.Equal(defaults.Budget.TotalMinutes, budget.GetProperty("totalMinutes").GetProperty("default").GetInt32());
        Assert.Equal(defaults.Budget.FeedbackReserveMinutes, budget.GetProperty("feedbackReserveMinutes").GetProperty("default").GetInt32());
        Assert.Equal(defaults.Budget.MinQuestions, budget.GetProperty("minQuestions").GetProperty("default").GetInt32());
        Assert.Equal(defaults.Budget.MaxQuestions, budget.GetProperty("maxQuestions").GetProperty("default").GetInt32());
        Assert.Equal(defaults.Budget.DefaultSecondsPerQuestion, budget.GetProperty("defaultSecondsPerQuestion").GetProperty("default").GetInt32());
        Assert.Equal(defaults.ScoreWeights.Pitch, weights.GetProperty("pitch").GetProperty("default").GetInt32());
        Assert.Equal(defaults.ScoreWeights.Interview, weights.GetProperty("interview").GetProperty("default").GetInt32());
    }

    [Fact]
    public void Numeric_ranges_are_exactly_what_the_loader_accepts()
    {
        var budget = Schema().GetProperty("properties").GetProperty("budget").GetProperty("properties");
        (string Name, Action<AppConfig, int> Set, Action<AppConfig> AtMin, Action<AppConfig> AtMax)[] fields =
        [
            ("totalMinutes", (c, v) => c.Budget.TotalMinutes = v, _ => { }, _ => { }),
            ("feedbackReserveMinutes", (c, v) => c.Budget.FeedbackReserveMinutes = v, _ => { }, c => c.Budget.TotalMinutes = 120),
            ("minQuestions", (c, v) => c.Budget.MinQuestions = v, _ => { }, c => c.Budget.MaxQuestions = 60),
            ("maxQuestions", (c, v) => c.Budget.MaxQuestions = v, c => c.Budget.MinQuestions = 1, _ => { }),
            ("defaultSecondsPerQuestion", (c, v) => c.Budget.DefaultSecondsPerQuestion = v, _ => { }, _ => { }),
        ];

        foreach (var (name, set, atMin, atMax) in fields)
        {
            var spec = budget.GetProperty(name);
            Assert.Equal("integer", spec.GetProperty("type").GetString());
            var min = spec.GetProperty("minimum").GetInt32();
            var max = spec.GetProperty("maximum").GetInt32();

            Assert.True(Valid(c => { atMin(c); set(c, min); }), $"{name} = {min} should be valid");
            Assert.True(Valid(c => { atMax(c); set(c, max); }), $"{name} = {max} should be valid");
            Assert.False(Valid(c => { atMin(c); set(c, min - 1); }), $"{name} = {min - 1} should be invalid");
            Assert.False(Valid(c => { atMax(c); set(c, max + 1); }), $"{name} = {max + 1} should be invalid");
        }
    }

    [Fact]
    public void Score_weights_range_matches_the_loader()
    {
        var weights = Schema().GetProperty("properties").GetProperty("scoreWeights").GetProperty("properties");
        foreach (var name in new[] { "pitch", "interview" })
        {
            Assert.Equal(0, weights.GetProperty(name).GetProperty("minimum").GetInt32());
            Assert.Equal(100, weights.GetProperty(name).GetProperty("maximum").GetInt32());
            Assert.Equal("integer", weights.GetProperty(name).GetProperty("type").GetString());
        }

        Assert.True(Valid(c => { c.ScoreWeights.Pitch = 0; c.ScoreWeights.Interview = 100; }));
        Assert.True(Valid(c => { c.ScoreWeights.Pitch = 100; c.ScoreWeights.Interview = 0; }));
        Assert.False(Valid(c => { c.ScoreWeights.Pitch = -1; c.ScoreWeights.Interview = 101; }));
        Assert.False(Valid(c => { c.ScoreWeights.Pitch = 101; c.ScoreWeights.Interview = -1; }));
    }

    [Fact]
    public void The_scaffold_config_is_valid_and_lists_only_schema_properties()
    {
        var json = EmbeddedResources.ReadText("scaffold/config.json");
        using var doc = JsonDocument.Parse(json);

        Assert.Equal(Names(Schema().GetProperty("properties")).Order(), Names(doc.RootElement).Order());
        Assert.Equal(new AppConfig(), ConfigLoader.Parse(json, "scaffold/config.json"));
    }

    [Fact]
    public void Voice_section_matches_the_record_and_the_defaults()
    {
        var voice = Schema().GetProperty("properties").GetProperty("voice");
        var props = voice.GetProperty("properties");
        var defaults = new VoiceConfig();

        Assert.False(voice.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(PropertyNames(typeof(VoiceConfig)).Order(), Names(props).Order());
        Assert.Equal(defaults.Enabled, props.GetProperty("enabled").GetProperty("default").GetBoolean());
        Assert.Equal(defaults.SpeakQuestions, props.GetProperty("speakQuestions").GetProperty("default").GetBoolean());
        Assert.Equal(defaults.CloudSpeechConsent, props.GetProperty("cloudSpeechConsent").GetProperty("default").GetBoolean());
        Assert.All(props.EnumerateObject(), p => Assert.Equal("boolean", p.Value.GetProperty("type").GetString()));
        Assert.False(voice.TryGetProperty("required", out _), "voice is optional and so is every field in it");
    }
}
