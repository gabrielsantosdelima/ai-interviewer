using System.Reflection;

namespace Interviewer.Core;

public static class VersionInfo
{
    // Single source of truth: <Version> in Directory.Build.props.
    public static string Current { get; } = Read();

    private static string Read()
    {
        var version = typeof(VersionInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? version[..plus] : version;
    }
}
