namespace Interviewer.Core;

/// <summary>Expected failure that maps to a process exit code.</summary>
public class InterviewerException(string message, int exitCode = ExitCodes.Error) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}

/// <summary>Invalid argument, option, id or unsupported format (exit 2).</summary>
public sealed class UsageException(string message) : InterviewerException(message, ExitCodes.Usage);

/// <summary>A validation or phase guard failed (exit 4); details are one issue per line.</summary>
public sealed class BlockedException(string message, IReadOnlyList<string>? details = null)
    : InterviewerException(message, ExitCodes.Blocked)
{
    public IReadOnlyList<string> Details { get; } = details ?? [];
}
