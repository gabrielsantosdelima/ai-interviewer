using System.Text.Json.Serialization;
using Interviewer.Core.Budget;
using Interviewer.Core.Cv;
using Interviewer.Core.Evaluation;
using Interviewer.Core.Reports;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;

namespace Interviewer.Core.Json;

// Always use JsonDefaults.Options: it carries the encoder and enum settings.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(BudgetConfig))]
[JsonSerializable(typeof(ScoreWeights))]
[JsonSerializable(typeof(DoctorReport))]
[JsonSerializable(typeof(CvMeta))]
[JsonSerializable(typeof(CvImportReport))]
[JsonSerializable(typeof(Session))]
[JsonSerializable(typeof(IReadOnlyList<Turn>))]
[JsonSerializable(typeof(InterviewPlan))]
[JsonSerializable(typeof(IReadOnlyList<SessionSummary>))]
[JsonSerializable(typeof(SessionShowReport))]
[JsonSerializable(typeof(DocReport))]
[JsonSerializable(typeof(PlanSetReport))]
[JsonSerializable(typeof(AskReport))]
[JsonSerializable(typeof(AnswerReport))]
[JsonSerializable(typeof(BudgetStatus))]
[JsonSerializable(typeof(ScoringRubric))]
[JsonSerializable(typeof(RubricPhase))]
[JsonSerializable(typeof(PhaseEvaluation))]
[JsonSerializable(typeof(ScoreBreakdown))]
[JsonSerializable(typeof(EvalSubmitReport))]
[JsonSerializable(typeof(IReadOnlyList<HistoryEntry>))]
internal sealed partial class InterviewerJsonContext : JsonSerializerContext;
