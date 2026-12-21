namespace NvCrate.Core.Models;

public enum ShaderCacheKind
{
    NvidiaDxCache,
    NvidiaGlCache,
    NvidiaComputeCache,
    NvidiaPerDriverDxCache,
    WindowsDirectXCache,
    NvidiaLegacyProgramDataCache
}

public sealed record ShaderCacheDescriptor(
    ShaderCacheKind Kind,
    string Id,
    string FolderPath,
    bool RequiresElevation);

public sealed record ShaderCacheLocation(
    ShaderCacheKind Kind,
    string Id,
    string FolderPath,
    bool RequiresElevation,
    bool Exists,
    int FileCount,
    long TotalBytes,
    DateTimeOffset? LastModifiedUtc);

public sealed record ShaderCacheCleanupResult(
    int DeletedFiles,
    int SkippedLockedFiles,
    long FreedBytes,
    IReadOnlyList<string> ClearedCacheIds,
    IReadOnlyList<string> Warnings);

