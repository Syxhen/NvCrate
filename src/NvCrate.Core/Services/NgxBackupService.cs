using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using NvCrate.Core.Configuration;
using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public interface INgxBackupService
{
    string BackupsRootPath { get; }
    Task<NgxBackupSnapshot> CreateBackupAsync(
        string modelsRootPath,
        IEnumerable<string> relativeTargetPaths,
        string reason,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<NgxBackupSnapshot>> ListBackupsAsync(CancellationToken cancellationToken = default);
    Task RestoreBackupAsync(string backupId, string modelsRootPath, CancellationToken cancellationToken = default);
    Task DeleteBackupAsync(string backupId, CancellationToken cancellationToken = default);
}

public sealed class NgxBackupService : INgxBackupService
{
    private const string ManifestFileName = "backup-manifest.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string BackupsRootPath { get; }

    public NgxBackupService(string? customBackupsRootPath = null, NgxUpdaterOptions? options = null)
    {
        NgxUpdaterOptions resolved = options ?? NgxUpdaterOptions.Default;
        BackupsRootPath = string.IsNullOrWhiteSpace(customBackupsRootPath)
            ? resolved.BackupsRootPath
            : customBackupsRootPath;
    }

    public Task<NgxBackupSnapshot> CreateBackupAsync(
        string modelsRootPath,
        IEnumerable<string> relativeTargetPaths,
        string reason,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            string id = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            string snapshotDir = Path.Combine(BackupsRootPath, id);
            string filesDir = Path.Combine(snapshotDir, "files");
            Directory.CreateDirectory(filesDir);

            var entries = new List<NgxBackupFileEntry>();
            long totalBytes = 0;

            HashSet<string> uniqueTargets = new(relativeTargetPaths, StringComparer.OrdinalIgnoreCase);
            uniqueTargets.Add("nvngx_config.txt");

            foreach (string relativePath in uniqueTargets)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string normalizedRel = relativePath.TrimStart('\\', '/');
                string sourcePath = Path.Combine(modelsRootPath, normalizedRel);

                if (File.Exists(sourcePath))
                {
                    string backupDest = Path.Combine(filesDir, normalizedRel);
                    string? parentDir = Path.GetDirectoryName(backupDest);
                    if (!string.IsNullOrEmpty(parentDir))
                    {
                        Directory.CreateDirectory(parentDir);
                    }

                    File.Copy(sourcePath, backupDest, overwrite: true);
                    long size = new FileInfo(sourcePath).Length;
                    totalBytes += size;
                    entries.Add(new NgxBackupFileEntry(normalizedRel, true, size, Path.Combine("files", normalizedRel)));
                }
                else
                {
                    entries.Add(new NgxBackupFileEntry(normalizedRel, false, 0, null));
                }
            }

            var snapshot = new NgxBackupSnapshot(
                id,
                DateTimeOffset.UtcNow,
                reason,
                snapshotDir,
                entries,
                totalBytes);

            string manifestPath = Path.Combine(snapshotDir, ManifestFileName);
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(snapshot, JsonOptions));

            return snapshot;
        }, cancellationToken);
    }

    public Task<IReadOnlyList<NgxBackupSnapshot>> ListBackupsAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (!Directory.Exists(BackupsRootPath))
            {
                return (IReadOnlyList<NgxBackupSnapshot>)[];
            }

            var results = new List<NgxBackupSnapshot>();
            foreach (string dir in Directory.EnumerateDirectories(BackupsRootPath))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string manifestPath = Path.Combine(dir, ManifestFileName);
                if (!File.Exists(manifestPath))
                {
                    continue;
                }

                try
                {
                    NgxBackupSnapshot? snap = JsonSerializer.Deserialize<NgxBackupSnapshot>(
                        File.ReadAllText(manifestPath),
                        JsonOptions);
                    if (snap is not null)
                    {
                        results.Add(snap with { BackupDirectoryPath = dir });
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[NvCrate] Skipping unreadable backup manifest '{manifestPath}': {ex.Message}");
                }
            }

            results.Sort((a, b) => b.CreatedAtUtc.CompareTo(a.CreatedAtUtc));
            return (IReadOnlyList<NgxBackupSnapshot>)results;
        }, cancellationToken);
    }

    public async Task RestoreBackupAsync(string backupId, string modelsRootPath, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<NgxBackupSnapshot> all = await ListBackupsAsync(cancellationToken).ConfigureAwait(false);
        NgxBackupSnapshot snapshot = all.FirstOrDefault(s => string.Equals(s.Id, backupId, StringComparison.OrdinalIgnoreCase))
            ?? throw new DirectoryNotFoundException($"Backup snapshot '{backupId}' was not found.");

        await Task.Run(() =>
        {
            foreach (NgxBackupFileEntry entry in snapshot.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string targetPath = Path.Combine(modelsRootPath, entry.RelativePath);

                if (entry.ExistedBefore && entry.BackupRelativePath is not null)
                {
                    string backupFile = Path.Combine(snapshot.BackupDirectoryPath, entry.BackupRelativePath);
                    if (!File.Exists(backupFile))
                    {
                        continue;
                    }

                    string? dir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    File.Copy(backupFile, targetPath, overwrite: true);
                }
                else if (!entry.ExistedBefore && File.Exists(targetPath))
                {
                    // Remove files that were newly created during the rolled-back sync.
                    File.Delete(targetPath);
                }
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    public Task DeleteBackupAsync(string backupId, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            string dir = Path.Combine(BackupsRootPath, backupId);
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }, cancellationToken);
    }
}
