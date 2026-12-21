using System.Reflection;
using System.Runtime.InteropServices;

namespace NvCrate.App.Services;

internal static class AppRuntimeInfo
{
    public static Version Version { get; } = ResolveVersion();

    public static string VersionString => $"{Version.Major}.{Version.Minor}.{Version.Build}";

    public static string VersionTag => $"v{VersionString}";

    public static string DotNetVersionString => $".NET {Environment.Version}";

    public static string RuntimeIdentifier =>
        RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? "win-arm64"
            : "win-x64";

    public static string ExecutableName
    {
        get
        {
            string? processPath = Environment.ProcessPath;
            return !string.IsNullOrWhiteSpace(processPath)
                ? Path.GetFileName(processPath)
                : "NvCrate.exe";
        }
    }

    private static Version ResolveVersion()
    {
        Version? asmVer = Assembly.GetExecutingAssembly().GetName().Version;
        return asmVer is not null
            ? new Version(asmVer.Major, asmVer.Minor, Math.Max(0, asmVer.Build))
            : new Version(1, 0, 0);
    }
}

