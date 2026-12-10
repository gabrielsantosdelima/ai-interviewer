using Interviewer.Core;
using Interviewer.Core.Json;
using Interviewer.Core.Workspace;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public class WorkspaceTests
{
    private static readonly string Cwd = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cwd-test"));

    private static string? NoEnv(string _) => null;

    [Fact]
    public void ResolveHome_prefers_option_then_env_then_cwd_me()
    {
        var optionHome = Path.Combine(Cwd, "opt");
        var envHome = Path.Combine(Cwd, "env");
        string? Env(string n) => n == "INTERVIEWER_HOME" ? envHome : null;

        Assert.Equal(optionHome, WorkspaceLocator.ResolveHome(optionHome, Env, Cwd));
        Assert.Equal(envHome, WorkspaceLocator.ResolveHome(null, Env, Cwd));
        Assert.Equal(Path.Combine(Cwd, "me"), WorkspaceLocator.ResolveHome(null, NoEnv, Cwd));
    }

    [Fact]
    public void ResolveHome_makes_relative_paths_absolute_and_normalized() =>
        Assert.Equal(Path.Combine(Cwd, "x"), WorkspaceLocator.ResolveHome("sub/../x/", NoEnv, Cwd));

    [Fact]
    public void Init_creates_scaffold_and_folders()
    {
        using var ws = new TempWorkspace();
        Assert.True(File.Exists(ws.Paths.ConfigFile));
        Assert.True(File.Exists(ws.Paths.ReadmeFile));
        Assert.True(Directory.Exists(ws.Paths.CvDir));
        Assert.True(Directory.Exists(ws.Paths.SessionsDir));
        Assert.True(Directory.Exists(ws.Paths.TmpDir));
        Assert.StartsWith("Private by default", File.ReadAllText(ws.Paths.ReadmeFile), StringComparison.Ordinal);
        Assert.Equal(new AppConfig(), ConfigLoader.Load(ws.Paths));
    }

    [Fact]
    public void Init_twice_throws_exit_1_unless_forced()
    {
        using var ws = new TempWorkspace();
        File.WriteAllText(ws.Paths.ConfigFile, "{ \"language\": \"pt-BR\" }");

        var ex = Assert.Throws<InterviewerException>(() => WorkspaceInitializer.Init(ws.Paths, force: false));
        Assert.Equal(ExitCodes.Error, ex.ExitCode);
        Assert.Contains("--force", ex.Message, StringComparison.Ordinal);
        Assert.Contains("pt-BR", File.ReadAllText(ws.Paths.ConfigFile), StringComparison.Ordinal);

        WorkspaceInitializer.Init(ws.Paths, force: true);
        Assert.Equal("en", ConfigLoader.Load(ws.Paths).Language);
    }

    [Fact]
    public void AtomicFile_writes_utf8_without_bom_and_leaves_no_tmp()
    {
        using var ws = new TempWorkspace();
        var path = Path.Combine(ws.Home, "nested", "a.txt");
        AtomicFile.WriteAllText(path, "ação");
        AtomicFile.WriteAllText(path, "ação 2");

        var bytes = File.ReadAllBytes(path);
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal("ação 2", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void SessionDir_validates_id()
    {
        var paths = new WorkspacePaths(Path.Combine(Cwd, "me"));
        Assert.EndsWith("20261209-1430-acme", paths.SessionDir("20261209-1430-acme"), StringComparison.Ordinal);
        Assert.Throws<UsageException>(() => paths.SessionDir("../evil"));
        Assert.Throws<UsageException>(() => paths.SessionDir("20261209-1430-acme\n"));
        Assert.Throws<UsageException>(() => paths.SessionDir("2026-12-09"));
    }

    [Fact]
    public void ConfigLoader_empty_object_gives_defaults() =>
        Assert.Equal(new AppConfig(), ConfigLoader.Parse("{}", "config.json"));

    [Fact]
    public void ConfigLoader_partial_budget_keeps_other_defaults()
    {
        var c = ConfigLoader.Parse("""{ "budget": { "minQuestions": 3, "maxQuestions": 5 } }""", "config.json");
        Assert.Equal(3, c.Budget.MinQuestions);
        Assert.Equal(5, c.Budget.MaxQuestions);
        Assert.Equal(30, c.Budget.TotalMinutes);
        Assert.Equal(20, c.ScoreWeights.Pitch);
    }

    [Theory]
    [InlineData("""{ "foo": 1 }""", "foo")]
    [InlineData("""{ "budget": { "bar": 1 } }""", "bar")]
    [InlineData("""{ "scoreWeights": { "total": 100 } }""", "total")]
    [InlineData("""{ "language": 5 }""", "language")]
    [InlineData("""{ "budget": { "totalMinutes": 7.5 } }""", "totalMinutes")]
    [InlineData("not json", "config.json")]
    public void ConfigLoader_rejects_unknown_fields_wrong_types_and_bad_json(string json, string mention)
    {
        var ex = Assert.Throws<InterviewerException>(() => ConfigLoader.Parse(json, "config.json"));
        Assert.Equal(ExitCodes.Error, ex.ExitCode);
        Assert.Contains(mention, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "schemaVersion": 2 }""", "schemaVersion")]
    [InlineData("""{ "language": "fr" }""", "language")]
    [InlineData("""{ "budget": { "totalMinutes": 9 } }""", "totalMinutes")]
    [InlineData("""{ "budget": { "totalMinutes": 121 } }""", "totalMinutes")]
    [InlineData("""{ "budget": { "totalMinutes": 30, "feedbackReserveMinutes": 16 } }""", "feedbackReserveMinutes")]
    [InlineData("""{ "budget": { "feedbackReserveMinutes": -1 } }""", "feedbackReserveMinutes")]
    [InlineData("""{ "budget": { "minQuestions": 0 } }""", "minQuestions")]
    [InlineData("""{ "budget": { "minQuestions": 31 } }""", "minQuestions")]
    [InlineData("""{ "budget": { "minQuestions": 20, "maxQuestions": 61 } }""", "maxQuestions")]
    [InlineData("""{ "budget": { "defaultSecondsPerQuestion": 14 } }""", "defaultSecondsPerQuestion")]
    [InlineData("""{ "budget": { "defaultSecondsPerQuestion": 301 } }""", "defaultSecondsPerQuestion")]
    [InlineData("""{ "scoreWeights": { "pitch": 30, "interview": 80 } }""", "equal 100")]
    [InlineData("""{ "scoreWeights": { "pitch": 99, "interview": 0 } }""", "equal 100")]
    [InlineData("""{ "scoreWeights": { "pitch": -10, "interview": 110 } }""", ">= 0")]
    [InlineData("""{ "budget": null }""", "budget")]
    public void ConfigLoader_rejects_values_out_of_range(string json, string mention)
    {
        var ex = Assert.Throws<InterviewerException>(() => ConfigLoader.Parse(json, "config.json"));
        Assert.Equal(ExitCodes.Error, ex.ExitCode);
        Assert.Contains(mention, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ConfigLoader_accepts_boundary_values_and_zero_weight()
    {
        var c = ConfigLoader.Parse(
            """{ "language": "pt-BR", "budget": { "totalMinutes": 10, "feedbackReserveMinutes": 5, "minQuestions": 1, "maxQuestions": 1, "defaultSecondsPerQuestion": 15 }, "scoreWeights": { "pitch": 0, "interview": 100 } }""",
            "config.json");
        Assert.Equal("pt-BR", c.Language);
        Assert.Equal(100, c.ScoreWeights.Interview);
    }

    [Fact]
    public void ConfigLoader_collects_all_issues()
    {
        var ex = Assert.Throws<InterviewerException>(() =>
            ConfigLoader.Parse("""{ "language": "fr", "budget": { "totalMinutes": 5 } }""", "config.json"));
        Assert.Contains("language", ex.Message, StringComparison.Ordinal);
        Assert.Contains("totalMinutes", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ConfigLoader_missing_file_points_to_init()
    {
        using var ws = new TempWorkspace(init: false);
        var ex = Assert.Throws<InterviewerException>(() => ConfigLoader.Load(ws.Paths));
        Assert.Contains("init", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EmbeddedResources_lists_scaffold()
    {
        var names = EmbeddedResources.List("scaffold/");
        Assert.Contains("scaffold/config.json", names);
        Assert.Contains("scaffold/README.md", names);
    }

    // ---------- voice config and ConfigWriter ----------

    [Fact]
    public void Config_without_a_voice_section_gets_the_defaults_and_consent_is_off()
    {
        var c = ConfigLoader.Parse("""{ "language": "pt-BR" }""", "config.json");

        Assert.Equal(new VoiceConfig { Enabled = true, SpeakQuestions = true, CloudSpeechConsent = false }, c.Voice);
    }

    [Fact]
    public void Config_voice_section_overrides_only_the_given_fields()
    {
        var c = ConfigLoader.Parse("""{ "voice": { "cloudSpeechConsent": true } }""", "config.json");

        Assert.True(c.Voice.Enabled);
        Assert.True(c.Voice.SpeakQuestions);
        Assert.True(c.Voice.CloudSpeechConsent);
    }

    [Theory]
    [InlineData("""{ "voice": { "enabled": "yes" } }""")]
    [InlineData("""{ "voice": { "other": true } }""")]
    [InlineData("""{ "voice": true }""")]
    [InlineData("""{ "voice": null }""")]
    public void Config_voice_section_rejects_wrong_types_unknown_fields_and_null(string json)
    {
        Assert.Throws<InterviewerException>(() => ConfigLoader.Parse(json, "config.json"));
    }

    [Fact]
    public void The_scaffold_config_has_the_voice_section_with_consent_off()
    {
        var c = ConfigLoader.Parse(EmbeddedResources.ReadText("scaffold/config.json"), "config.json");

        Assert.Equal(new VoiceConfig(), c.Voice);
        Assert.False(c.Voice.CloudSpeechConsent);
    }

    [Fact]
    public void ConfigWriter_saves_a_valid_config_atomically_and_it_loads_back()
    {
        using var ws = new TempWorkspace();
        var config = ConfigLoader.Load(ws.Paths);
        config.Voice.CloudSpeechConsent = true;
        config.Budget.MinQuestions = 3;
        config.Budget.MaxQuestions = 5;

        ConfigWriter.Save(ws.Paths, config);

        Assert.Equal(config, ConfigLoader.Load(ws.Paths));
        Assert.Empty(Directory.EnumerateFiles(ws.Home, "*.tmp"));
    }

    [Fact]
    public void ConfigWriter_rejects_an_invalid_config_with_path_issues_and_leaves_the_file_alone()
    {
        using var ws = new TempWorkspace();
        var before = File.ReadAllText(ws.Paths.ConfigFile);
        var config = new AppConfig { Language = "fr" };
        config.Budget.TotalMinutes = 5;
        config.ScoreWeights.Pitch = 50;

        var ex = Assert.Throws<BlockedException>(() => ConfigWriter.Save(ws.Paths, config));

        Assert.Contains(ex.Details, d => d.StartsWith("language: must be one of", StringComparison.Ordinal));
        Assert.Contains(ex.Details, d => d.StartsWith("budget.totalMinutes: must be 10-120", StringComparison.Ordinal));
        Assert.Contains(ex.Details, d => d.StartsWith("scoreWeights.pitch: ", StringComparison.Ordinal));
        Assert.Equal(before, File.ReadAllText(ws.Paths.ConfigFile));
    }

    [Fact]
    public void ConfigWriter_rejects_a_null_voice_section()
    {
        using var ws = new TempWorkspace();
        var config = new AppConfig { Voice = null! };

        var ex = Assert.Throws<BlockedException>(() => ConfigWriter.Save(ws.Paths, config));

        Assert.Contains("voice: must be an object", ex.Details);
    }

    [Fact]
    public void DoctorChecks_cover_runtime_workspace_config_cv_rubric_and_sessions()
    {
        using var ws = new TempWorkspace();

        var checks = DoctorChecks.All(ws.Paths);

        Assert.Equal(["dotnet", "workspace", "config", "cv", "rubric", "sessions"], checks.Select(c => c.Name));
        Assert.False(checks.Single(c => c.Name == "cv").Ok);
        Assert.All(checks.Where(c => c.Name != "cv"), c => Assert.True(c.Ok, c.Message));
    }
}
