using System.IO.Compression;
using NvCrate.Core.Models;
using NvCrate.Core.Services;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class NgxAuditAndSyncTests : IDisposable
{
    private readonly string _tempRoot;

    public NgxAuditAndSyncTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "NvCrateTests-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Audit_DetectsEmptyConfigAndPromotesStreamlineParentWhenChildMissing()
    {
        string modelsDir = Path.Combine(_tempRoot, "models");
        string emptyServerCfg = Path.Combine(modelsDir, "config", "versions", "2", "files", "nvngx_server_config.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(emptyServerCfg)!);
        await File.WriteAllBytesAsync(emptyServerCfg, []);

        // Parent sl_sdk_0 is present, but child sl_reflex_0 was deleted.
        string slPkg = Path.Combine(modelsDir, "sl_sdk_0", "versions", "134672", "files", "1B0_E658703", "nvngx_package_config.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(slPkg)!);
        await File.WriteAllTextAsync(slPkg, "sl_reflex_0, 2.14.16, .dll, sl.reflex.dll\n");

        var scanner = new LocalNgxScanner();
        LocalNgxSnapshot local = await scanner.ScanAsync(_tempRoot);

        var slVersion = NgxVersion.FromComponents(2, 14, 16);
        var cfgPayload = new NgxPayloadEntry(
            "ns", "ns/org/nvidia/team/ngx/models/config/versions/2/files/nvngx_server_config.txt",
            "config", new NgxVersion(2), "2", "nvngx_server_config.txt", 5302, "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            DateTimeOffset.UtcNow, null, null, false, false, false, false, null);
        var slPayload = new NgxPayloadEntry(
            "ns", "ns/org/nvidia/team/ngx/models/sl_sdk_0/versions/134672/files/1B0_E658703.zip",
            "sl_sdk_0", slVersion, "134672", "1B0_E658703.zip", 2288727, "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
            DateTimeOffset.UtcNow, "1B0", "E658703", false, false, true, false, null);

        var catalog = new NgxOtaCatalog(
            "ns",
            [],
            new Dictionary<string, IReadOnlyList<NgxPayloadEntry>>(StringComparer.OrdinalIgnoreCase)
            {
                ["config"] = [cfgPayload],
                ["sl_sdk_0"] = [slPayload]
            },
            new Dictionary<string, IReadOnlyDictionary<string, NgxVersion>>(StringComparer.OrdinalIgnoreCase)
            {
                ["sl_sdk_0"] = new Dictionary<string, NgxVersion> { ["app_E658703"] = slVersion }
            },
            new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase),
            DateTimeOffset.UtcNow);

        var driver = new DriverNgxInfo("NVIDIA GeForce RTX 5070 Ti", "1B0", "621.47", new Version(621, 47), null, null, [], _tempRoot, modelsDir, true);

        var engine = new NgxAuditEngine();
        IReadOnlyList<NgxComponentAudit> audited = engine.Audit(local, catalog, driver);

        NgxComponentAudit configAudit = audited.Single(a => a.ModelName == "config");
        Assert.Equal(NgxModelStatus.CorruptOrEmpty, configAudit.Status);
        PlannedPayloadDownload cfgPending = Assert.Single(configAudit.PendingDownloads);
        Assert.Equal(0L, cfgPending.LocalFileSize);

        NgxComponentAudit reflexAudit = audited.Single(a => a.ModelName == "sl_reflex_0");
        Assert.Equal(NgxModelStatus.MissingLocally, reflexAudit.Status);

        NgxComponentAudit slParentAudit = audited.Single(a => a.ModelName == "sl_sdk_0");
        Assert.Equal(NgxModelStatus.Incomplete, slParentAudit.Status);
        Assert.Single(slParentAudit.PendingDownloads);
    }

    [Fact]
    public async Task SyncAndRollback_ExtractsStreamlineChildrenPreservesUntouchedAndRollsBackCleanly()
    {
        string modelsDir = Path.Combine(_tempRoot, "models");
        string backupsDir = Path.Combine(_tempRoot, "backups");
        Directory.CreateDirectory(modelsDir);

        // Pre-existing untouched legacy file and nvngx_config.txt.
        string legacyBin = Path.Combine(modelsDir, "dlss", "versions", "65644", "files", "160_B9FEB50.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyBin)!);
        await File.WriteAllTextAsync(legacyBin, "legacy-dlss-data");

        string configPath = Path.Combine(modelsDir, "nvngx_config.txt");
        await File.WriteAllTextAsync(configPath, "[dlss]\r\napp_B9FEB50 = 1.0.108\r\n");

        var slVersion = NgxVersion.FromComponents(2, 14, 16);
        var slPayload = new NgxPayloadEntry(
            "ns", "ns/sl_sdk_0/134672/1B0_E658703.zip",
            "sl_sdk_0", slVersion, "134672", "1B0_E658703.zip", 1024, "cccccccccccccccccccccccccccccccc",
            DateTimeOffset.UtcNow, "1B0", "E658703", false, false, true, false, null);

        var audit = new NgxComponentAudit(
            "sl_sdk_0",
            NgxModelCategory.Streamline,
            NgxModelStatus.MissingLocally,
            false,
            null,
            null,
            true,
            null,
            null,
            slVersion,
            new Dictionary<string, string>(),
            new Dictionary<string, NgxVersion> { ["app_E658703"] = slVersion },
            [new PlannedPayloadDownload("sl_sdk_0", slVersion, "E658703", slPayload, "ReasonMissingFolder")],
            []);

        var fakeClient = new FakeOtaClient(destPath =>
        {
            using ZipArchive archive = ZipFile.Open(destPath, ZipArchiveMode.Create);
            WriteZipEntry(archive, "nvngx_package_config.txt",
                "sl_common_0, 2.14.16, .dll, sl.common.dll\n" +
                "sl_reflex_0, 2.14.16, .dll, sl.reflex.dll\n");
            WriteZipEntry(archive, "sl.common.dll", "COMMON-DLL-BYTES");
            WriteZipEntry(archive, "sl.reflex.dll", "REFLEX-DLL-BYTES");
        });

        var backupService = new NgxBackupService(backupsDir);
        var syncService = new NgxSyncService(fakeClient, backupService);

        SyncExecutionResult result = await syncService.SyncAsync([audit], modelsDir, createBackupFirst: true);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.BackupId);
        Assert.Equal(2, result.ExtractedChildFilesCount);

        // Verify untouched legacy file survived completely intact.
        Assert.True(File.Exists(legacyBin));
        Assert.Equal("legacy-dlss-data", await File.ReadAllTextAsync(legacyBin));

        // Verify Streamline package config & distributed child DLLs exist at NVIDIA's exact layout.
        string expectedCommon = Path.Combine(modelsDir, "sl_common_0", "versions", "134672", "files", "1B0_E658703.dll");
        string expectedReflex = Path.Combine(modelsDir, "sl_reflex_0", "versions", "134672", "files", "1B0_E658703.dll");
        string expectedPkgCfg = Path.Combine(modelsDir, "sl_sdk_0", "versions", "134672", "files", "1B0_E658703", "nvngx_package_config.txt");

        Assert.Equal("COMMON-DLL-BYTES", await File.ReadAllTextAsync(expectedCommon));
        Assert.Equal("REFLEX-DLL-BYTES", await File.ReadAllTextAsync(expectedReflex));
        Assert.True(File.Exists(expectedPkgCfg));

        string updatedCfg = await File.ReadAllTextAsync(configPath);
        Assert.Contains("app_B9FEB50 = 1.0.108", updatedCfg);
        Assert.Contains("[sl_common_0]", updatedCfg);
        Assert.Contains("app_E658703 = 2.14.16", updatedCfg);

        // Rollback must restore nvngx_config.txt and remove newly added files while preserving legacyBin.
        await backupService.RestoreBackupAsync(result.BackupId!, modelsDir);

        Assert.True(File.Exists(legacyBin));
        Assert.False(File.Exists(expectedCommon));
        Assert.False(File.Exists(expectedReflex));
        Assert.DoesNotContain("[sl_common_0]", await File.ReadAllTextAsync(configPath));
    }

    private static void WriteZipEntry(ZipArchive archive, string name, string text)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(text);
    }

    private sealed class FakeOtaClient(Action<string> writePayload) : INgxOtaClient
    {
        public Task<NgxOtaCatalog> FetchCatalogAsync(string? preferredNamespaceId = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<DownloadedPayloadResult> DownloadPayloadAsync(
            NgxPayloadEntry payload,
            string destinationFilePath,
            IProgress<double>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destinationFilePath)!);
            writePayload(destinationFilePath);
            progress?.Report(1d);
            return Task.FromResult(new DownloadedPayloadResult(destinationFilePath, new FileInfo(destinationFilePath).Length, true, true, "deadbeef"));
        }
    }
}

