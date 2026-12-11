using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Interviewer.Core.Cv;
using Interviewer.Core.Json;
using Interviewer.Core.Reports;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;
using Interviewer.Web.Dtos;

namespace Interviewer.Web.Json;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(ApiProblem))]
[JsonSerializable(typeof(HealthResponse))]
[JsonSerializable(typeof(IReadOnlyList<DoctorItem>))]
[JsonSerializable(typeof(WorkspaceInitResponse))]
[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(CvResponse))]
[JsonSerializable(typeof(CvImportResult))]
[JsonSerializable(typeof(TextRequest))]
[JsonSerializable(typeof(CreateSessionRequest))]
[JsonSerializable(typeof(IReadOnlyList<SessionSummary>))]
[JsonSerializable(typeof(SessionState))]
[JsonSerializable(typeof(SessionEnvelope))]
[JsonSerializable(typeof(DocResponse))]
[JsonSerializable(typeof(IReadOnlyList<Turn>))]
[JsonSerializable(typeof(InterviewPlan))]
[JsonSerializable(typeof(TurnEnvelope))]
[JsonSerializable(typeof(AnswerRequest))]
[JsonSerializable(typeof(AnswerResponse))]
[JsonSerializable(typeof(EvaluationView))]
[JsonSerializable(typeof(ReportResult))]
[JsonSerializable(typeof(HistoryResponse))]
[JsonSerializable(typeof(ScoringRubric))]
[JsonSerializable(typeof(RubricPhaseResponse))]
[JsonSerializable(typeof(JobAccepted))]
[JsonSerializable(typeof(EvaluateRequest))]
[JsonSerializable(typeof(JobView))]
[JsonSerializable(typeof(StatusEvent))]
[JsonSerializable(typeof(QuestionEvent))]
[JsonSerializable(typeof(PlanEvent))]
[JsonSerializable(typeof(ResultEvent))]
[JsonSerializable(typeof(ErrorEvent))]
[JsonSerializable(typeof(StopResponse))]
internal sealed partial class WebJsonContext : JsonSerializerContext;

/// <summary>The one set of serializer options of the HTTP API: camelCase, snake_case enums, Core timestamps, unknown members rejected.</summary>
public static class WebJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    public static JsonTypeInfo<T> Info<T>() => (JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T));

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            TypeInfoResolver = WebJsonContext.Default,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
        options.Converters.Add(new UtcTimestampConverter());
        options.MakeReadOnly();
        return options;
    }
}
