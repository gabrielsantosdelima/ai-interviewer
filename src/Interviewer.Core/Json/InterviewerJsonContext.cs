using System.Text.Json.Serialization;
using Interviewer.Core.Cv;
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
internal sealed partial class InterviewerJsonContext : JsonSerializerContext;
