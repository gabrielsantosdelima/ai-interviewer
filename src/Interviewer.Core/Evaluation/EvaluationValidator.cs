using System.Globalization;
using System.Text.Json;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Core.Text;

namespace Interviewer.Core.Evaluation;

/// <summary>
/// Validates an evaluation draft (spec 5.5) against the session, the rubric and the session's texts. Every issue is
/// collected in one pass over the JSON (structure, ranges and quotes together), so the evaluator can fix all of them at
/// once. The evaluation is returned only when there is no issue.
/// </summary>
public static class EvaluationValidator
{
    public const int MaxSummaryChars = 800;
    public const int MaxJustificationChars = 600;
    public const int MaxQuoteChars = 500;
    public const int MaxInconsistencies = 10;
    public const int MaxClaimChars = 300;
    public const int MaxClarifyingQuestionChars = 300;
    public const int MinStrengths = 1;
    public const int MaxStrengths = 5;
    public const int MaxStrengthChars = 300;
    public const int MinImprovements = 1;
    public const int MaxImprovements = 10;
    public const int MaxIssueChars = 300;
    public const int MaxFixChars = 600;
    public const int MaxNoteChars = 400;
    public const int MaxBetterAnswerChars = 1200;

    /// <summary>Wire names of <see cref="EvidenceSource"/>; evaluation.schema.json must list exactly these.</summary>
    public static IReadOnlyList<string> Sources { get; } = ["answer", "cv", "jd", "extras"];

    /// <summary>Wire names of <see cref="Severity"/>.</summary>
    public static IReadOnlyList<string> Severities { get; } = ["low", "medium", "high"];

    public static IReadOnlyList<string> RootProperties { get; } =
        ["schemaVersion", "sessionId", "phase", "rubricVersion", "summary", "criteria", "inconsistencies", "strengths", "improvements", "perQuestion"];

    public static IReadOnlyList<string> RequiredRootProperties { get; } =
        ["schemaVersion", "sessionId", "phase", "rubricVersion", "summary", "criteria", "strengths", "improvements"];

    public static IReadOnlyList<string> CriterionProperties { get; } = ["id", "score", "justification", "evidence"];

    public static IReadOnlyList<string> EvidenceProperties { get; } = ["source", "turnId", "quote"];

    public static IReadOnlyList<string> InconsistencyProperties { get; } = ["claim", "severity", "evidence", "clarifyingQuestion"];

    public static IReadOnlyList<string> StrengthProperties { get; } = ["text", "evidence"];

    public static IReadOnlyList<string> ImprovementProperties { get; } = ["issue", "fix", "evidence"];

    public static IReadOnlyList<string> QuestionProperties { get; } = ["turnId", "score", "note", "betterAnswer"];

    public static (PhaseEvaluation? Evaluation, IReadOnlyList<ValidationIssue> Issues) Validate(
        string json,
        TurnPhase phase,
        Session session,
        ScoringRubric rubric,
        EvaluationCorpus corpus)
    {
        var issues = new List<ValidationIssue>();
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            issues.Add(new("$", $"invalid JSON: {ex.Message}"));
            return (null, issues);
        }

        using (doc)
        {
            var evaluation = new Run(phase, session, rubric, corpus, issues).Root(doc.RootElement);
            return issues.Count == 0 && evaluation is not null ? (evaluation, issues) : (null, issues);
        }
    }

    /// <summary>One validation pass; parse methods return null for a part with issues (already recorded).</summary>
    private sealed class Run(TurnPhase phase, Session session, ScoringRubric rubric, EvaluationCorpus corpus, List<ValidationIssue> issues)
    {
        private readonly Dictionary<string, Turn> _turns = corpus.Turns.GroupBy(t => t.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        private readonly Dictionary<string, string> _normalized = new(StringComparer.Ordinal);

        private readonly string _phaseName = WireNames.Of(phase);

        public PhaseEvaluation? Root(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new("$", "must be a JSON object (see `interviewer schema evaluation`)"));
                return null;
            }

            Properties(root, "$", RootProperties);
            foreach (var name in RequiredRootProperties)
            {
                if (!root.TryGetProperty(name, out _))
                {
                    issues.Add(new(name, "is required"));
                }
            }

            if (root.TryGetProperty("schemaVersion", out var version)
                && (!IsInt(version, out var v) || v != PhaseEvaluation.CurrentSchemaVersion))
            {
                issues.Add(new("schemaVersion", $"must be {PhaseEvaluation.CurrentSchemaVersion} (got {version.GetRawText()})"));
            }

            Expect(root, "sessionId", session.Id, "the session being evaluated");
            Expect(root, "phase", _phaseName, $"--phase {_phaseName}");
            Expect(root, "rubricVersion", rubric.Version, "the rubric in this build; see `interviewer rubric show`");

            var summary = root.TryGetProperty("summary", out _) ? Text(root, "$", "summary", MaxSummaryChars) : null;
            var criteria = root.TryGetProperty("criteria", out var c) ? Criteria(c) : null;
            var inconsistencies = root.TryGetProperty("inconsistencies", out var inc) ? Inconsistencies(inc) : [];
            var strengths = root.TryGetProperty("strengths", out var s)
                ? Items(s, "strengths", MinStrengths, MaxStrengths, StrengthItem)
                : null;
            var improvements = root.TryGetProperty("improvements", out var imp)
                ? Items(imp, "improvements", MinImprovements, MaxImprovements, ImprovementItem)
                : null;
            var perQuestion = PerQuestion(root);

            if (summary is null || criteria is null || inconsistencies is null || strengths is null || improvements is null || perQuestion is null)
            {
                return null;
            }

            return new PhaseEvaluation(
                PhaseEvaluation.CurrentSchemaVersion,
                session.Id,
                phase,
                rubric.Version,
                summary,
                criteria,
                inconsistencies,
                strengths,
                improvements,
                perQuestion);
        }

        // ---------- sections ----------

        private List<CriterionScore>? Criteria(JsonElement array)
        {
            var expected = rubric.For(phase).Criteria.Select(c => c.Id).ToList();
            var items = Items(array, "criteria", 1, int.MaxValue, CriterionItem);
            if (array.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            var index = 0;
            foreach (var item in array.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var idElement)
                    && idElement.ValueKind == JsonValueKind.String && idElement.GetString() is { } id)
                {
                    if (!expected.Contains(id, StringComparer.Ordinal))
                    {
                        issues.Add(new(
                            $"criteria[{index}].id",
                            $"unknown criterion '{id}' for the {_phaseName} (valid: {string.Join(", ", expected)})"));
                    }
                    else if (seen.TryGetValue(id, out var first))
                    {
                        issues.Add(new($"criteria[{index}].id", $"duplicate criterion '{id}' (also criteria[{first}])"));
                    }
                    else
                    {
                        seen[id] = index;
                    }
                }

                index++;
            }

            foreach (var id in expected.Where(id => !seen.ContainsKey(id)))
            {
                issues.Add(new("criteria", $"missing criterion '{id}': score every {_phaseName} criterion of the rubric exactly once"));
            }

            return items;
        }

        private CriterionScore? CriterionItem(JsonElement item, string at)
        {
            if (!Object(item, at, CriterionProperties))
            {
                return null;
            }

            var id = Str(item, at, "id");
            var score = Score(item, at, "score", rubric.Scale.Min, rubric.Scale.Max);
            var justification = Text(item, at, "justification", MaxJustificationChars);
            var evidence = EvidenceList(item, at, EvidenceRule.Criterion);
            return id is null || score is null || justification is null || evidence is null
                ? null
                : new CriterionScore(id, score.Value, justification, evidence);
        }

        private List<Inconsistency>? Inconsistencies(JsonElement array) =>
            Items(array, "inconsistencies", 0, MaxInconsistencies, InconsistencyItem);

        private Inconsistency? InconsistencyItem(JsonElement item, string at)
        {
            if (!Object(item, at, InconsistencyProperties))
            {
                return null;
            }

            var claim = Text(item, at, "claim", MaxClaimChars);
            var severity = EnumValue<Severity>(item, at, "severity", Severities);
            var evidence = EvidenceList(item, at, EvidenceRule.Inconsistency);
            var question = Text(item, at, "clarifyingQuestion", MaxClarifyingQuestionChars);
            return claim is null || severity is null || evidence is null || question is null
                ? null
                : new Inconsistency(claim, severity.Value, evidence, question);
        }

        private Strength? StrengthItem(JsonElement item, string at)
        {
            if (!Object(item, at, StrengthProperties))
            {
                return null;
            }

            var text = Text(item, at, "text", MaxStrengthChars);
            var evidence = EvidenceList(item, at, EvidenceRule.AtLeastOne);
            return text is null || evidence is null ? null : new Strength(text, evidence);
        }

        private Improvement? ImprovementItem(JsonElement item, string at)
        {
            if (!Object(item, at, ImprovementProperties))
            {
                return null;
            }

            var issue = Text(item, at, "issue", MaxIssueChars);
            var fix = Text(item, at, "fix", MaxFixChars);
            var evidence = EvidenceList(item, at, EvidenceRule.AtLeastOne);
            return issue is null || fix is null || evidence is null ? null : new Improvement(issue, fix, evidence);
        }

        private List<QuestionScore>? PerQuestion(JsonElement root)
        {
            var present = root.TryGetProperty("perQuestion", out var array);
            if (phase == TurnPhase.Pitch)
            {
                if (present && !(array.ValueKind == JsonValueKind.Array && array.GetArrayLength() == 0))
                {
                    issues.Add(new("perQuestion", "must be absent or empty for the pitch (it is only for interview questions)"));
                    return null;
                }

                return [];
            }

            var expected = corpus.Turns.Where(t => t.Phase == TurnPhase.Interview).Select(t => t.Id).ToList();
            if (!present)
            {
                issues.Add(new("perQuestion", $"is required: one item per interview question ({string.Join(", ", expected)})"));
                return null;
            }

            var items = Items(array, "perQuestion", 0, int.MaxValue, QuestionItem);
            if (array.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            var index = 0;
            foreach (var item in array.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("turnId", out var idElement)
                    && idElement.ValueKind == JsonValueKind.String && idElement.GetString() is { } id)
                {
                    if (!expected.Contains(id, StringComparer.Ordinal))
                    {
                        issues.Add(new(
                            $"perQuestion[{index}].turnId",
                            $"'{id}' is not an interview question of this session (valid: {string.Join(", ", expected)})"));
                    }
                    else if (seen.TryGetValue(id, out var first))
                    {
                        issues.Add(new($"perQuestion[{index}].turnId", $"duplicate item for {id} (also perQuestion[{first}])"));
                    }
                    else
                    {
                        seen[id] = index;
                    }
                }

                index++;
            }

            foreach (var id in expected.Where(id => !seen.ContainsKey(id)))
            {
                issues.Add(new("perQuestion", $"missing item for {id}: give exactly one item per interview question"));
            }

            return items;
        }

        private QuestionScore? QuestionItem(JsonElement item, string at)
        {
            if (!Object(item, at, QuestionProperties))
            {
                return null;
            }

            var turnId = Str(item, at, "turnId");
            var score = Score(item, at, "score", rubric.Scale.Min, rubric.Scale.Max);
            if (turnId is not null && score is > 0 && _turns.TryGetValue(turnId, out var turn) && turn.Skipped)
            {
                issues.Add(new($"{at}.score", $"{turnId} was skipped: its score must be 0 (got {score})"));
            }

            var note = Text(item, at, "note", MaxNoteChars);
            var better = Text(item, at, "betterAnswer", MaxBetterAnswerChars);
            return turnId is null || score is null || note is null || better is null
                ? null
                : new QuestionScore(turnId, score.Value, note, better);
        }

        // ---------- evidence ----------

        private enum EvidenceRule
        {
            AtLeastOne,
            Criterion,
            Inconsistency,
        }

        private List<Evidence>? EvidenceList(JsonElement obj, string at, EvidenceRule rule)
        {
            var path = $"{at}.evidence";
            if (!obj.TryGetProperty("evidence", out var array))
            {
                issues.Add(new(path, "is required (literal quotes backing this item)"));
                return null;
            }

            if (array.ValueKind != JsonValueKind.Array)
            {
                issues.Add(new(path, "must be an array"));
                return null;
            }

            var before = issues.Count;
            var list = new List<Evidence>();
            var sources = new List<(EvidenceSource Source, string? TurnId)>();
            var index = 0;
            foreach (var item in array.EnumerateArray())
            {
                var (source, turnId, evidence) = EvidenceItem(item, $"{path}[{index}]");
                if (source is { } s)
                {
                    sources.Add((s, turnId));
                }

                if (evidence is not null)
                {
                    list.Add(evidence);
                }

                index++;
            }

            var answers = sources.Where(x => x.Source == EvidenceSource.Answer).ToList();
            switch (rule)
            {
                case EvidenceRule.AtLeastOne when index == 0:
                    issues.Add(new(path, "needs at least one quote"));
                    break;
                case EvidenceRule.Criterion when index == 0 || (sources.Count == index && answers.Count == 0):
                    issues.Add(new(path, "needs at least one item with source 'answer' (a literal quote of the candidate's answer)"));
                    break;
                case EvidenceRule.Inconsistency:
                    if (index < 2)
                    {
                        issues.Add(new(path, $"needs at least 2 quotes, the claim and what it conflicts with (got {index})"));
                    }
                    else if (sources.Count == index)
                    {
                        if (answers.Count == 0)
                        {
                            issues.Add(new(path, "needs at least one item with source 'answer'"));
                        }
                        else if (answers.Count == sources.Count
                            && answers.Select(a => a.TurnId).Distinct(StringComparer.Ordinal).Count() < 2)
                        {
                            issues.Add(new(path, "needs a cv/jd/extras quote, or answer quotes from 2 different turns, to show the conflict"));
                        }
                    }

                    break;
            }

            return issues.Count == before ? list : null;
        }

        private (EvidenceSource? Source, string? TurnId, Evidence? Evidence) EvidenceItem(JsonElement item, string at)
        {
            if (!Object(item, at, EvidenceProperties))
            {
                return (null, null, null);
            }

            var before = issues.Count;
            var source = EnumValue<EvidenceSource>(item, at, "source", Sources);
            string? turnId = null;
            var hasTurnId = item.TryGetProperty("turnId", out var t) && t.ValueKind != JsonValueKind.Null;
            if (hasTurnId)
            {
                if (t.ValueKind == JsonValueKind.String)
                {
                    turnId = t.GetString();
                }
                else
                {
                    issues.Add(new($"{at}.turnId", "must be a string (a turn id such as q3) or null"));
                }
            }

            var quote = Str(item, at, "quote");
            if (source is null)
            {
                return (null, turnId, null);
            }

            string? haystackKey = null;
            if (source == EvidenceSource.Answer)
            {
                haystackKey = AnswerTurn(turnId, hasTurnId, at);
            }
            else
            {
                if (hasTurnId)
                {
                    issues.Add(new($"{at}.turnId", $"must be null or absent when source is '{WireNames.Of(source.Value)}' (only answers have a turn)"));
                }

                haystackKey = DocKey(source.Value, at);
            }

            if (quote is not null && QuoteShapeIsValid(quote, at) && haystackKey is not null)
            {
                CheckQuote(quote, source.Value, haystackKey, at);
            }

            return issues.Count == before && quote is not null
                ? (source, turnId, new Evidence(source.Value, turnId, quote))
                : (source, turnId, null);
        }

        /// <summary>The key of a quotable answer, or null after recording why the turn cannot be quoted.</summary>
        private string? AnswerTurn(string? turnId, bool hasTurnId, string at)
        {
            if (!hasTurnId)
            {
                issues.Add(new($"{at}.turnId", "is required when source is 'answer' (the turn whose answer is quoted, e.g. p1 or q3)"));
                return null;
            }

            if (turnId is null)
            {
                return null;
            }

            if (phase == TurnPhase.Pitch && turnId != SessionService.PitchTurnId)
            {
                issues.Add(new($"{at}.turnId", $"a pitch evaluation can only quote {SessionService.PitchTurnId} (got '{turnId}')"));
                return null;
            }

            if (!_turns.TryGetValue(turnId, out var turn))
            {
                issues.Add(new($"{at}.turnId", $"turn '{turnId}' does not exist (quotable: {string.Join(", ", Quotable().Select(x => x.Id))})"));
                return null;
            }

            if (turn.Skipped)
            {
                issues.Add(new($"{at}.turnId", $"{turnId} was skipped: there is no answer to quote"));
                return null;
            }

            if (turn.IsOpen || turn.Answer is null)
            {
                issues.Add(new($"{at}.turnId", $"{turnId} has no answer yet"));
                return null;
            }

            return "turn:" + turnId;
        }

        private string? DocKey(EvidenceSource source, string at)
        {
            var (text, file) = Doc(source);
            if (text is null)
            {
                issues.Add(new($"{at}.source", $"the session has no {file}: quote the CV or an answer instead"));
                return null;
            }

            return "doc:" + file;
        }

        /// <summary>
        /// Length and elision rules of a quote (spec 5.5 minimum and maximum, plus the elision limits of
        /// <see cref="QuoteMatcher"/>); every failing rule is recorded. True when the quote may be matched.
        /// </summary>
        private bool QuoteShapeIsValid(string quote, string at)
        {
            var before = issues.Count;
            var meaningful = QuoteMatcher.MeaningfulLength(quote);
            if (meaningful < QuoteMatcher.MinMeaningfulChars)
            {
                issues.Add(new(
                    $"{at}.quote",
                    $"too short ({meaningful} meaningful chars, minimum {QuoteMatcher.MinMeaningfulChars}): quote a full phrase"));
            }

            var elisions = QuoteMatcher.ElisionCount(quote);
            if (elisions > 0)
            {
                if (elisions > QuoteMatcher.MaxElisions)
                {
                    issues.Add(new(
                        $"{at}.quote",
                        $"too many elisions ({elisions}, maximum {QuoteMatcher.MaxElisions}): quote a continuous passage or split it into separate evidence items"));
                }

                var tooShort = QuoteMatcher.ShortFragments(quote);
                if (tooShort.Count > 0)
                {
                    issues.Add(new(
                        $"{at}.quote",
                        $"quote fragment too short ({string.Join(", ", tooShort.Select(f => $"'{f}'"))}): each part between elisions needs at least {QuoteMatcher.MinFragmentChars} chars"));
                }
            }

            if (quote.Trim().Length > MaxQuoteChars)
            {
                issues.Add(new($"{at}.quote", $"too long ({quote.Trim().Length} > {MaxQuoteChars} chars): quote the key phrase only"));
            }

            return issues.Count == before;
        }

        private void CheckQuote(string quote, EvidenceSource source, string key, string at)
        {
            var segments = QuoteMatcher.Segments(quote);
            if (QuoteMatcher.MatchesNormalized(segments, Normalized(key)))
            {
                return;
            }

            var elsewhere = Quotable()
                .Where(t => "turn:" + t.Id != key && QuoteMatcher.MatchesNormalized(segments, Normalized("turn:" + t.Id)))
                .Select(t => t.Id)
                .ToList();
            if (source == EvidenceSource.Answer)
            {
                var turnId = key["turn:".Length..];
                if (elsewhere.Count > 0)
                {
                    issues.Add(new($"{at}.quote", $"not found in {turnId} (found in {string.Join(", ", elsewhere)})"));
                }
                else if (QuoteMatcher.MatchesNormalized(segments, TextNormalizer.ForMatch(_turns[turnId].Question)))
                {
                    issues.Add(new($"{at}.quote", $"not found in {turnId}: it is from the question; quote only the candidate's answer"));
                }
                else
                {
                    issues.Add(new(
                        $"{at}.quote",
                        $"not found in {turnId}: copy the candidate's words literally (\" ... \" may elide parts of the same answer)"));
                }

                return;
            }

            var file = key["doc:".Length..];
            issues.Add(new(
                $"{at}.quote",
                elsewhere.Count > 0
                    ? $"not found in {file} (found in answer {string.Join(", ", elsewhere)}: use source 'answer')"
                    : $"not found in {file}: copy the text literally"));
        }

        /// <summary>Answered, non-skipped turns this phase may quote: p1 for the pitch, every turn for the interview.</summary>
        private IEnumerable<Turn> Quotable() =>
            corpus.Turns.Where(t => !t.Skipped && t.Answer is not null
                && (phase == TurnPhase.Interview || t.Id == SessionService.PitchTurnId));

        private (string? Text, string File) Doc(EvidenceSource source) => source switch
        {
            EvidenceSource.Cv => (corpus.Cv, SessionStore.CvFileName),
            EvidenceSource.Jd => (corpus.Jd, SessionStore.JdFileName),
            _ => (corpus.Extras, SessionStore.ExtrasFileName),
        };

        private string Normalized(string key)
        {
            if (!_normalized.TryGetValue(key, out var text))
            {
                var raw = key.StartsWith("turn:", StringComparison.Ordinal)
                    ? _turns[key["turn:".Length..]].Answer ?? string.Empty
                    : key["doc:".Length..] switch
                    {
                        SessionStore.CvFileName => corpus.Cv,
                        SessionStore.JdFileName => corpus.Jd ?? string.Empty,
                        _ => corpus.Extras ?? string.Empty,
                    };
                text = TextNormalizer.ForMatch(raw);
                _normalized[key] = text;
            }

            return text;
        }

        // ---------- primitives ----------

        private List<T>? Items<T>(JsonElement array, string at, int min, int max, Func<JsonElement, string, T?> parse)
            where T : class
        {
            if (array.ValueKind != JsonValueKind.Array)
            {
                issues.Add(new(at, "must be an array"));
                return null;
            }

            var before = issues.Count;
            var count = array.GetArrayLength();
            if (count < min || count > max)
            {
                issues.Add(new(at, max == int.MaxValue
                    ? $"needs at least {min} item(s) (got {count})"
                    : $"must have {min}-{max} items (got {count})"));
            }

            var list = new List<T>();
            var index = 0;
            foreach (var item in array.EnumerateArray())
            {
                if (parse(item, $"{at}[{index}]") is { } parsed)
                {
                    list.Add(parsed);
                }

                index++;
            }

            return issues.Count == before ? list : null;
        }

        private bool Object(JsonElement item, string at, IReadOnlyList<string> known)
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new(at, $"must be an object with {string.Join(", ", known)}"));
                return false;
            }

            Properties(item, at, known);
            return true;
        }

        private void Properties(JsonElement obj, string at, IReadOnlyList<string> known)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in obj.EnumerateObject())
            {
                var path = at == "$" ? property.Name : $"{at}.{property.Name}";
                if (!known.Contains(property.Name, StringComparer.Ordinal))
                {
                    var hint = at == "$" && property.Name is "total" or "score" or "combined" or "points"
                        ? " (scores are computed by the CLI; never send them)"
                        : string.Empty;
                    issues.Add(new(path, $"unknown property{hint} (allowed: {string.Join(", ", known)})"));
                }
                else if (!seen.Add(property.Name))
                {
                    issues.Add(new(path, "duplicate property"));
                }
            }
        }

        private void Expect(JsonElement root, string name, string expected, string why)
        {
            if (!root.TryGetProperty(name, out var value))
            {
                return;
            }

            if (value.ValueKind != JsonValueKind.String || value.GetString() != expected)
            {
                issues.Add(new(name, $"must be '{expected}' ({why}; got {value.GetRawText()})"));
            }
        }

        private string? Str(JsonElement obj, string at, string name)
        {
            if (!obj.TryGetProperty(name, out var value))
            {
                issues.Add(new($"{at}.{name}", "is required"));
                return null;
            }

            if (value.ValueKind != JsonValueKind.String)
            {
                issues.Add(new($"{at}.{name}", $"must be a string (got {value.ValueKind.ToString().ToLowerInvariant()})"));
                return null;
            }

            return value.GetString();
        }

        /// <summary>A required string of 1..max characters, not blank.</summary>
        private string? Text(JsonElement obj, string at, string name, int max)
        {
            var path = at == "$" ? name : $"{at}.{name}";
            if (!obj.TryGetProperty(name, out var value))
            {
                issues.Add(new(path, "is required"));
                return null;
            }

            if (value.ValueKind != JsonValueKind.String)
            {
                issues.Add(new(path, "must be a string"));
                return null;
            }

            var text = value.GetString()!;
            var length = text.Trim().Length;
            if (length == 0 || length > max)
            {
                issues.Add(new(path, $"must be 1-{max} non-blank characters (got {length})"));
                return null;
            }

            return text;
        }

        private int? Score(JsonElement obj, string at, string name, int min, int max)
        {
            var path = $"{at}.{name}";
            if (!obj.TryGetProperty(name, out var value))
            {
                issues.Add(new(path, $"is required (an integer {min}-{max})"));
                return null;
            }

            if (!IsInt(value, out var score))
            {
                issues.Add(new(path, $"not an integer: must be an integer {min}-{max} (got {value.GetRawText()})"));
                return null;
            }

            if (score < min || score > max)
            {
                issues.Add(new(path, $"out of range: must be an integer {min}-{max} (got {score})"));
                return null;
            }

            return score;
        }

        private TEnum? EnumValue<TEnum>(JsonElement obj, string at, string name, IReadOnlyList<string> names)
            where TEnum : struct, System.Enum
        {
            var text = Str(obj, at, name);
            if (text is null)
            {
                return null;
            }

            var index = names.ToList().IndexOf(text);
            if (index < 0)
            {
                issues.Add(new($"{at}.{name}", $"must be one of {string.Join(", ", names)} (got '{text}')"));
                return null;
            }

            return (TEnum)(object)index;
        }

        private static bool IsInt(JsonElement element, out int value)
        {
            value = 0;
            return element.ValueKind == JsonValueKind.Number
                && int.TryParse(element.GetRawText(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }
    }
}
