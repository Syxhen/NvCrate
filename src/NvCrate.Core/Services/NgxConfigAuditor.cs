using NvCrate.Core.Configuration;
using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public static class NgxConfigAuditor
{
    public static NgxComponentAudit Audit(
        LocalNgxModel? localModel,
        IReadOnlyDictionary<string, string> localConfig,
        IReadOnlyList<NgxPayloadEntry> remotePayloads,
        IReadOnlyDictionary<string, NgxVersion> serverApps,
        Version? minDriver,
        bool driverCompatible,
        NgxUpdaterOptions options)
    {
        var pending = new List<PlannedPayloadDownload>();
        var diagnostics = new List<string>();
        bool hasCorrupt = false;

        foreach ((string fileName, string expectedVerFolder) in options.ExpectedConfigFiles)
        {
            NgxPayloadEntry? remote = remotePayloads.FirstOrDefault(p =>
                string.Equals(p.FileName, fileName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(p.VersionFolder, expectedVerFolder, StringComparison.Ordinal));

            if (remote is null)
            {
                continue;
            }

            LocalNgxFile? localFile = localModel?.Versions
                .Where(v => string.Equals(v.RawFolderName, expectedVerFolder, StringComparison.Ordinal))
                .SelectMany(v => v.Files)
                .FirstOrDefault(f => string.Equals(f.FileName, fileName, StringComparison.OrdinalIgnoreCase));

            if (localFile is null)
            {
                pending.Add(new PlannedPayloadDownload("config", remote.Version, null, remote, "ReasonMissingConfig"));
            }
            else if (localFile.Size == 0 && remote.Size > 0)
            {
                hasCorrupt = true;
                diagnostics.Add("DiagEmptyConfigFile");
                pending.Add(new PlannedPayloadDownload("config", remote.Version, null, remote, "ReasonEmptyConfig", remote.Version, 0));
            }
            else if (localFile.Size != remote.Size)
            {
                pending.Add(new PlannedPayloadDownload("config", remote.Version, null, remote, "ReasonConfigChanged", remote.Version, localFile.Size));
            }
        }

        NgxModelStatus status = localModel is null
            ? NgxModelStatus.MissingLocally
            : hasCorrupt
                ? NgxModelStatus.CorruptOrEmpty
                : pending.Count > 0
                    ? NgxModelStatus.UpdateAvailable
                    : NgxModelStatus.UpToDate;

        NgxVersion? remoteLatest = remotePayloads.Count > 0 ? remotePayloads.Max(p => p.Version) : null;

        return new NgxComponentAudit(
            "config",
            NgxModelCategory.Configuration,
            status,
            false,
            null,
            minDriver,
            driverCompatible,
            localModel,
            localModel?.LatestVersion,
            remoteLatest,
            localConfig,
            serverApps,
            pending,
            diagnostics);
    }
}

