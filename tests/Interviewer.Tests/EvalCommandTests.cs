using System.Text.Json;
using System.Text.Json.Nodes;
using Interviewer.Core;
using Interviewer.Core.Sessions;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public sealed class EvalCommandTests : IDisposable
{
    private readonly SessionKit _kit = new(minQuestions: 2, maxQuestions: 4);

    public void Dispose() => _kit.Dispose();

    private CliResult Run(string? stdin, params string[] args) => CliRunner.Run(_kit.Ws.Home, _kit.Clock, stdin, args);

    private static JsonElement Json(string text)
    {
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    // ---------- rubric show / schema ----------

    [Fact]
    public void Rubric_show_prints_both_phases_with_names_in_config_language()
    {
        var r = Run(null, "rubric", "show");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Contains("Pitch (rubric v1; each criterion scored 0-10; weights sum to 100)", r.Out, StringComparison.Ordinal);
        Assert.Contains("Interview (rubric v1", r.Out, StringComparison.Ordinal);
        Assert.Contains("  structure  Structure and clarity  weight 10", r.Out, StringComparison.Ordinal);
        Assert.Contains("     0: Rambling, no order", r.Out, StringComparison.Ordinal);
        Assert.Contains("    10: Clear arc", r.Out, StringComparison.Ordinal);

        var config = File.ReadAllText(_kit.Ws.Paths.ConfigFile).Replace("\"en\"", "\"pt-BR\"", StringComparison.Ordinal);
        File.WriteAllText(_kit.Ws.Paths.ConfigFile, config);
        Assert.Contains("  structure  Estrutura e clareza  weight 10", Run(null, "rubric", "show").Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Rubric_show_json_is_the_rubric_or_one_phase()
    {
        var all = Json(Run(null, "rubric", "show", "--json").Out);
        Assert.Equal("1", all.GetProperty("version").GetString());
        Assert.Equal(7, all.GetProperty("pitch").GetProperty("criteria").GetArrayLength());
        Assert.Equal("Correção técnica", all.GetProperty("interview").GetProperty("criteria")[0].GetProperty("name").GetProperty("pt-BR").GetString());

        var r = Run(null, "rubric", "show", "--phase", "interview", "--json");
        Assert.Equal(ExitCodes.Ok, r.Exit);
        var phase = Json(r.Out);
        Assert.Equal("technical_correctness", phase.GetProperty("criteria")[0].GetProperty("id").GetString());
        Assert.Equal(25, phase.GetProperty("criteria")[0].GetProperty("weight").GetInt32());
        Assert.DoesNotContain("\\u00", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Rubric_show_works_without_a_workspace()
    {
        using var ws = new TempWorkspace(init: false);

        var r = CliRunner.Run(ws, "rubric", "show", "--phase", "pitch");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Contains("Structure and clarity", r.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("Interview (", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Rubric_show_with_bad_phase_is_usage()
    {
        Assert.Equal(ExitCodes.Usage, Run(null, "rubric", "show", "--phase", "feedback").Exit);
    }

    [Theory]
    [InlineData("evaluation", "ai-interviewer phase evaluation")]
    [InlineData("plan", "ai-interviewer interview plan")]
    [InlineData("config", "ai-interviewer config")]
    public void Schema_prints_the_embedded_schema(string name, string title)
    {
        var r = Run(null, "schema", name);

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Equal(title, Json(r.Out).GetProperty("title").GetString());
        Assert.EndsWith("\n", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Schema_with_unknown_name_is_usage()
    {
        var r = Run(null, "schema", "rubric");

        Assert.Equal(ExitCodes.Usage, r.Exit);
        Assert.Contains("valid names: evaluation, plan, config", r.Err, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Usage, Run(null, "schema").Exit);
    }

    [Fact]
    public void Plan_rejection_points_to_schema_plan()
    {
        var s = _kit.JdSet();

        var r = Run("{ \"schemaVersion\": 1, \"topics\": [] }", "plan", "set", s.Id, "-");

        Assert.Equal(ExitCodes.Blocked, r.Exit);
        Assert.Contains("`interviewer schema plan`", r.Err, StringComparison.Ordinal);
    }

    // ---------- doctor ----------

    [Fact]
    public void Doctor_passes_on_a_fresh_workspace_with_a_cv()
    {
        var r = Run(null, "doctor");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Contains("ok  rubric v1 valid (pitch 7 criteria, interview 7 criteria, weights sum to 100)", r.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("fix ", r.Out, StringComparison.Ordinal);
        Assert.True(Json(Run(null, "doctor", "--json").Out).GetProperty("ok").GetBoolean());
    }

    // ---------- eval submit ----------

    private string WriteDraft(string id, JsonNode json, string phase = "pitch")
    {
        var path = _kit.Store.FilePath(id, $"evaluation.{phase}.draft.json");
        File.WriteAllText(path, json.ToJsonString());
        return path;
    }

    [Fact]
    public void Eval_submit_dry_run_prints_score_and_saves_nothing()
    {
        var s = _kit.PitchAnswered();
        var draft = WriteDraft(s.Id, EvalFixtures.Pitch(s.Id, 7, 6, 8, 5, 7, 4, 9));
        var before = _kit.Snapshot();

        var r = Run(null, "eval", "submit", s.Id, draft, "--phase", "pitch", "--dry-run");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Contains("Pitch: 67/100", r.Out, StringComparison.Ordinal);
        Assert.Contains("  seniority               8/10 ×  20 =  16.0 pts", r.Out, StringComparison.Ordinal);
        Assert.Contains("  confidence              5/10 ×  15 =   7.5 pts", r.Out, StringComparison.Ordinal);
        Assert.Contains("dry run: nothing saved", r.Out, StringComparison.Ordinal);
        Assert.Equal(before, _kit.Snapshot());
    }

    [Fact]
    public void Eval_submit_saves_and_moves_to_awaiting_jd()
    {
        var s = _kit.PitchAnswered();
        var draft = WriteDraft(s.Id, EvalFixtures.Pitch(s.Id));

        var r = Run(null, "eval", "submit", s.Id, draft, "--phase", "pitch");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Contains("Pitch: 70/100", r.Out, StringComparison.Ordinal);
        Assert.Contains("evaluation.pitch.json", r.Out, StringComparison.Ordinal);
        Assert.Contains("Session phase: awaiting_jd", r.Out, StringComparison.Ordinal);
        Assert.Contains($"session jd {s.Id}", r.Out, StringComparison.Ordinal);
        Assert.Equal(SessionPhase.AwaitingJd, _kit.Service.Get(s.Id).Phase);
        Assert.Equal(string.Empty, r.Err);
    }

    [Fact]
    public void Eval_submit_reads_stdin()
    {
        var s = _kit.PitchAnswered();

        var r = Run(EvalFixtures.Pitch(s.Id).ToJsonString(), "eval", "submit", s.Id, "-", "--phase", "pitch");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        Assert.Equal(70, _kit.Service.Get(s.Id).Scores.Pitch);
    }

    [Fact]
    public void Eval_submit_with_issues_exits_4_listing_each_on_stderr()
    {
        var s = _kit.PitchAnswered();
        var json = EvalFixtures.Pitch(s.Id);
        json["total"] = 99;
        json["criteria"]![0]!["score"] = 11;
        var draft = WriteDraft(s.Id, json);
        var before = _kit.Snapshot();

        var r = Run(null, "eval", "submit", s.Id, draft, "--phase", "pitch");

        Assert.Equal(ExitCodes.Blocked, r.Exit);
        Assert.Contains("error: evaluation rejected: 2 issue(s)", r.Err, StringComparison.Ordinal);
        Assert.Contains("  total: unknown property", r.Err, StringComparison.Ordinal);
        Assert.Contains("  criteria[0].score: out of range", r.Err, StringComparison.Ordinal);
        Assert.Equal(before, _kit.Snapshot());
    }

    [Fact]
    public void Eval_submit_json_success_shape()
    {
        var s = EvalFixtures.InterviewAnswered(_kit, evaluatePitch: true);
        var draft = WriteDraft(s.Id, EvalFixtures.Interview(s.Id), "interview");

        var r = Run(null, "eval", "submit", s.Id, draft, "--phase", "interview", "--json");

        Assert.Equal(ExitCodes.Ok, r.Exit);
        var root = Json(r.Out);
        Assert.Equal(s.Id, root.GetProperty("sessionId").GetString());
        Assert.Equal("interview", root.GetProperty("phase").GetString());
        Assert.True(root.GetProperty("ok").GetBoolean());
        Assert.False(root.GetProperty("dryRun").GetBoolean());
        Assert.Equal(60, root.GetProperty("total").GetInt32());
        Assert.Equal(7, root.GetProperty("criteria").GetArrayLength());
        Assert.Equal("technical_correctness", root.GetProperty("criteria")[0].GetProperty("id").GetString());
        Assert.Equal(15m, root.GetProperty("criteria")[0].GetProperty("points").GetDecimal());
        Assert.Equal(0, root.GetProperty("issues").GetArrayLength());
        Assert.Equal(62, root.GetProperty("scores").GetProperty("combined").GetInt32()); // 14 + 48
        Assert.Equal("done", root.GetProperty("sessionPhase").GetString());
        Assert.Equal(SessionPhase.Done, _kit.Service.Get(s.Id).Phase);
    }

    [Fact]
    public void Eval_submit_json_failure_shape_exits_4()
    {
        var s = _kit.PitchAnswered();
        var json = EvalFixtures.Pitch(s.Id);
        json["criteria"]![0]!["evidence"]![0]!["quote"] = "short one";

        var r = Run(json.ToJsonString(), "eval", "submit", s.Id, "-", "--phase", "pitch", "--json", "--dry-run");

        Assert.Equal(ExitCodes.Blocked, r.Exit);
        var root = Json(r.Out);
        Assert.False(root.GetProperty("ok").GetBoolean());
        Assert.True(root.GetProperty("dryRun").GetBoolean());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("total").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("scores").ValueKind);
        var issue = Assert.Single(root.GetProperty("issues").EnumerateArray());
        Assert.Equal("criteria[0].evidence[0].quote", issue.GetProperty("path").GetString());
        Assert.StartsWith("too short", issue.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Eval_submit_guard_exits_4_with_files_unchanged()
    {
        var s = EvalFixtures.InterviewAnswered(_kit);
        _kit.AskQ(s.Id, "sql");
        var draft = WriteDraft(s.Id, EvalFixtures.Interview(s.Id), "interview");
        var before = _kit.Snapshot();

        var r = Run(null, "eval", "submit", s.Id, draft, "--phase", "interview");

        Assert.Equal(ExitCodes.Blocked, r.Exit);
        Assert.Contains("error: turn q4 is still open", r.Err, StringComparison.Ordinal);
        Assert.Equal(before, _kit.Snapshot());
    }

    [Fact]
    public void Eval_submit_already_evaluated_exits_4_and_force_replaces()
    {
        var s = _kit.PitchAnswered();
        var draft = WriteDraft(s.Id, EvalFixtures.Pitch(s.Id));
        Assert.Equal(ExitCodes.Ok, Run(null, "eval", "submit", s.Id, draft, "--phase", "pitch").Exit);

        var again = Run(null, "eval", "submit", s.Id, draft, "--phase", "pitch");
        Assert.Equal(ExitCodes.Blocked, again.Exit);
        Assert.Contains("already evaluated; use --force to replace", again.Err, StringComparison.Ordinal);

        Assert.Equal(ExitCodes.Ok, Run(null, "eval", "submit", s.Id, draft, "--phase", "pitch", "--force").Exit);
    }

    [Theory]
    [InlineData("eval", "submit", "20261209-1430", "x.json")]
    [InlineData("eval", "submit", "20261209-1430", "x.json", "--phase", "feedback")]
    [InlineData("eval", "submit", "../etc", "x.json", "--phase", "pitch")]
    public void Eval_submit_usage_errors_exit_2(params string[] args)
    {
        Assert.Equal(ExitCodes.Usage, Run(null, args).Exit);
    }

    [Fact]
    public void Eval_submit_missing_file_or_session_exits_1()
    {
        var s = _kit.PitchAnswered();

        Assert.Equal(ExitCodes.Error, Run(null, "eval", "submit", s.Id, "missing-draft.json", "--phase", "pitch").Exit);
        Assert.Equal(ExitCodes.Error, Run("{}", "eval", "submit", "20201209-1430", "-", "--phase", "pitch").Exit);
    }
}
