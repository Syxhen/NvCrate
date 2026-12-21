namespace NvCrate.Core.Models;

public sealed record PlannedPayloadDownload(
    string ModelName,
    NgxVersion TargetVersion,
    string? AppId,
    NgxPayloadEntry Payload,
    string ReasonCode,
    NgxVersion? CurrentLocalVersion = null,
    long? LocalFileSize = null);

public sealed record NgxComponentAudit(
    string ModelName,
    NgxModelCategory Category,
    NgxModelStatus Status,
    bool IsOptionalSuite,
    string? ParentPackageModel,
    Version? MinDriverVersion,
    bool IsDriverCompatible,
    LocalNgxModel? LocalModel,
    NgxVersion? LocalLatestVersion,
    NgxVersion? RemoteLatestVersion,
    IReadOnlyDictionary<string, string> LocalConfiguredApps,
    IReadOnlyDictionary<string, NgxVersion> RemoteServerApps,
    IReadOnlyList<PlannedPayloadDownload> PendingDownloads,
    IReadOnlyList<string> DiagnosticCodes)
{
    public int LocalFileCount => LocalModel?.FileCount ?? 0;
    public long LocalTotalBytes => LocalModel?.TotalBytes ?? 0;
    public long PendingDownloadBytes => PendingDownloads.Sum(p => p.Payload.Size);
    public bool CanSync => PendingDownloads.Count > 0 && IsDriverCompatible;
    public bool IsDefaultSyncTarget => !IsOptionalSuite && CanSync;
}

