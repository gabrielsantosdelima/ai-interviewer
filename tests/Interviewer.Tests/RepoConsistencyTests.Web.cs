using Interviewer.Core.Sessions;
using Xunit;

namespace Interviewer.Tests;

public partial class RepoConsistencyTests
{
    private const string WebInterviewerPrompt = "src/Interviewer.Web/Prompts/web-interviewer.md";
    private const string EvaluatorAgent = ".claude/agents/interview-evaluator.md";

    [Fact]
    public void PitchQuestion_equals_the_texts_of_the_pitch_workflow()
    {
        var workflow = File.ReadAllText(Path.Combine(Root, "workflows", "pitch.md"));

        Assert.Contains($"- `en`: `{PitchQuestion.English}`", workflow, StringComparison.Ordinal);
        Assert.Contains($"- `pt-BR`: `{PitchQuestion.Portuguese}`", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void Web_interviewer_prompt_references_the_question_rules_instead_of_copying_them()
    {
        var prompt = Read(WebInterviewerPrompt);
        var workflow = Read("workflows/interview.md");

        Assert.Contains("workflows/interview.md", prompt, StringComparison.Ordinal);
        Assert.Contains("Question generation rules", prompt, StringComparison.Ordinal);
        Assert.Contains("\n## Question generation rules\n", workflow.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);

        // No rule line of the workflow section is copied into the prompt (single source).
        var section = workflow[workflow.IndexOf("## Question generation rules", StringComparison.Ordinal)..];
        var rules = section.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ", StringComparison.Ordinal) && l.Length > 40);
        Assert.All(rules, rule => Assert.DoesNotContain(rule, prompt, StringComparison.Ordinal));
    }

    [Fact]
    public void Web_evaluator_reads_the_agent_file_and_no_code_copies_its_prompt()
    {
        var agent = Read(EvaluatorAgent);
        var runner = Read("src/Interviewer.Web/Judgment/ClaudeCodeEvaluatorRunner.cs");
        Assert.Contains(EvaluatorAgent, runner, StringComparison.Ordinal);

        var marker = "You are the evaluator of an ai-interviewer session";
        Assert.Contains(marker, agent, StringComparison.Ordinal);
        var copies = Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}wwwroot{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains(marker, StringComparison.Ordinal))
            .ToList();
        Assert.Empty(copies);
    }

    [Fact]
    public void Evaluator_knows_that_a_voice_pitch_was_machine_transcribed()
    {
        Assert.Contains(
            "A pitch marked `voice` in the transcript was spoken and machine-transcribed, then confirmed by the candidate: judge content and structure; do not penalize punctuation or transcription artifacts; filler words may be missing.",
            Read(EvaluatorAgent),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Web_package_version_equals_the_repository_version()
    {
        var version = System.Xml.Linq.XDocument.Parse(Read("Directory.Build.props")).Descendants("Version").Single().Value;
        using var package = System.Text.Json.JsonDocument.Parse(Read("web/package.json"));

        Assert.Equal(version, package.RootElement.GetProperty("version").GetString());
    }

    [Fact]
    public void Gitignore_keeps_web_build_output_and_local_tooling_out_of_git()
    {
        var lines = Read(".gitignore").Split('\n').Select(l => l.Trim().TrimStart('/')).ToList();

        foreach (var entry in new[] { "web/node_modules/", "web/dist/", "web/.review/", "web/test-results/", "web/playwright-report/", "src/Interviewer.Web/wwwroot/", ".taste-skill/", "shots/" })
        {
            Assert.Contains(entry, lines);
        }
    }
}
