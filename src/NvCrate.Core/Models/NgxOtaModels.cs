using NvCrate.Core.Configuration;

namespace NvCrate.Core.Models;

public sealed record NgxPayloadEntry(
    string NamespaceId,
    string Key,
    string ModelName,
    NgxVersion Version,
    string VersionFolder,
    string FileName,
    long Size,
    string ETag,
    DateTimeOffset LastModified,
    string? ArchPrefix,
    string? AppId,
    bool IsWindowsMixed,
    bool IsLinux,
    bool IsZip,
    bool IsSha256Sidecar,
    string? Sha256SidecarKey)
{
    public string DownloadUrl => GetDownloadUrl(NgxUpdaterOptions.Default.OtaBaseUri);
    public string? Sha256Url => GetSha256Url(NgxUpdaterOptions.Default.OtaBaseUri);

    public string GetDownloadUrl(Uri baseEndpoint) => new Uri(baseEndpoint, Key).AbsoluteUri;

    public string? GetSha256Url(Uri baseEndpoint) =>
        Sha256SidecarKey is null ? null : new Uri(baseEndpoint, Sha256SidecarKey).AbsoluteUri;

    // Single-part S3 ETags are 32-char lowercase hex MD5 digests without a "-N" multipart suffix.
    public bool HasSinglePartMd5ETag => ETag.Length == 32 && !ETag.Contains('-', StringComparison.Ordinal);
}

public sealed record NgxPackageRule(
    string TargetModel,
    NgxVersion Version,
    string Extension,
    string SourceFileName);

public sealed record NgxNamespaceSummary(
    string NamespaceId,
    DateTimeOffset LatestTimestamp,
    int ObjectCount,
    int ModelCount,
    bool HasServerConfig);

public sealed record NgxOtaCatalog(
    string ActiveNamespaceId,
    IReadOnlyList<NgxNamespaceSummary> AvailableNamespaces,
    IReadOnlyDictionary<string, IReadOnlyList<NgxPayloadEntry>> PayloadsByModel,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, NgxVersion>> ServerConfigVersions,
    IReadOnlyDictionary<string, Version> MinDriverVersions,
    DateTimeOffset FetchedAtUtc);

