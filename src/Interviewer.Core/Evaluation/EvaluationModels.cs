namespace Interviewer.Core.Evaluation;

/// <summary>One validation finding: where (a JSON path such as topics[2].id) and what.</summary>
public sealed record ValidationIssue(string Path, string Message)
{
    public override string ToString() => $"{Path}: {Message}";
}
