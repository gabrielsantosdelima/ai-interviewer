namespace Interviewer.Core.Workspace;

public sealed record DoctorCheck(string Name, bool Ok, string Message, string? Fix);

public sealed record DoctorReport(bool Ok, IReadOnlyList<DoctorCheck> Checks);
