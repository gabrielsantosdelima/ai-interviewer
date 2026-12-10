using Interviewer.Core.Budget;
using Interviewer.Core.Json;
using Interviewer.Core.Rubric;
using Interviewer.Core.Sessions;
using Interviewer.Core.Workspace;

namespace Interviewer.Core.Reports;

/// <summary>Result of `report`: where report.md was written and its content.</summary>
public sealed record ReportResult(string Path, string Content);

/// <summary>Loads a session's saved data, renders report.md and writes it atomically.</summary>
public sealed class ReportService(WorkspacePaths paths, TimeProvider clock)
{
    public const string ReportFileName = "report.md";

    private readonly SessionStore _store = new(paths);

    public string ReportPath(string id) => _store.FilePath(id, ReportFileName);

    /// <summary>Renders and writes the report; no evaluation yet is a <see cref="BlockedException"/> (exit 4).</summary>
    public ReportResult Generate(string id)
    {
        var session = _store.Load(id);
        var pitch = _store.LoadEvaluation(id, TurnPhase.Pitch);
        var interview = _store.LoadEvaluation(id, TurnPhase.Interview);
        if (pitch is null && interview is null)
        {
            throw new BlockedException(
                $"session {id} has no evaluation yet: run `interviewer eval submit {id} --phase pitch <file>` first");
        }

        var turns = _store.LoadTranscript(id);
        var plan = _store.LoadPlan(id);
        var budget = BudgetCalculator.Compute(session, turns, plan, clock.GetUtcNow());
        var previous = HistoryService.PreviousCompleted(_store.List(), session);
        var data = new ReportData(session, turns, plan, pitch, interview, RubricLoader.LoadEmbedded(), budget, previous, clock.LocalTimeZone);

        var content = ReportRenderer.Render(data);
        var path = ReportPath(id);
        AtomicFile.WriteAllText(path, content);
        return new ReportResult(path, content);
    }
}
