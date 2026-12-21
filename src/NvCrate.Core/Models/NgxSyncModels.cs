namespace NvCrate.Core.Models;

public sealed record SyncProgressReport(
    int CompletedItems,
    int TotalItems,
    string CurrentModel,
    string CurrentFile,
    string StageCode,
    double CurrentItemFraction);

public sealed record SyncItemOutcome(
    string ModelName,
    string FileName,
    bool Succeeded,
    bool Sha256Verified,
    bool Md5Verified,
    string? ErrorMessage);

public sealed record SyncExecutionResult(
    bool Succeeded,
    string? BackupId,
    int UpdatedFilesCount,
    int ExtractedChildFilesCount,
    IReadOnlyList<SyncItemOutcome> Outcomes,
    string? ErrorMessage);

