using System.Globalization;
using NvCrate.Core.Configuration;
using NvCrate.Core.Models;
using NvCrate.Core.Parsing;

namespace NvCrate.Core.Services;

public interface INgxSyncService
{
    Task<SyncExecutionResult> SyncAsync(
        IReadOnlyList<NgxComponentAudit> selectedComponents,
        string modelsRootPath,
        bool createBackupFirst = true,
        IProgress<SyncProgressReport>? progress = null,
        string? backupReason = null,
        CancellationToken cancellationToken = default);
}

public sealed class NgxSyncService : INgxSyncService
{
    private readonly INgxOtaClient _otaClient;
    private readonly INgxBackupService _backupService;
    private readonly NgxUpdaterOptions _options;

    public NgxSyncService(
        INgxOtaClient otaClient,
        INgxBackupService backupService,
        NgxUpdaterOptions? options = null)
    {
        _otaClient = otaClient;
        _backupService = backupService;
        _options = options ?? NgxUpdaterOptions.Default;
    }

    public async Task<SyncExecutionResult> SyncAsync(
        IReadOnlyList<NgxComponentAudit> selectedComponents,
        string modelsRootPath,
        bool createBackupFirst = true,
        IProgress<SyncProgressReport>? progress = null,
        string? backupReason = null,
        CancellationToken cancellationToken = default)
    {
        List<PlannedPayloadDownload> plan = selectedComponents
            .Where(c => c.CanSync)
            .SelectMany(c => c.PendingDownloads)
            .GroupBy(p => p.Payload.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        if (plan.Count == 0)
        {
            return new SyncExecutionResult(true, null, 0, 0, [], null);
        }

        string stagingRoot = Path.Combine(
            Path.GetTempPath(),
            "NvCrate",
            "staging-" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(stagingRoot);

        var outcomes = new List<SyncItemOutcome>();
        var plannedInstallFiles = new List<(string StagedPath, string TargetRelativePath)>();
        var configUpdates = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        int extractedChildCount = 0;

        try
        {
            for (int i = 0; i < plan.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PlannedPayloadDownload item = plan[i];
                int index = i;

                var itemProgress = new Progress<double>(fraction =>
                {
                    progress?.Report(new SyncProgressReport(
                        index,
                        plan.Count,
                        item.ModelName,
                        item.Payload.FileName,
                        "StageDownloading",
                        fraction));
                });

                string downloadFile = Path.Combine(stagingRoot, "downloads", $"{i:D3}_{item.Payload.FileName}");
                try
                {
                    DownloadedPayloadResult downloaded = await _otaClient
                        .DownloadPayloadAsync(item.Payload, downloadFile, itemProgress, cancellationToken)
                        .ConfigureAwait(false);

                    progress?.Report(new SyncProgressReport(
                        i,
                        plan.Count,
                        item.ModelName,
                        item.Payload.FileName,
                        "StageExtracting",
                        1d));

                    int children = NgxPackageExtractor.StagePayloadForInstall(
                        item,
                        downloaded.FilePath,
                        Path.Combine(stagingRoot, "extracted", i.ToString("D3", CultureInfo.InvariantCulture)),
                        plannedInstallFiles,
                        configUpdates,
                        _options);

                    extractedChildCount += children;
                    outcomes.Add(new SyncItemOutcome(
                        item.ModelName,
                        item.Payload.FileName,
                        true,
                        downloaded.Sha256Verified,
                        downloaded.Md5Verified,
                        null));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    outcomes.Add(new SyncItemOutcome(
                        item.ModelName,
                        item.Payload.FileName,
                        false,
                        false,
                        false,
                        ex.Message));
                }
            }

            if (plannedInstallFiles.Count == 0)
            {
                string? firstError = outcomes.FirstOrDefault(o => !o.Succeeded)?.ErrorMessage;
                return new SyncExecutionResult(false, null, 0, 0, outcomes, firstError);
            }

            string? backupId = null;
            if (createBackupFirst)
            {
                progress?.Report(new SyncProgressReport(
                    plan.Count,
                    plan.Count,
                    "backup",
                    "nvngx_config.txt",
                    "StageBackingUp",
                    0.5));

                string snapshotReason = string.IsNullOrWhiteSpace(backupReason)
                    ? "Pre-sync backup"
                    : backupReason;

                NgxBackupSnapshot backup = await _backupService
                    .CreateBackupAsync(
                        modelsRootPath,
                        plannedInstallFiles.Select(f => f.TargetRelativePath),
                        snapshotReason,
                        cancellationToken)
                    .ConfigureAwait(false);
                backupId = backup.Id;
            }

            progress?.Report(new SyncProgressReport(
                plan.Count,
                plan.Count,
                "install",
                string.Empty,
                "StageInstalling",
                0.75));

            Directory.CreateDirectory(modelsRootPath);
            int writtenCount = 0;

            foreach ((string stagedPath, string targetRel) in plannedInstallFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string destPath = Path.Combine(modelsRootPath, targetRel);
                string? destDir = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(destDir))
                {
                    Directory.CreateDirectory(destDir);
                }

                string tempSibling = destPath + ".tmp";
                File.Copy(stagedPath, tempSibling, overwrite: true);
                File.Move(tempSibling, destPath, overwrite: true);
                writtenCount++;
            }

            if (configUpdates.Count > 0)
            {
                string configPath = Path.Combine(modelsRootPath, "nvngx_config.txt");
                string existing = File.Exists(configPath)
                    ? await File.ReadAllTextAsync(configPath, cancellationToken).ConfigureAwait(false)
                    : string.Empty;

                var readOnlyUpdates = configUpdates.ToDictionary(
                    kvp => kvp.Key,
                    kvp => (IReadOnlyDictionary<string, string>)kvp.Value,
                    StringComparer.OrdinalIgnoreCase);

                string merged = NgxConfigIniParser.MergeNonDestructive(existing, readOnlyUpdates);
                string tempConfig = configPath + ".tmp";
                await File.WriteAllTextAsync(tempConfig, merged, cancellationToken).ConfigureAwait(false);
                File.Move(tempConfig, configPath, overwrite: true);
            }

            bool allSucceeded = outcomes.All(o => o.Succeeded);
            return new SyncExecutionResult(
                allSucceeded,
                backupId,
                writtenCount,
                extractedChildCount,
                outcomes,
                allSucceeded ? null : outcomes.FirstOrDefault(o => !o.Succeeded)?.ErrorMessage);
        }
        finally
        {
            TryDeleteDirectory(stagingRoot);
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup errors.
        }
    }
}
