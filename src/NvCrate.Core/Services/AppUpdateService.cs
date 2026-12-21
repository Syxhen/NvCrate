using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using NvCrate.Core.Configuration;
using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public interface IAppUpdateService
{
    Task<AppUpdateCheckResult> CheckForUpdateAsync(
        Version currentVersion,
        string runtimeIdentifier,
        CancellationToken ct = default);

    Task<string> DownloadAndVerifyArchiveAsync(
        AppReleaseInfo release,
        string stagingDirectory,
        IProgress<AppUpdateProgress>? progress = null,
        CancellationToken ct = default);
}

public sealed class AppUpdateService : IAppUpdateService
{
    private readonly HttpClient _httpClient;
    private readonly NgxUpdaterOptions _options;

    public AppUpdateService(HttpClient httpClient, NgxUpdaterOptions? options = null)
    {
        _httpClient = httpClient;
        _options = options ?? NgxUpdaterOptions.Default;
    }

    public async Task<AppUpdateCheckResult> CheckForUpdateAsync(
        Version currentVersion,
        string runtimeIdentifier,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(currentVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeIdentifier);

        using var request = new HttpRequestMessage(HttpMethod.Get, _options.GitHubLatestReleaseApiUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

        using HttpResponseMessage response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new AppUpdateCheckResult(false, currentVersion, null, NoPublishedRelease: true);
        }

        response.EnsureSuccessStatusCode();
        string json = await response.Content.ReadAsStringAsync(ct);
        AppReleaseInfo? release = ParseLatestReleaseJson(json, runtimeIdentifier);
        if (release is null)
        {
            return new AppUpdateCheckResult(false, currentVersion, null, NoPublishedRelease: true);
        }

        bool isNewer = IsNewerVersion(currentVersion, release.Version);
        return new AppUpdateCheckResult(isNewer, currentVersion, release);
    }

    public async Task<string> DownloadAndVerifyArchiveAsync(
        AppReleaseInfo release,
        string stagingDirectory,
        IProgress<AppUpdateProgress>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(release);
        ArgumentException.ThrowIfNullOrWhiteSpace(stagingDirectory);

        Directory.CreateDirectory(stagingDirectory);
        string safeFileName = Path.GetFileName(release.PortableAssetName);
        if (string.IsNullOrWhiteSpace(safeFileName))
        {
            throw new InvalidDataException("Release asset file name is empty.");
        }

        string zipPath = Path.Combine(stagingDirectory, safeFileName);
        progress?.Report(new AppUpdateProgress("Downloading", 0));

        using (HttpResponseMessage response = await _httpClient.GetAsync(
            release.PortableAssetUrl,
            HttpCompletionOption.ResponseHeadersRead,
            ct))
        {
            response.EnsureSuccessStatusCode();
            long? totalBytes = response.Content.Headers.ContentLength ?? (release.PortableAssetSize > 0 ? release.PortableAssetSize : null);

            await using Stream source = await response.Content.ReadAsStreamAsync(ct);
            await using FileStream destination = new(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

            byte[] buffer = new byte[81920];
            long copied = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, read), ct);
                copied += read;
                if (totalBytes is > 0)
                {
                    double pct = Math.Min(80.0, (double)copied / totalBytes.Value * 80.0);
                    progress?.Report(new AppUpdateProgress("Downloading", pct));
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(release.ChecksumsAssetUrl))
        {
            progress?.Report(new AppUpdateProgress("Verifying", 85));
            string sumsText = await _httpClient.GetStringAsync(release.ChecksumsAssetUrl, ct);
            string? expectedHash = ParseExpectedSha256(sumsText, safeFileName);
            if (!string.IsNullOrWhiteSpace(expectedHash))
            {
                string actualHash = await ComputeSha256HexAsync(zipPath, ct);
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(zipPath);
                    throw new InvalidDataException(
                        $"SHA-256 verification failed for {safeFileName}. Expected {expectedHash}, got {actualHash}.");
                }
            }
        }

        progress?.Report(new AppUpdateProgress("Verifying", 100));
        return zipPath;
    }

    internal static AppReleaseInfo? ParseLatestReleaseJson(string json, string runtimeIdentifier)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        if (root.TryGetProperty("draft", out JsonElement draftEl) && draftEl.ValueKind == JsonValueKind.True)
        {
            return null;
        }

        if (root.TryGetProperty("prerelease", out JsonElement preEl) && preEl.ValueKind == JsonValueKind.True)
        {
            return null;
        }

        string tagName = root.TryGetProperty("tag_name", out JsonElement tagEl) ? tagEl.GetString() ?? string.Empty : string.Empty;
        if (!TryParseSemVer(tagName, out Version? parsedVersion) || parsedVersion is null)
        {
            return null;
        }

        string htmlUrl = root.TryGetProperty("html_url", out JsonElement urlEl) ? urlEl.GetString() ?? string.Empty : string.Empty;
        string releaseNotes = root.TryGetProperty("body", out JsonElement bodyEl) ? bodyEl.GetString() ?? string.Empty : string.Empty;

        DateTimeOffset? publishedAt = null;
        if (root.TryGetProperty("published_at", out JsonElement pubEl)
            && pubEl.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(pubEl.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset parsedDate))
        {
            publishedAt = parsedDate.ToUniversalTime();
        }

        string? portableName = null;
        string? portableUrl = null;
        long portableSize = 0;
        string? fallbackZipName = null;
        string? fallbackZipUrl = null;
        long fallbackZipSize = 0;
        string? checksumsUrl = null;

        if (root.TryGetProperty("assets", out JsonElement assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            string preferredSuffix = $"-{runtimeIdentifier}-portable.zip";
            string fallbackToken = runtimeIdentifier;

            foreach (JsonElement asset in assetsEl.EnumerateArray())
            {
                string name = asset.TryGetProperty("name", out JsonElement nameEl) ? nameEl.GetString() ?? string.Empty : string.Empty;
                string downloadUrl = asset.TryGetProperty("browser_download_url", out JsonElement dlEl) ? dlEl.GetString() ?? string.Empty : string.Empty;
                long size = asset.TryGetProperty("size", out JsonElement sizeEl) && sizeEl.TryGetInt64(out long parsedSize) ? parsedSize : 0;

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(downloadUrl))
                {
                    continue;
                }

                if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                {
                    checksumsUrl = downloadUrl;
                }
                else if (name.EndsWith(preferredSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    portableName = name;
                    portableUrl = downloadUrl;
                    portableSize = size;
                }
                else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.Contains(fallbackToken, StringComparison.OrdinalIgnoreCase)
                    && fallbackZipName is null)
                {
                    fallbackZipName = name;
                    fallbackZipUrl = downloadUrl;
                    fallbackZipSize = size;
                }
            }
        }

        string? selectedName = portableName ?? fallbackZipName;
        string? selectedUrl = portableUrl ?? fallbackZipUrl;
        long selectedSize = portableName is not null ? portableSize : fallbackZipSize;
        if (string.IsNullOrWhiteSpace(selectedName) || string.IsNullOrWhiteSpace(selectedUrl))
        {
            return null;
        }

        return new AppReleaseInfo(
            tagName,
            parsedVersion,
            htmlUrl,
            releaseNotes.Trim(),
            publishedAt,
            selectedName,
            selectedUrl,
            selectedSize,
            checksumsUrl);
    }

    internal static bool TryParseSemVer(string? tagName, out Version? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(tagName))
        {
            return false;
        }

        string cleaned = tagName.Trim();
        if (cleaned.StartsWith('v') || cleaned.StartsWith('V'))
        {
            cleaned = cleaned[1..];
        }

        int suffixIndex = cleaned.IndexOfAny(['-', '+']);
        if (suffixIndex >= 0)
        {
            cleaned = cleaned[..suffixIndex];
        }

        if (!Version.TryParse(cleaned, out Version? parsed) || parsed is null)
        {
            return false;
        }

        version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build));
        return true;
    }

    internal static bool IsNewerVersion(Version current, Version candidate)
    {
        Version normCurrent = new(current.Major, current.Minor, Math.Max(0, current.Build));
        Version normCandidate = new(candidate.Major, candidate.Minor, Math.Max(0, candidate.Build));
        return normCandidate > normCurrent;
    }

    internal static string? ParseExpectedSha256(string sha256SumsContent, string assetFileName)
    {
        if (string.IsNullOrWhiteSpace(sha256SumsContent) || string.IsNullOrWhiteSpace(assetFileName))
        {
            return null;
        }

        using var reader = new StringReader(sha256SumsContent);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            string trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            string[] parts = trimmed.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                continue;
            }

            string hash = parts[0].Trim();
            string file = parts[^1].Trim().TrimStart('*');
            if (hash.Length == 64 && string.Equals(file, assetFileName, StringComparison.OrdinalIgnoreCase))
            {
                return hash.ToLowerInvariant();
            }
        }

        return null;
    }

    private static async Task<string> ComputeSha256HexAsync(string filePath, CancellationToken ct)
    {
        await using FileStream stream = File.OpenRead(filePath);
        byte[] digest = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvCrate] Failed to delete staged file '{path}': {ex.Message}");
        }
    }
}

