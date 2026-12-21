using System.IO.Compression;
using NvCrate.Core.Models;
using NvCrate.Core.Services;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class NgxPackageExtractorTests : IDisposable
{
    private readonly string _tempRoot;

    public NgxPackageExtractorTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "NvidiaNgxExtractorTests-" + Guid.NewGuid().ToString("N")[..8]);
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
    public void StagePayloadForInstall_DirectBinary_StagesUnderModelVersionFiles()
    {
        string binPath = Path.Combine(_tempRoot, "160_E658700.bin");
        File.WriteAllText(binPath, "bin-data");

        var version = NgxVersion.FromComponents(310, 9, 16);
        var payload = new NgxPayloadEntry(
            "ns", "ns/dlss/20318480/160_E658700.bin",
            "dlss", version, "20318480", "160_E658700.bin", 8, "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            DateTimeOffset.UtcNow, "160", "E658700", false, false, false, false, null);

        var targets = new List<(string StagedPath, string TargetRelativePath)>();
        var configUpdates = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        int children = NgxPackageExtractor.StagePayloadForInstall(
            new PlannedPayloadDownload("dlss", version, "E658700", payload, "ReasonNewerVersion"),
            binPath,
            Path.Combine(_tempRoot, "extract"),
            targets,
            configUpdates);

        Assert.Equal(0, children);
        (string _, string targetRel) = Assert.Single(targets);
        Assert.Equal(Path.Combine("dlss", "versions", "20318480", "files", "160_E658700.bin"), targetRel);
        Assert.Equal("310.9.16", configUpdates["dlss"]["app_E658700"]);
    }

    [Fact]
    public void StagePayloadForInstall_SingleFileWindowsMixedZip_RenamesToArchAndAppId()
    {
        string zipPath = Path.Combine(_tempRoot, "Windows_mixed_160_B9D2F5C.zip");
        using (ZipArchive archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            ZipArchiveEntry entry = archive.CreateEntry("nvngx_dlss.bin");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("dlss-payload");
        }

        var version = NgxVersion.FromComponents(1, 2, 111);
        var payload = new NgxPayloadEntry(
            "ns", "ns/dlss/66159/Windows_mixed_160_B9D2F5C.zip",
            "dlss", version, "66159", "Windows_mixed_160_B9D2F5C.zip", 100, "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
            DateTimeOffset.UtcNow, "160", "B9D2F5C", true, false, true, false, null);

        var targets = new List<(string StagedPath, string TargetRelativePath)>();
        var configUpdates = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        int children = NgxPackageExtractor.StagePayloadForInstall(
            new PlannedPayloadDownload("dlss", version, "B9D2F5C", payload, "ReasonNewerVersion"),
            zipPath,
            Path.Combine(_tempRoot, "extract"),
            targets,
            configUpdates);

        Assert.Equal(0, children);
        (string _, string targetRel) = Assert.Single(targets);
        Assert.Equal(Path.Combine("dlss", "versions", "66159", "files", "160_B9D2F5C.bin"), targetRel);
        Assert.Equal("1.2.111", configUpdates["dlss"]["app_B9D2F5C"]);
    }
}

