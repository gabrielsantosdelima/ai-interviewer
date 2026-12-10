using System.Text.Json;
using System.Text.Json.Nodes;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Interviewer.Tests.Support;
using Xunit;

namespace Interviewer.Tests;

public sealed class EvaluationValidatorTests : IDisposable
{
    private readonly SessionKit _kit = new(minQuestions: 2, maxQuestions: 4);

    public void Dispose() => _kit.Dispose();

    private string PitchSession() => _kit.PitchAnswered().Id;

    private string InterviewSession() => EvalFixtures.InterviewAnswered(_kit).Id;

    private List<string> PitchIssues(string id, JsonNode json) =>
        [.. EvalFixtures.Validate(_kit, id, TurnPhase.Pitch, json).Select(i => i.ToString())];

    private List<string> InterviewIssues(string id, JsonNode json) =>
        [.. EvalFixtures.Validate(_kit, id, TurnPhase.Interview, json).Select(i => i.ToString())];

    private static JsonObject Ev0(JsonObject json, string section = "criteria", int item = 0) =>
        json[section]![item]!["evidence"]![0]!.AsObject();

    private static void AssertHas(List<string> issues, string startsWith) =>
        Assert.True(
            issues.Any(i => i.StartsWith(startsWith, StringComparison.Ordinal)),
            $"expected an issue starting with \"{startsWith}\"; got:\n{string.Join("\n", issues)}");

    // ---------- valid fixtures ----------

    [Fact]
    public void Valid_pitch_evaluation_has_no_issues()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id).ToJsonString();
        var session = _kit.Service.Get(id);
        var corpus = new EvaluationCorpus(_kit.Store.LoadTranscript(id), Fixtures.CvText, null, null);

        var (evaluation, issues) = EvaluationValidator.Validate(json, TurnPhase.Pitch, session, RubricLoader.LoadEmbedded(), corpus);

        Assert.Empty(issues);
        Assert.NotNull(evaluation);
        Assert.Equal(TurnPhase.Pitch, evaluation.Phase);
        Assert.Equal(EvalFixtures.PitchIds, evaluation.Criteria.Select(c => c.Id));
        Assert.Empty(evaluation.PerQuestion);
        Assert.Empty(evaluation.Inconsistencies);
        Assert.Equal(EvidenceSource.Answer, evaluation.Criteria[0].Evidence[0].Source);
    }

    [Fact]
    public void Valid_interview_evaluation_has_no_issues()
    {
        var id = InterviewSession();

        Assert.Empty(InterviewIssues(id, EvalFixtures.Interview(id)));
    }

    [Fact]
    public void Optional_sections_may_be_absent_for_the_pitch()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json.Remove("inconsistencies");

        Assert.Empty(PitchIssues(id, json));
        json["perQuestion"] = new JsonArray();
        Assert.Empty(PitchIssues(id, json));
    }

    [Fact]
    public void Cv_jd_and_quotes_with_elision_and_typography_are_accepted()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        json["strengths"]![0]!["evidence"] = new JsonArray(
            EvalFixtures.Ev("cv", null, "Led a team of five engineers"),
            EvalFixtures.Ev("jd", null, "Kafka (consumers, partitions, offsets)"),
            EvalFixtures.Ev("answer", "q1", "OFFSETS are committed ... must be idempotent"),
            EvalFixtures.Ev("answer", "q3", "That premise is wrong:  KAFKA only\nguarantees"));

        Assert.Empty(InterviewIssues(id, json));
    }

    [Fact]
    public void Interview_may_quote_the_pitch_answer()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["turnId"] = "p1";
        Ev0(json)["quote"] = "eight years of experience";

        Assert.Empty(InterviewIssues(id, json));
    }

    // ---------- structure ----------

    [Fact]
    public void Invalid_json_is_one_issue_at_root()
    {
        var id = PitchSession();

        var issues = EvalFixtures.Validate(_kit, id, TurnPhase.Pitch, "{ \"schemaVersion\": 1,");

        var issue = Assert.Single(issues);
        Assert.Equal("$", issue.Path);
    }

    [Fact]
    public void Non_object_root_is_an_issue()
    {
        var id = PitchSession();

        Assert.Equal("$", Assert.Single(EvalFixtures.Validate(_kit, id, TurnPhase.Pitch, "[]")).Path);
    }

    [Fact]
    public void Total_or_any_unknown_property_is_rejected()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["total"] = 67;
        json["criteria"]![0]!["points"] = 7;
        Ev0(json)["page"] = 1;

        var issues = PitchIssues(id, json);

        AssertHas(issues, "total: unknown property (scores are computed by the CLI");
        AssertHas(issues, "criteria[0].points: unknown property");
        AssertHas(issues, "criteria[0].evidence[0].page: unknown property");
    }

    [Fact]
    public void Missing_required_root_properties_are_listed()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json.Remove("summary");
        json.Remove("strengths");

        var issues = PitchIssues(id, json);

        Assert.Contains("summary: is required", issues);
        Assert.Contains("strengths: is required", issues);
    }

    [Fact]
    public void Wrong_schema_version_session_phase_and_rubric_version()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["schemaVersion"] = 2;
        json["sessionId"] = "20261209-1430-other";
        json["phase"] = "interview";
        json["rubricVersion"] = "2";

        var issues = PitchIssues(id, json);

        AssertHas(issues, "schemaVersion: must be 1");
        AssertHas(issues, $"sessionId: must be '{id}'");
        AssertHas(issues, "phase: must be 'pitch' (--phase pitch");
        AssertHas(issues, "rubricVersion: must be '1'");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_summary_is_an_issue(string summary)
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["summary"] = summary;

        AssertHas(PitchIssues(id, json), "summary: must be 1-800 non-blank characters");
    }

    [Fact]
    public void Summary_over_800_chars_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["summary"] = new string('a', 801);

        Assert.Contains("summary: must be 1-800 non-blank characters (got 801)", PitchIssues(id, json));
    }

    // ---------- criteria ----------

    [Fact]
    public void Missing_criterion_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["criteria"]!.AsArray().RemoveAt(6);

        AssertHas(PitchIssues(id, json), "criteria: missing criterion 'cv_consistency'");
    }

    [Fact]
    public void Duplicate_criterion_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["criteria"]![1]!["id"] = "structure";

        var issues = PitchIssues(id, json);

        Assert.Contains("criteria[1].id: duplicate criterion 'structure' (also criteria[0])", issues);
        AssertHas(issues, "criteria: missing criterion 'concision'");
    }

    [Fact]
    public void Unknown_criterion_and_interview_criterion_in_pitch_are_issues()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["criteria"]![0]!["id"] = "depth";

        AssertHas(PitchIssues(id, json), "criteria[0].id: unknown criterion 'depth' for the pitch");
    }

    [Theory]
    [InlineData("-1", "out of range")]
    [InlineData("11", "out of range")]
    [InlineData("7.5", "not an integer")]
    [InlineData("7.0", "not an integer")]
    [InlineData("\"7\"", "not an integer")]
    [InlineData("null", "not an integer")]
    public void Score_must_be_an_integer_0_to_10(string raw, string message)
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["criteria"]![2]!["score"] = JsonNode.Parse(raw);

        AssertHas(PitchIssues(id, json), $"criteria[2].score: {message}");
    }

    [Fact]
    public void Empty_justification_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["criteria"]![0]!["justification"] = "";

        AssertHas(PitchIssues(id, json), "criteria[0].justification: must be 1-600 non-blank characters");
    }

    [Fact]
    public void Criterion_needs_evidence_with_an_answer()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["criteria"]![0]!["evidence"] = new JsonArray(EvalFixtures.Ev("cv", null, "Led a team of five engineers"));
        json["criteria"]![1]!["evidence"] = new JsonArray();
        json["criteria"]![2]!.AsObject().Remove("evidence");

        var issues = PitchIssues(id, json);

        AssertHas(issues, "criteria[0].evidence: needs at least one item with source 'answer'");
        AssertHas(issues, "criteria[1].evidence: needs at least one item with source 'answer'");
        AssertHas(issues, "criteria[2].evidence: is required");
    }

    // ---------- evidence ----------

    [Fact]
    public void Unknown_source_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        Ev0(json)["source"] = "question";

        AssertHas(PitchIssues(id, json), "criteria[0].evidence[0].source: must be one of answer, cv, jd, extras (got 'question')");
    }

    [Fact]
    public void Answer_turn_must_exist()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["turnId"] = "q9";

        AssertHas(InterviewIssues(id, json), "criteria[0].evidence[0].turnId: turn 'q9' does not exist (quotable: p1, q1, q3)");
    }

    [Fact]
    public void Answer_turn_must_not_be_skipped()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["turnId"] = "q2";

        AssertHas(InterviewIssues(id, json), "criteria[0].evidence[0].turnId: q2 was skipped");
    }

    [Fact]
    public void Answer_turn_is_required()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        Ev0(json).Remove("turnId");
        Ev0(json, "criteria", 1)["turnId"] = null;

        var issues = PitchIssues(id, json);

        AssertHas(issues, "criteria[0].evidence[0].turnId: is required when source is 'answer'");
        AssertHas(issues, "criteria[1].evidence[0].turnId: is required when source is 'answer'");
    }

    [Fact]
    public void Pitch_evaluation_quotes_only_p1()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Pitch(id);
        Ev0(json)["turnId"] = "q1";
        Ev0(json)["quote"] = "committed after processing";

        AssertHas(PitchIssues(id, json), "criteria[0].evidence[0].turnId: a pitch evaluation can only quote p1 (got 'q1')");
    }

    [Fact]
    public void Turn_id_on_cv_source_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["strengths"]![0]!["evidence"] = new JsonArray(EvalFixtures.Ev("cv", "p1", "Led a team of five engineers"));

        AssertHas(PitchIssues(id, json), "strengths[0].evidence[0].turnId: must be null or absent when source is 'cv'");
    }

    [Fact]
    public void Short_quote_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        Ev0(json)["quote"] = "eight years";

        Assert.Contains(
            "criteria[0].evidence[0].quote: too short (11 meaningful chars, minimum 15): quote a full phrase",
            PitchIssues(id, json));
    }

    [Fact]
    public void Elision_does_not_count_toward_the_minimum_length()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        Ev0(json)["quote"] = "I am ... eight";

        AssertHas(PitchIssues(id, json), "criteria[0].evidence[0].quote: too short (9 meaningful chars");
    }

    [Fact]
    public void Tiny_fragment_elision_is_rejected_with_the_other_issues()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["quote"] = "e ... a ... o ... de ... que ... um ... are ... the message";
        json["summary"] = " ";

        var issues = InterviewIssues(id, json);

        AssertHas(issues, "criteria[0].evidence[0].quote: too many elisions (7, maximum 3)");
        AssertHas(issues, "criteria[0].evidence[0].quote: quote fragment too short ('e', 'a', 'o', 'de', 'que', 'um', 'are'): each part between elisions needs at least 8 chars");
        AssertHas(issues, "summary:");
        Assert.DoesNotContain(issues, i => i.Contains("not found", StringComparison.Ordinal));
    }

    [Fact]
    public void Mostly_elision_quote_is_rejected()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["quote"] = "Offsets are committed after ... so";

        var issues = InterviewIssues(id, json);

        Assert.Contains("criteria[0].evidence[0].quote: quote fragment too short ('so'): each part between elisions needs at least 8 chars", issues);
        Assert.DoesNotContain(issues, i => i.Contains("too many elisions", StringComparison.Ordinal));
    }

    [Fact]
    public void More_than_three_elisions_are_rejected()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["quote"] = "Offsets are committed ... after processing ... a crash replays ... the message and ... consumers must";

        var issues = InterviewIssues(id, json);

        Assert.Contains(
            "criteria[0].evidence[0].quote: too many elisions (4, maximum 3): quote a continuous passage or split it into separate evidence items",
            issues);
        Assert.DoesNotContain(issues, i => i.Contains("fragment too short", StringComparison.Ordinal));
    }

    [Fact]
    public void Valid_multi_fragment_quote_is_accepted()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["quote"] = "Offsets are committed ... a crash replays ... consumers must be idempotent";

        Assert.Empty(InterviewIssues(id, json));
    }

    [Theory]
    [InlineData("ffsets are committed after processing")]
    [InlineData("Offsets are committed ... must be idempot")]
    public void Mid_word_fragment_is_rejected(string quote)
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["quote"] = quote;

        AssertHas(InterviewIssues(id, json), "criteria[0].evidence[0].quote: not found in q1: copy the candidate's words literally");
    }

    [Fact]
    public void Out_of_order_fragments_are_rejected()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["quote"] = "consumers must be idempotent ... Offsets are committed";

        AssertHas(InterviewIssues(id, json), "criteria[0].evidence[0].quote: not found in q1: copy the candidate's words literally");
    }

    [Fact]
    public void Elision_across_two_answers_is_rejected()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["quote"] = "consumers must be idempotent ... Kafka only guarantees";

        var issues = InterviewIssues(id, json);

        AssertHas(issues, "criteria[0].evidence[0].quote: not found in q1: copy the candidate's words literally");
        Assert.DoesNotContain(issues, i => i.Contains("found in q3", StringComparison.Ordinal));
    }

    [Fact]
    public void Quote_over_500_chars_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        Ev0(json)["quote"] = new string('a', 501);

        AssertHas(PitchIssues(id, json), "criteria[0].evidence[0].quote: too long (501 > 500 chars)");
    }

    [Fact]
    public void Quote_not_found_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        Ev0(json)["quote"] = "frontend engineer with ten years";

        AssertHas(PitchIssues(id, json), "criteria[0].evidence[0].quote: not found in p1: copy the candidate's words literally");
    }

    [Fact]
    public void Quote_from_another_turn_suggests_where_it_is()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["turnId"] = "q3";

        Assert.Contains("criteria[0].evidence[0].quote: not found in q3 (found in q1)", InterviewIssues(id, json));
    }

    [Fact]
    public void Quote_from_the_question_is_rejected()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        Ev0(json)["quote"] = "Tell me about yourself.";

        AssertHas(PitchIssues(id, json), "criteria[0].evidence[0].quote: not found in p1: it is from the question");
    }

    [Fact]
    public void Quote_spanning_two_answers_is_rejected()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        Ev0(json)["quote"] = "must be idempotent. That premise is wrong";

        AssertHas(InterviewIssues(id, json), "criteria[0].evidence[0].quote: not found in q1");
    }

    [Fact]
    public void Cv_quote_not_in_cv_but_in_an_answer_points_to_the_answer()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["strengths"]![0]!["evidence"] = new JsonArray(EvalFixtures.Ev("cv", null, "eight years of experience"));

        AssertHas(PitchIssues(id, json), "strengths[0].evidence[0].quote: not found in cv.txt (found in answer p1");
    }

    [Fact]
    public void Jd_quote_without_jd_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["strengths"]![0]!["evidence"] = new JsonArray(EvalFixtures.Ev("jd", null, "Kafka (consumers, partitions, offsets)"));

        AssertHas(PitchIssues(id, json), "strengths[0].evidence[0].source: the session has no jd.md");
    }

    [Fact]
    public void Extras_quote_without_extras_is_an_issue()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        json["strengths"]![0]!["evidence"] = new JsonArray(EvalFixtures.Ev("extras", null, "Domain-driven design: aggregates"));

        AssertHas(InterviewIssues(id, json), "strengths[0].evidence[0].source: the session has no extras.md");
    }

    // ---------- inconsistencies, strengths, improvements ----------

    private static JsonObject Inconsistency(params JsonObject[] evidence) =>
        new()
        {
            ["claim"] = "Says eight years; the CV says the same but leads a team.",
            ["severity"] = "medium",
            ["evidence"] = new JsonArray([.. evidence]),
            ["clarifyingQuestion"] = "What was your exact role?",
        };

    [Fact]
    public void Valid_inconsistency_with_answer_and_cv()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["inconsistencies"] = new JsonArray(Inconsistency(
            EvalFixtures.Ev("answer", "p1", "I am a backend engineer"),
            EvalFixtures.Ev("cv", null, "Senior Backend Engineer")));

        Assert.Empty(PitchIssues(id, json));
    }

    [Fact]
    public void Inconsistency_with_one_evidence_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["inconsistencies"] = new JsonArray(Inconsistency(EvalFixtures.Ev("answer", "p1", "I am a backend engineer")));

        AssertHas(PitchIssues(id, json), "inconsistencies[0].evidence: needs at least 2 quotes");
    }

    [Fact]
    public void Inconsistency_without_answer_or_with_one_turn_only_is_an_issue()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        json["inconsistencies"] = new JsonArray(
            Inconsistency(EvalFixtures.Ev("cv", null, "Senior Backend Engineer"), EvalFixtures.Ev("jd", null, "Senior Backend Engineer - Contoso")),
            Inconsistency(EvalFixtures.Ev("answer", "q1", "committed after processing"), EvalFixtures.Ev("answer", "q1", "consumers must be idempotent")),
            Inconsistency(EvalFixtures.Ev("answer", "q1", "committed after processing"), EvalFixtures.Ev("answer", "q3", "ordering within a partition")));

        var issues = InterviewIssues(id, json);

        AssertHas(issues, "inconsistencies[0].evidence: needs at least one item with source 'answer'");
        AssertHas(issues, "inconsistencies[1].evidence: needs a cv/jd/extras quote, or answer quotes from 2 different turns");
        Assert.DoesNotContain(issues, i => i.StartsWith("inconsistencies[2]", StringComparison.Ordinal));
    }

    [Fact]
    public void Inconsistency_fields_are_checked()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        var item = Inconsistency(EvalFixtures.Ev("answer", "p1", "I am a backend engineer"), EvalFixtures.Ev("cv", null, "Senior Backend Engineer"));
        item["severity"] = "critical";
        item["clarifyingQuestion"] = " ";
        item["claim"] = new string('c', 301);
        json["inconsistencies"] = new JsonArray(item);

        var issues = PitchIssues(id, json);

        AssertHas(issues, "inconsistencies[0].severity: must be one of low, medium, high (got 'critical')");
        AssertHas(issues, "inconsistencies[0].clarifyingQuestion: must be 1-300 non-blank characters");
        AssertHas(issues, "inconsistencies[0].claim: must be 1-300 non-blank characters (got 301)");
    }

    [Fact]
    public void More_than_10_inconsistencies_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        var array = new JsonArray();
        for (var i = 0; i < 11; i++)
        {
            array.Add(Inconsistency(EvalFixtures.Ev("answer", "p1", "I am a backend engineer"), EvalFixtures.Ev("cv", null, "Senior Backend Engineer")));
        }

        json["inconsistencies"] = array;

        Assert.Contains("inconsistencies: must have 0-10 items (got 11)", PitchIssues(id, json));
    }

    [Fact]
    public void Strengths_and_improvements_counts_and_fields()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["strengths"] = new JsonArray();
        var improvement = json["improvements"]![0]!.AsObject();
        improvement["fix"] = "";
        improvement["evidence"] = new JsonArray();

        var issues = PitchIssues(id, json);

        Assert.Contains("strengths: must have 1-5 items (got 0)", issues);
        AssertHas(issues, "improvements[0].fix: must be 1-600 non-blank characters");
        Assert.Contains("improvements[0].evidence: needs at least one quote", issues);
    }

    [Fact]
    public void Six_strengths_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        var strengths = json["strengths"]!.AsArray();
        for (var i = 0; i < 5; i++)
        {
            strengths.Add(strengths[0]!.DeepClone());
        }

        Assert.Contains("strengths: must have 1-5 items (got 6)", PitchIssues(id, json));
    }

    // ---------- perQuestion ----------

    [Fact]
    public void PerQuestion_in_pitch_is_an_issue()
    {
        var id = PitchSession();
        var json = EvalFixtures.Pitch(id);
        json["perQuestion"] = new JsonArray(EvalFixtures.Question("q1", 5));

        AssertHas(PitchIssues(id, json), "perQuestion: must be absent or empty for the pitch");
    }

    [Fact]
    public void PerQuestion_missing_duplicate_and_unknown_items()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        json["perQuestion"] = new JsonArray(
            EvalFixtures.Question("q1", 7),
            EvalFixtures.Question("q1", 6),
            EvalFixtures.Question("q7", 6),
            EvalFixtures.Question("p1", 6));

        var issues = InterviewIssues(id, json);

        Assert.Contains("perQuestion[1].turnId: duplicate item for q1 (also perQuestion[0])", issues);
        AssertHas(issues, "perQuestion[2].turnId: 'q7' is not an interview question of this session (valid: q1, q2, q3)");
        AssertHas(issues, "perQuestion[3].turnId: 'p1' is not an interview question");
        AssertHas(issues, "perQuestion: missing item for q2");
        AssertHas(issues, "perQuestion: missing item for q3");
    }

    [Fact]
    public void PerQuestion_is_required_for_the_interview()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        json.Remove("perQuestion");

        Assert.Contains("perQuestion: is required: one item per interview question (q1, q2, q3)", InterviewIssues(id, json));
    }

    [Fact]
    public void Skipped_question_must_score_0()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        json["perQuestion"]![1]!["score"] = 3;

        Assert.Contains("perQuestion[1].score: q2 was skipped: its score must be 0 (got 3)", InterviewIssues(id, json));
    }

    [Fact]
    public void PerQuestion_fields_are_checked()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        json["perQuestion"]![0]!["score"] = 12;
        json["perQuestion"]![0]!["note"] = "";
        json["perQuestion"]![2]!["betterAnswer"] = new string('b', 1201);

        var issues = InterviewIssues(id, json);

        AssertHas(issues, "perQuestion[0].score: out of range");
        AssertHas(issues, "perQuestion[0].note: must be 1-400 non-blank characters");
        AssertHas(issues, "perQuestion[2].betterAnswer: must be 1-1200 non-blank characters (got 1201)");
    }

    // ---------- collection ----------

    [Fact]
    public void Multiple_errors_are_collected_together()
    {
        var id = InterviewSession();
        var json = EvalFixtures.Interview(id);
        json["total"] = 70;
        json["criteria"]![0]!["score"] = 11;
        Ev0(json, "criteria", 1)["quote"] = "a quote that does not exist anywhere";
        json["criteria"]!.AsArray().RemoveAt(6);
        json["perQuestion"]![1]!["score"] = 2;

        var issues = InterviewIssues(id, json);

        Assert.Equal(5, issues.Count);
        AssertHas(issues, "total: unknown property");
        AssertHas(issues, "criteria[0].score: out of range");
        AssertHas(issues, "criteria[1].evidence[0].quote: not found in q1");
        AssertHas(issues, "criteria: missing criterion 'cv_consistency'");
        AssertHas(issues, "perQuestion[1].score: q2 was skipped");
    }

    // ---------- schema ----------

    [Fact]
    public void Embedded_schema_matches_the_validator_constants()
    {
        using var doc = JsonDocument.Parse(EmbeddedResources.ReadText("schemas/evaluation.schema.json"));
        var root = doc.RootElement;
        var props = root.GetProperty("properties");
        var evidence = root.GetProperty("$defs").GetProperty("evidence");
        static IEnumerable<string?> Names(JsonElement e) => e.EnumerateObject().Select(p => p.Name);
        static IEnumerable<string?> Strings(JsonElement e) => e.EnumerateArray().Select(x => x.GetString());
        JsonElement Item(string name) => props.GetProperty(name).GetProperty("items");

        Assert.Equal("https://json-schema.org/draft/2020-12/schema", root.GetProperty("$schema").GetString());
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(EvaluationValidator.RootProperties, Names(props));
        Assert.Equal(EvaluationValidator.RequiredRootProperties, Strings(root.GetProperty("required")));
        Assert.Equal(EvaluationValidator.Sources, Strings(evidence.GetProperty("properties").GetProperty("source").GetProperty("enum")));
        Assert.Equal(Enum.GetValues<EvidenceSource>().Select(WireNames.Of), EvaluationValidator.Sources);
        Assert.Equal(EvaluationValidator.Severities, Strings(Item("inconsistencies").GetProperty("properties").GetProperty("severity").GetProperty("enum")));
        Assert.Equal(Enum.GetValues<Severity>().Select(WireNames.Of), EvaluationValidator.Severities);
        Assert.Equal(Enum.GetValues<TurnPhase>().Select(WireNames.Of), Strings(props.GetProperty("phase").GetProperty("enum")));
        Assert.Equal(EvaluationValidator.EvidenceProperties, Names(evidence.GetProperty("properties")));
        Assert.Equal(EvaluationValidator.CriterionProperties, Names(Item("criteria").GetProperty("properties")));
        Assert.Equal(EvaluationValidator.InconsistencyProperties, Names(Item("inconsistencies").GetProperty("properties")));
        Assert.Equal(EvaluationValidator.StrengthProperties, Names(Item("strengths").GetProperty("properties")));
        Assert.Equal(EvaluationValidator.ImprovementProperties, Names(Item("improvements").GetProperty("properties")));
        Assert.Equal(EvaluationValidator.QuestionProperties, Names(Item("perQuestion").GetProperty("properties")));
        Assert.Equal(EvaluationValidator.MaxSummaryChars, props.GetProperty("summary").GetProperty("maxLength").GetInt32());
        Assert.Equal(EvaluationValidator.MaxQuoteChars, evidence.GetProperty("properties").GetProperty("quote").GetProperty("maxLength").GetInt32());
        Assert.Equal(EvaluationValidator.MaxInconsistencies, props.GetProperty("inconsistencies").GetProperty("maxItems").GetInt32());
        Assert.Equal(EvaluationValidator.MaxStrengths, props.GetProperty("strengths").GetProperty("maxItems").GetInt32());
        Assert.Equal(EvaluationValidator.MaxImprovements, props.GetProperty("improvements").GetProperty("maxItems").GetInt32());
        foreach (var section in new[] { "criteria", "inconsistencies", "strengths", "improvements", "perQuestion" })
        {
            Assert.False(Item(section).GetProperty("additionalProperties").GetBoolean());
        }

        Assert.False(evidence.GetProperty("additionalProperties").GetBoolean());
    }
}
