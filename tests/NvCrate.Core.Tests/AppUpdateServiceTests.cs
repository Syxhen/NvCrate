using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using NvCrate.Core.Models;
using NvCrate.Core.Services;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class AppUpdateServiceTests
{
    [Theory]
    [InlineData("v1.0.0", 1, 0, 0)]
    [InlineData("1.2.3", 1, 2, 3)]
    [InlineData("V2.4.1-rc.1", 2, 4, 1)]
    [InlineData("v3.1", 3, 1, 0)]
    public void TryParseSemVer_ParsesValidTags(string tag, int major, int minor, int build)
    {
        bool parsed = AppUpdateService.TryParseSemVer(tag, out Version? version);
        Assert.True(parsed);
        Assert.Equal(new Version(major, minor, build), version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nightly")]
    public void TryParseSemVer_RejectsInvalidTags(string? tag)
    {
        bool parsed = AppUpdateService.TryParseSemVer(tag, out Version? version);
        Assert.False(parsed);
        Assert.Null(version);
    }

    [Fact]
    public void IsNewerVersion_ComparesMajorMinorBuild()
    {
        Assert.True(AppUpdateService.IsNewerVersion(new Version(1, 0, 0), new Version(1, 0, 1)));
        Assert.True(AppUpdateService.IsNewerVersion(new Version(1, 0, 0), new Version(1, 1, 0)));
        Assert.False(AppUpdateService.IsNewerVersion(new Version(1, 0, 0), new Version(1, 0, 0)));
        Assert.False(AppUpdateService.IsNewerVersion(new Version(1, 2, 0), new Version(1, 1, 9)));
    }

    [Fact]
    public void ParseLatestReleaseJson_SelectsMatchingArchitectureAndChecksums()
    {
        const string json = """
            {
              "tag_name": "v1.2.0",
              "draft": false,
              "prerelease": false,
              "html_url": "https://github.com/Syxhen/NvCrate/releases/tag/v1.2.0",
              "body": "Release notes",
              "published_at": "2026-12-20T12:00:00Z",
              "assets": [
                {
                  "name": "NvCrate-v1.2.0-win-x64-setup.exe",
                  "browser_download_url": "https://example.invalid/x64-setup.exe",
                  "size": 100
                },
                {
                  "name": "NvCrate-v1.2.0-win-x64-portable.zip",
                  "browser_download_url": "https://example.invalid/x64-portable.zip",
                  "size": 200
                },
                {
                  "name": "NvCrate-v1.2.0-win-arm64-portable.zip",
                  "browser_download_url": "https://example.invalid/arm64-portable.zip",
                  "size": 210
                },
                {
                  "name": "SHA256SUMS.txt",
                  "browser_download_url": "https://example.invalid/SHA256SUMS.txt",
                  "size": 50
                }
              ]
            }
            """;

        AppReleaseInfo? x64 = AppUpdateService.ParseLatestReleaseJson(json, "win-x64");
        Assert.NotNull(x64);
        Assert.Equal("v1.2.0", x64.TagName);
        Assert.Equal(new Version(1, 2, 0), x64.Version);
        Assert.Equal("NvCrate-v1.2.0-win-x64-portable.zip", x64.PortableAssetName);
        Assert.Equal("https://example.invalid/SHA256SUMS.txt", x64.ChecksumsAssetUrl);

        AppReleaseInfo? arm64 = AppUpdateService.ParseLatestReleaseJson(json, "win-arm64");
        Assert.NotNull(arm64);
        Assert.Equal("NvCrate-v1.2.0-win-arm64-portable.zip", arm64.PortableAssetName);
        Assert.Equal(210, arm64.PortableAssetSize);
    }

    [Fact]
    public void ParseLatestReleaseJson_IgnoresPrereleaseAndDraft()
    {
        const string prereleaseJson = """
            {
              "tag_name": "v1.3.0-beta.1",
              "draft": false,
              "prerelease": true,
              "assets": [
                { "name": "NvCrate-v1.3.0-beta.1-win-x64-portable.zip", "browser_download_url": "https://example.invalid/a.zip", "size": 10 }
              ]
            }
            """;

        Assert.Null(AppUpdateService.ParseLatestReleaseJson(prereleaseJson, "win-x64"));
    }

    [Fact]
    public void ParseExpectedSha256_MatchesFileCaseInsensitively()
    {
        string hash = new('a', 64);
        string sums = $"{hash}  NvCrate-v1.2.0-win-x64-portable.zip\n{new string('b', 64)}  NvCrate-v1.2.0-win-arm64-portable.zip\n";

        Assert.Equal(hash, AppUpdateService.ParseExpectedSha256(sums, "nvcrate-v1.2.0-win-x64-portable.zip"));
        Assert.Null(AppUpdateService.ParseExpectedSha256(sums, "missing.zip"));
    }

    [Fact]
    public async Task DownloadAndVerifyArchiveAsync_VerifiesSha256AndRejectsTampering()
    {
        byte[] payload = Encoding.UTF8.GetBytes("test-zip-bytes");
        string goodHash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        string badHash = new('0', 64);

        string tempDir = Path.Combine(Path.GetTempPath(), $"nvcrate_upd_test_{Guid.NewGuid():N}");
        try
        {
            var goodHandler = new StubHttpHandler(new Dictionary<string, byte[]>
            {
                ["https://example.invalid/app.zip"] = payload,
                ["https://example.invalid/SHA256SUMS.txt"] = Encoding.UTF8.GetBytes($"{goodHash}  NvCrate-v1.2.0-win-x64-portable.zip\n")
            });
            using var goodHttp = new HttpClient(goodHandler);
            var service = new AppUpdateService(goodHttp);

            var release = new AppReleaseInfo(
                "v1.2.0",
                new Version(1, 2, 0),
                "https://example.invalid/release",
                string.Empty,
                null,
                "NvCrate-v1.2.0-win-x64-portable.zip",
                "https://example.invalid/app.zip",
                payload.Length,
                "https://example.invalid/SHA256SUMS.txt");

            string verifiedPath = await service.DownloadAndVerifyArchiveAsync(release, tempDir);
            Assert.True(File.Exists(verifiedPath));

            var badHandler = new StubHttpHandler(new Dictionary<string, byte[]>
            {
                ["https://example.invalid/app.zip"] = payload,
                ["https://example.invalid/SHA256SUMS.txt"] = Encoding.UTF8.GetBytes($"{badHash}  NvCrate-v1.2.0-win-x64-portable.zip\n")
            });
            using var badHttp = new HttpClient(badHandler);
            var badService = new AppUpdateService(badHttp);

            string badDir = Path.Combine(tempDir, "bad");
            await Assert.ThrowsAsync<InvalidDataException>(() => badService.DownloadAndVerifyArchiveAsync(release, badDir));
            Assert.False(File.Exists(Path.Combine(badDir, release.PortableAssetName)));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractArchiveSafely_ExtractsValidFilesAndRejectsZipSlip()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"nvcrate_zip_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var installer = new AppUpdateInstaller();
            Assert.True(installer.IsDirectoryWritable(tempDir));

            string goodZip = Path.Combine(tempDir, "good.zip");
            using (ZipArchive archive = ZipFile.Open(goodZip, ZipArchiveMode.Create))
            {
                ZipArchiveEntry entry = archive.CreateEntry("Assets/test.txt");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("ok");
            }

            string extractDir = Path.Combine(tempDir, "out");
            installer.ExtractArchiveSafely(goodZip, extractDir);
            Assert.Equal("ok", File.ReadAllText(Path.Combine(extractDir, "Assets", "test.txt")));

            string badZip = Path.Combine(tempDir, "bad.zip");
            using (ZipArchive archive = ZipFile.Open(badZip, ZipArchiveMode.Create))
            {
                ZipArchiveEntry entry = archive.CreateEntry("../escape.txt");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("nope");
            }

            Assert.Throws<InvalidDataException>(() => installer.ExtractArchiveSafely(badZip, Path.Combine(tempDir, "bad_out")));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private sealed class StubHttpHandler(Dictionary<string, byte[]> responses) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string url = request.RequestUri?.ToString() ?? string.Empty;
            if (responses.TryGetValue(url, out byte[]? data))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(data)
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}

