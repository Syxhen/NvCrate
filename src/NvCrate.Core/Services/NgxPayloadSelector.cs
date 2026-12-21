using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public static class NgxPayloadSelector
{
    public static NgxPayloadEntry? SelectBestPayload(
        IReadOnlyList<NgxPayloadEntry> payloads,
        NgxVersion version,
        string? appId,
        string preferredArchPrefix,
        string fallbackArchPrefix = "160")
    {
        List<NgxPayloadEntry> candidates = payloads
            .Where(p => p.Version == version && !p.IsLinux && !p.IsSha256Sidecar)
            .Where(p => appId is null || string.Equals(p.AppId, appId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (candidates.Count == 0)
        {
            return null;
        }

        // Prefer matching GPU arch direct payload, then Windows_mixed, then baseline arch fallback.
        return candidates
            .OrderByDescending(p => string.Equals(p.ArchPrefix, preferredArchPrefix, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(p => !p.IsWindowsMixed)
            .ThenByDescending(p => string.Equals(p.ArchPrefix, fallbackArchPrefix, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(p => p.Sha256SidecarKey is not null)
            .FirstOrDefault();
    }

    public static bool IsAppVersionInstalledLocally(
        LocalNgxModel? localModel,
        NgxVersion targetVersion,
        string appId,
        NgxPayloadEntry remotePayload)
    {
        if (localModel is null)
        {
            return false;
        }

        LocalNgxVersion? localVer = localModel.Versions.FirstOrDefault(v => v.Version == targetVersion);
        if (localVer is null || localVer.Files.Count == 0 || localVer.HasEmptyFiles)
        {
            return false;
        }

        string token = "_" + appId;
        bool hasMatchingFile = localVer.Files.Any(f =>
            f.RelativePath.Contains(token, StringComparison.OrdinalIgnoreCase) && f.Size > 0);

        if (!hasMatchingFile)
        {
            return false;
        }

        if (!remotePayload.IsZip)
        {
            LocalNgxFile? exact = localVer.Files.FirstOrDefault(f =>
                string.Equals(f.FileName, remotePayload.FileName, StringComparison.OrdinalIgnoreCase));
            if (exact is not null && exact.Size != remotePayload.Size)
            {
                return false;
            }
        }

        return true;
    }

    public static NgxVersion? FindLatestLocalVersionForApp(
        LocalNgxModel? localModel,
        IReadOnlyDictionary<string, string> localConfig,
        string appId)
    {
        NgxVersion? best = null;
        string token = "_" + appId;

        if (localModel is not null)
        {
            foreach (LocalNgxVersion ver in localModel.Versions)
            {
                if (ver.Files.Any(f => f.RelativePath.Contains(token, StringComparison.OrdinalIgnoreCase) && f.Size > 0))
                {
                    if (best is null || ver.Version > best.Value)
                    {
                        best = ver.Version;
                    }
                }
            }
        }

        if (best is null &&
            localConfig.TryGetValue($"app_{appId}", out string? configuredText) &&
            NgxVersion.TryParseDisplay(configuredText, out NgxVersion parsedCfg) &&
            parsedCfg.RawValue > 0)
        {
            best = parsedCfg;
        }

        return best;
    }

    public static bool HasLocalAppId(
        LocalNgxModel? localModel,
        IReadOnlyDictionary<string, string> localConfig,
        string appKey,
        string appId)
    {
        if (localConfig.ContainsKey(appKey))
        {
            return true;
        }

        if (localModel is null)
        {
            return false;
        }

        string token = "_" + appId;
        return localModel.Versions.Any(v =>
            v.Files.Any(f => f.RelativePath.Contains(token, StringComparison.OrdinalIgnoreCase)));
    }

    public static string NormalizeAppId(string appKey)
    {
        return appKey.StartsWith("app_", StringComparison.OrdinalIgnoreCase)
            ? appKey[4..].ToUpperInvariant()
            : appKey.ToUpperInvariant();
    }
}

