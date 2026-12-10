using System.Text.Json;
using Interviewer.Cli;
using Interviewer.Core;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public partial class CliTests
{
    private static readonly CommandSpec Sample = new(
        "sample run",
        "Sample command for parser tests.",
        [new PositionalSpec("id"), new PositionalSpec("file", Required: false)],
        [
            new OptionSpec("phase", "phase", "pitch|interview", Required: true, Choices: ["pitch", "interview"]),
            new OptionSpec("difficulty", "1-5", "n"),
            new OptionSpec("label", "label", "text"),
            new OptionSpec("skip", "skip"),
        ],
        (_, _) => 0);

    private static readonly CommandSpec Short = new("sample", "Short.", [], [], (_, _) => 0);

    private static readonly CommandSpec[] Specs = [Short, Sample];

    [Fact]
    public void Parser_matches_longest_command_path()
    {
        Assert.Same(Sample, ArgParser.Parse(Specs, ["sample", "run", "id1", "--phase", "pitch"]).Command);
        Assert.Same(Short, ArgParser.Parse(Specs, ["sample"]).Command);
    }

    [Fact]
    public void Parser_accepts_space_and_equals_forms_and_dash_positional()
    {
        var a = ArgParser.Parse(Specs, ["sample", "run", "id1", "-", "--phase=interview", "--label", "acme corp", "--skip"]);
        Assert.Equal(["id1", "-"], a.Positionals);
        Assert.Equal("interview", a.Option("phase"));
        Assert.Equal("acme corp", a.Option("label"));
        Assert.True(a.Flag("skip"));
    }

    [Fact]
    public void Parser_double_dash_ends_options_and_home_works_anywhere()
    {
        var a = ArgParser.Parse(Specs, ["--home", "/x", "sample", "run", "--phase", "pitch", "--", "--weird", "--home"]);
        Assert.Equal("/x", a.Home);
        Assert.Equal(["--weird", "--home"], a.Positionals);
        Assert.Equal("/y", ArgParser.Parse(Specs, ["sample", "--home=/y"]).Home);
    }

    [Theory]
    [InlineData("sample", "run", "id1")]
    [InlineData("sample", "run", "--phase", "pitch")]
    [InlineData("sample", "run", "a", "b", "c", "--phase", "pitch")]
    [InlineData("sample", "run", "a", "--phase", "bogus")]
    [InlineData("sample", "run", "a", "--phase")]
    [InlineData("sample", "run", "a", "--phase", "pitch", "--nope")]
    [InlineData("sample", "run", "a", "--phase", "pitch", "-x")]
    [InlineData("sample", "run", "a", "--phase", "pitch", "--skip=1")]
    [InlineData("nope")]
    [InlineData("--bogus")]
    public void Parser_rejects_bad_input_with_usage_error(params string[] args) =>
        Assert.Throws<UsageException>(() => ArgParser.Parse(Specs, args));

    [Fact]
    public void Parser_no_args_is_usage_error() =>
        Assert.Throws<UsageException>(() => ArgParser.Parse(Specs, []));

    [Fact]
    public void IntOption_enforces_range()
    {
        var a = ArgParser.Parse(Specs, ["sample", "run", "i", "--phase", "pitch", "--difficulty", "7"]);
        Assert.Throws<UsageException>(() => a.IntOption("difficulty", 1, 5));
        var b = ArgParser.Parse(Specs, ["sample", "run", "i", "--phase", "pitch", "--difficulty", "4"]);
        Assert.Equal(4, b.IntOption("difficulty", 1, 5));
        Assert.Null(b.IntOption("missing", 1, 5));
        var c = ArgParser.Parse(Specs, ["sample", "run", "i", "--phase", "pitch", "--difficulty", "x"]);
        Assert.Throws<UsageException>(() => c.IntOption("difficulty", 1, 5));
    }

    [Fact]
    public void Version_prints_and_exits_0()
    {
        using var ws = new TempWorkspace(init: false);
        var r = CliRunner.Run(ws, "--version");
        Assert.Equal(0, r.Exit);
        Assert.Equal($"interviewer {VersionInfo.Current}", r.Out.Trim());
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    public void Help_exits_0_with_commands_and_epilogue(string flag)
    {
        using var ws = new TempWorkspace(init: false);
        var r = CliRunner.Run(ws, flag);
        Assert.Equal(0, r.Exit);
        Assert.Contains("init", r.Out, StringComparison.Ordinal);
        Assert.Contains("doctor", r.Out, StringComparison.Ordinal);
        Assert.Contains("Exit codes: 0 ok, 1 error, 2 usage, 3 review/stop, 4 blocked", r.Out, StringComparison.Ordinal);
        Assert.Equal(string.Empty, r.Err);
    }

    [Fact]
    public void Command_help_exits_0()
    {
        using var ws = new TempWorkspace(init: false);
        var r = CliRunner.Run(ws, "init", "-h");
        Assert.Equal(0, r.Exit);
        Assert.Contains("Usage: interviewer init [--force]", r.Out, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("frobnicate")]
    [InlineData("init", "--nope")]
    [InlineData("doctor", "extra")]
    [InlineData("--nope")]
    public void Usage_errors_exit_2_with_error_prefix_on_stderr(params string[] args)
    {
        using var ws = new TempWorkspace(init: false);
        var r = CliRunner.Run(ws, args);
        Assert.Equal(2, r.Exit);
        Assert.StartsWith("error:", r.Err, StringComparison.Ordinal);
        Assert.Equal(string.Empty, r.Out);
    }

    [Fact]
    public void Init_creates_workspace_then_fails_second_time_unless_forced()
    {
        using var ws = new TempWorkspace(init: false);
        var first = CliRunner.Run(ws, "init");
        Assert.Equal(0, first.Exit);
        Assert.Contains("Next:", first.Out, StringComparison.Ordinal);
        Assert.True(File.Exists(ws.Paths.ConfigFile));

        var second = CliRunner.Run(ws, "init");
        Assert.Equal(1, second.Exit);
        Assert.StartsWith("error:", second.Err, StringComparison.Ordinal);
        Assert.Contains("--force", second.Err, StringComparison.Ordinal);

        Assert.Equal(0, CliRunner.Run(ws, "init", "--force").Exit);
    }

    [Fact]
    public void Home_option_overrides_env()
    {
        using var ws = new TempWorkspace(init: false);
        var other = Path.Combine(ws.Root, "other");
        var r = CliRunner.Run(ws.Home, null, null, "init", "--home", other);
        Assert.Equal(0, r.Exit);
        Assert.True(File.Exists(Path.Combine(other, "config.json")));
        Assert.False(Directory.Exists(ws.Home));
    }

    [Fact]
    public void Doctor_without_cv_exits_1_and_says_fix()
    {
        using var ws = new TempWorkspace();
        var r = CliRunner.Run(ws, "doctor");
        Assert.Equal(1, r.Exit);
        Assert.Contains("fix CV not imported", r.Out, StringComparison.Ordinal);
        Assert.Contains("ok  config.json valid", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Doctor_without_workspace_flags_workspace_and_config()
    {
        using var ws = new TempWorkspace(init: false);
        var r = CliRunner.Run(ws, "doctor");
        Assert.Equal(1, r.Exit);
        Assert.Contains("fix workspace not found", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Doctor_reports_invalid_config_as_fix()
    {
        using var ws = new TempWorkspace();
        File.WriteAllText(ws.Paths.ConfigFile, """{ "scoreWeights": { "pitch": 50, "interview": 40 } }""");
        var r = CliRunner.Run(ws, "doctor");
        Assert.Equal(1, r.Exit);
        Assert.Contains("equal 100", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Doctor_json_is_parseable()
    {
        using var ws = new TempWorkspace();
        var r = CliRunner.Run(ws, "doctor", "--json");
        Assert.Equal(1, r.Exit);
        using var doc = JsonDocument.Parse(r.Out);
        Assert.False(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Contains(
            doc.RootElement.GetProperty("checks").EnumerateArray(),
            c => c.GetProperty("name").GetString() == "cv" && !c.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public void Doctor_accepts_long_cv_and_ignores_missing_meta()
    {
        using var ws = new TempWorkspace();
        File.WriteAllText(ws.Paths.CvText, string.Join(' ', Enumerable.Repeat("experience", 40)));
        var r = CliRunner.Run(ws, "doctor");
        Assert.Equal(0, r.Exit);
        Assert.Contains("ok  CV imported", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Doctor_with_empty_meta_prints_no_empty_parens()
    {
        using var ws = new TempWorkspace();
        File.WriteAllText(ws.Paths.CvText, string.Join(' ', Enumerable.Repeat("experience", 40)));
        File.WriteAllText(ws.Paths.CvMeta, "{}");
        var r = CliRunner.Run(ws, "doctor");
        Assert.Contains("ok  CV imported", r.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("()", r.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("CV imported:", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Doctor_json_keeps_accents_unescaped()
    {
        using var ws = new TempWorkspace();
        File.WriteAllText(ws.Paths.CvText, string.Join(' ', Enumerable.Repeat("experience", 40)));
        File.WriteAllText(ws.Paths.CvMeta, """{ "sourceName": "currículo-João.pdf" }""");
        var r = CliRunner.Run(ws, "doctor", "--json");
        Assert.Contains("currículo-João.pdf", r.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u00", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void InputReader_reads_stdin_and_files_and_fails_on_missing()
    {
        using var ws = new TempWorkspace(init: false);
        File.WriteAllText(Path.Combine(ws.Root, "a.md"), "olá");
        var ctx = new CliContext(
            new StringReader("ação"), new StringWriter(), new StringWriter(), new FakeClock(), _ => null, ws.Root, false);

        Assert.Equal(("ação", "stdin"), InputReader.Read("-", ctx));
        Assert.Equal("olá", InputReader.Read("a.md", ctx).Text);
        Assert.Equal(1, Assert.Throws<InterviewerException>(() => InputReader.Read("missing.md", ctx)).ExitCode);
    }
}
