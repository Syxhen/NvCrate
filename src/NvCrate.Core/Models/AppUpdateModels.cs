namespace NvCrate.Core.Models;

public enum AppUpdateCheckInterval
{
    Manual = 0,
    EveryHour = 1,
    Every12Hours = 2,
    EveryDay = 3,
    EveryWeek = 4
}

public sealed record AppReleaseInfo(
    string TagName,
    Version Version,
    string HtmlUrl,
    string ReleaseNotes,
    DateTimeOffset? PublishedAtUtc,
    string PortableAssetName,
    string PortableAssetUrl,
    long PortableAssetSize,
    string? ChecksumsAssetUrl);

public sealed record AppUpdateCheckResult(
    bool IsUpdateAvailable,
    Version CurrentVersion,
    AppReleaseInfo? LatestRelease,
    bool NoPublishedRelease = false,
    string? ErrorMessage = null);

public sealed record AppUpdateProgress(
    string Stage,
    double Percent);

