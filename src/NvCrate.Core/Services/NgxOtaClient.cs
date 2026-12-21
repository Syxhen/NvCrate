using System.Security.Cryptography;
using NvCrate.Core.Configuration;
using NvCrate.Core.Models;
using NvCrate.Core.Parsing;

namespace NvCrate.Core.Services;

public interface INgxOtaClient
{
    Task<NgxOtaCatalog> FetchCatalogAsync(string? preferredNamespaceId = null, CancellationToken cancellationToken = default);
    Task<DownloadedPayloadResult> DownloadPayloadAsync(
        NgxPayloadEntry payload,
        string destinationFilePath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}

public sealed record DownloadedPayloadResult(
    string FilePath,
    long BytesWritten,
    bool Sha256Verified,
    bool Md5Verified,
    string ComputedSha256);

public sealed class NgxOtaClient : INgxOtaClient
{
    private readonly HttpClient _httpClient;
    private readonly NgxUpdaterOptions _options;

    public NgxOtaClient(HttpClient httpClient, NgxUpdaterOptions? options = null)
    {
        _httpClient = httpClient;
        _options = options ?? NgxUpdaterOptions.Default;
    }

    public async Task<NgxOtaCatalog> FetchCatalogAsync(
        string? preferredNamespaceId = null,
        CancellationToken cancellationToken = default)
    {
        Uri baseUri = _options.OtaBaseUri;
        string xml = await _httpClient.GetStringAsync(baseUri, cancellationToken).ConfigureAwait(false);
        NgxS3CatalogParser.ParsedBucketResult parsed = NgxS3CatalogParser.Parse(xml, preferredNamespaceId);

        var mergedVersions = new Dictionary<string, Dictionary<string, NgxVersion>>(StringComparer.OrdinalIgnoreCase);
        var mergedMinDrivers = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(parsed.ServerConfigKey))
        {
            string baseConfig = await _httpClient
                .GetStringAsync(new Uri(baseUri, parsed.ServerConfigKey), cancellationToken)
                .ConfigureAwait(false);
            ApplyServerConfig(baseConfig, mergedVersions, mergedMinDrivers, overwriteOlderOnly: false);
        }

        // Windows_mixed_nvngx_server_config.txt can carry newer Windows-specific model revisions.
        if (!string.IsNullOrWhiteSpace(parsed.WindowsMixedServerConfigKey))
        {
            string mixedConfig = await _httpClient
                .GetStringAsync(new Uri(baseUri, parsed.WindowsMixedServerConfigKey), cancellationToken)
                .ConfigureAwait(false);
            ApplyServerConfig(mixedConfig, mergedVersions, mergedMinDrivers, overwriteOlderOnly: true);
        }

        IReadOnlyDictionary<string, IReadOnlyDictionary<string, NgxVersion>> readOnlyVersions =
            mergedVersions.ToDictionary(
                kvp => kvp.Key,
                kvp => (IReadOnlyDictionary<string, NgxVersion>)kvp.Value,
                StringComparer.OrdinalIgnoreCase);

        return new NgxOtaCatalog(
            parsed.SelectedNamespaceId,
            parsed.Namespaces,
            parsed.PayloadsByModel,
            readOnlyVersions,
            mergedMinDrivers,
            DateTimeOffset.UtcNow);
    }

    public async Task<DownloadedPayloadResult> DownloadPayloadAsync(
        NgxPayloadEntry payload,
        string destinationFilePath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Uri baseUri = _options.OtaBaseUri;
        string? expectedSha256 = null;
        string? shaUrl = payload.GetSha256Url(baseUri);

        if (shaUrl is not null)
        {
            string rawHash = await _httpClient.GetStringAsync(shaUrl, cancellationToken).ConfigureAwait(false);
            expectedSha256 = rawHash.Trim().Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        }

        string? directory = Path.GetDirectoryName(destinationFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using HttpResponseMessage response = await _httpClient
            .GetAsync(payload.GetDownloadUrl(baseUri), HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        long totalBytes = response.Content.Headers.ContentLength ?? payload.Size;
        long bytesWritten = 0;

        using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var md5 = payload.HasSinglePartMd5ETag ? IncrementalHash.CreateHash(HashAlgorithmName.MD5) : null;

        await using (Stream remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        await using (var localStream = new FileStream(
            destinationFilePath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true))
        {
            byte[] buffer = new byte[81920];
            int read;
            while ((read = await remoteStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await localStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                sha256.AppendData(buffer, 0, read);
                md5?.AppendData(buffer, 0, read);
                bytesWritten += read;

                if (totalBytes > 0)
                {
                    progress?.Report(Math.Clamp((double)bytesWritten / totalBytes, 0d, 1d));
                }
            }
        }

        string actualSha256 = Convert.ToHexStringLower(sha256.GetHashAndReset());
        bool shaVerified = false;
        if (!string.IsNullOrWhiteSpace(expectedSha256))
        {
            if (!string.Equals(actualSha256, expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteFile(destinationFilePath);
                throw new InvalidDataException(
                    $"SHA-256 verification failed for {payload.FileName}. Expected {expectedSha256}, got {actualSha256}.");
            }

            shaVerified = true;
        }

        bool md5Verified = false;
        if (md5 is not null)
        {
            string actualMd5 = Convert.ToHexStringLower(md5.GetHashAndReset());
            if (!string.Equals(actualMd5, payload.ETag, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteFile(destinationFilePath);
                throw new InvalidDataException(
                    $"MD5 ETag verification failed for {payload.FileName}. Expected {payload.ETag}, got {actualMd5}.");
            }

            md5Verified = true;
        }

        progress?.Report(1d);
        return new DownloadedPayloadResult(destinationFilePath, bytesWritten, shaVerified, md5Verified, actualSha256);
    }

    private static void ApplyServerConfig(
        string content,
        Dictionary<string, Dictionary<string, NgxVersion>> targetVersions,
        Dictionary<string, Version> targetDrivers,
        bool overwriteOlderOnly)
    {
        (Dictionary<string, Dictionary<string, NgxVersion>> parsedModels, Dictionary<string, Version> parsedDrivers) =
            NgxConfigIniParser.ParseServerConfig(content);

        foreach ((string model, Dictionary<string, NgxVersion> apps) in parsedModels)
        {
            if (!targetVersions.TryGetValue(model, out Dictionary<string, NgxVersion>? existing))
            {
                existing = new Dictionary<string, NgxVersion>(StringComparer.OrdinalIgnoreCase);
                targetVersions[model] = existing;
            }

            foreach ((string appKey, NgxVersion ver) in apps)
            {
                if (!overwriteOlderOnly || !existing.TryGetValue(appKey, out NgxVersion current) || ver > current)
                {
                    existing[appKey] = ver;
                }
            }
        }

        foreach ((string model, Version driverVer) in parsedDrivers)
        {
            if (!overwriteOlderOnly || !targetDrivers.ContainsKey(model))
            {
                targetDrivers[model] = driverVer;
            }
        }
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
        catch
        {
            // Ignore cleanup errors.
        }
    }
}
