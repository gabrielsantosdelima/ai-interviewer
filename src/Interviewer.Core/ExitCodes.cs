namespace Interviewer.Core;

/// <summary>Stable process exit codes (spec 6.1).</summary>
public static class ExitCodes
{
    public const int Ok = 0;
    public const int Error = 1;
    public const int Usage = 2;
    public const int Review = 3;
    public const int Blocked = 4;
    public const int Interrupted = 130;
}
