namespace NvCrate.Core.Models;

public sealed record NgxBackupFileEntry(
    string RelativePath,
    bool ExistedBefore,
    long OriginalSize,
    string? BackupRelativePath);

public sealed record NgxBackupSnapshot(
    string Id,
    DateTimeOffset CreatedAtUtc,
    string Reason,
    string BackupDirectoryPath,
    IReadOnlyList<NgxBackupFileEntry> Entries,
    long TotalBytes);

