using NvCrate.Core.Configuration;
using NvCrate.Core.Models;
using NvCrate.Core.Parsing;

namespace NvCrate.Core.Services;

public interface INgxAuditEngine
{
    IReadOnlyList<NgxComponentAudit> Audit(
        LocalNgxSnapshot local,
        NgxOtaCatalog catalog,
        DriverNgxInfo driverInfo,
        bool includeAllLegacyAppIds = false);
}

public sealed class NgxAuditEngine : INgxAuditEngine
{
    private readonly NgxUpdaterOptions _options;

    public NgxAuditEngine(NgxUpdaterOptions? options = null)
    {
        _options = options ?? NgxUpdaterOptions.Default;
    }

    public IReadOnlyList<NgxComponentAudit> Audit(
        LocalNgxSnapshot local,
        NgxOtaCatalog catalog,
        DriverNgxInfo driverInfo,
        bool includeAllLegacyAppIds = false)
    {
        var allModelNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in local.Models.Keys)
        {
            allModelNames.Add(key);
        }

        foreach (string key in catalog.PayloadsByModel.Keys)
        {
            allModelNames.Add(key);
        }

        foreach (string key in catalog.ServerConfigVersions.Keys)
        {
            allModelNames.Add(key);
        }

        foreach (StreamlinePackageDefinition pkg in _options.StreamlinePackages)
        {
            if (catalog.PayloadsByModel.ContainsKey(pkg.ParentModelName))
            {
                foreach (string child in pkg.ChildModelNames)
                {
                    allModelNames.Add(child);
                }
            }
        }

        var results = new Dictionary<string, NgxComponentAudit>(StringComparer.OrdinalIgnoreCase);

        foreach (string modelName in allModelNames.Where(m => NgxModelClassifier.GetParentPackageModel(m) is null))
        {
            results[modelName] = AuditPrimaryModel(modelName, local, catalog, driverInfo, includeAllLegacyAppIds);
        }

        foreach (string modelName in allModelNames.Where(m => NgxModelClassifier.GetParentPackageModel(m) is not null))
        {
            string parentName = NgxModelClassifier.GetParentPackageModel(modelName)!;
            results.TryGetValue(parentName, out NgxComponentAudit? parentAudit);
            results[modelName] = NgxStreamlineAuditor.AuditChild(modelName, parentName, parentAudit, local);
        }

        foreach (StreamlinePackageDefinition pkg in _options.StreamlinePackages)
        {
            NgxStreamlineAuditor.PromoteParentIfChildrenNeedRepair(pkg, results, catalog, driverInfo, _options);
        }

        return results.Values
            .OrderBy(a => GetCategorySortOrder(a.Category))
            .ThenBy(a => a.ParentPackageModel is not null ? 1 : 0)
            .ThenBy(a => a.ModelName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private NgxComponentAudit AuditPrimaryModel(
        string modelName,
        LocalNgxSnapshot local,
        NgxOtaCatalog catalog,
        DriverNgxInfo driverInfo,
        bool includeAllLegacyAppIds)
    {
        NgxModelCategory category = NgxModelClassifier.Classify(modelName);
        bool isOptional = NgxModelClassifier.IsOptionalSuite(modelName);

        local.Models.TryGetValue(modelName, out LocalNgxModel? localModel);
        local.ConfiguredAppEntries.TryGetValue(modelName, out IReadOnlyDictionary<string, string>? localConfig);
        localConfig ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        catalog.PayloadsByModel.TryGetValue(modelName, out IReadOnlyList<NgxPayloadEntry>? remotePayloads);
        remotePayloads ??= [];

        catalog.ServerConfigVersions.TryGetValue(modelName, out IReadOnlyDictionary<string, NgxVersion>? serverApps);
        serverApps ??= new Dictionary<string, NgxVersion>(StringComparer.OrdinalIgnoreCase);

        catalog.MinDriverVersions.TryGetValue(modelName, out Version? minDriver);
        bool driverCompatible = minDriver is null || driverInfo.DriverVersion is null || driverInfo.DriverVersion >= minDriver;

        if (string.Equals(modelName, "config", StringComparison.OrdinalIgnoreCase))
        {
            return NgxConfigAuditor.Audit(localModel, localConfig, remotePayloads, serverApps, minDriver, driverCompatible, _options);
        }

        var diagnostics = new List<string>();
        var pending = new List<PlannedPayloadDownload>();

        if (remotePayloads.Count == 0 && serverApps.Count == 0)
        {
            return new NgxComponentAudit(
                modelName, category, NgxModelStatus.LocalOnly, isOptional, null, minDriver, driverCompatible,
                localModel, localModel?.LatestVersion, null, localConfig, serverApps, pending, diagnostics);
        }

        NgxVersion? remoteLatest = serverApps.Count > 0
            ? serverApps.Values.Max()
            : remotePayloads.Max(p => p.Version);

        bool hasEmptyLocalFiles = localModel is not null && localModel.Versions.Any(v => v.HasEmptyFiles);
        if (hasEmptyLocalFiles)
        {
            diagnostics.Add("DiagEmptyLocalFile");
        }

        var targetApps = ResolveTargetApps(localModel, localConfig, remotePayloads, serverApps, remoteLatest, driverInfo.GpuArchPrefix, includeAllLegacyAppIds);

        foreach ((string appId, NgxVersion targetVer) in targetApps)
        {
            NgxPayloadEntry? payload = NgxPayloadSelector.SelectBestPayload(
                remotePayloads,
                targetVer,
                appId,
                driverInfo.GpuArchPrefix,
                _options.DefaultFallbackArchPrefix);

            if (payload is null)
            {
                continue;
            }

            if (!NgxPayloadSelector.IsAppVersionInstalledLocally(localModel, targetVer, appId, payload))
            {
                NgxVersion? currentAppVer = NgxPayloadSelector.FindLatestLocalVersionForApp(localModel, localConfig, appId);
                string reason = localModel is null
                    ? "ReasonMissingFolder"
                    : currentAppVer is not null
                        ? "ReasonNewerVersion"
                        : "ReasonMissingPayload";

                pending.Add(new PlannedPayloadDownload(modelName, targetVer, appId, payload, reason, currentAppVer));
            }
        }

        NgxModelStatus status = ResolveStatus(driverCompatible, localModel, hasEmptyLocalFiles, pending, diagnostics);

        return new NgxComponentAudit(
            modelName,
            category,
            status,
            isOptional,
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

    private Dictionary<string, NgxVersion> ResolveTargetApps(
        LocalNgxModel? localModel,
        IReadOnlyDictionary<string, string> localConfig,
        IReadOnlyList<NgxPayloadEntry> remotePayloads,
        IReadOnlyDictionary<string, NgxVersion> serverApps,
        NgxVersion? remoteLatest,
        string gpuArchPrefix,
        bool includeAllLegacyAppIds)
    {
        var targetApps = new Dictionary<string, NgxVersion>(StringComparer.OrdinalIgnoreCase);

        if (serverApps.Count > 0)
        {
            foreach ((string appKey, NgxVersion ver) in serverApps)
            {
                string appId = NgxPayloadSelector.NormalizeAppId(appKey);
                bool isUniversal = _options.UniversalAppIds.Contains(appId);
                bool existsLocally = NgxPayloadSelector.HasLocalAppId(localModel, localConfig, appKey, appId);

                if (isUniversal || includeAllLegacyAppIds || existsLocally)
                {
                    targetApps[appId] = ver;
                }
            }
        }
        else if (remoteLatest is not null)
        {
            NgxPayloadEntry? latestPayload = NgxPayloadSelector.SelectBestPayload(
                remotePayloads,
                remoteLatest.Value,
                null,
                gpuArchPrefix,
                _options.DefaultFallbackArchPrefix);

            if (latestPayload is not null)
            {
                targetApps[latestPayload.AppId ?? _options.DefaultGenericAppId] = remoteLatest.Value;
            }
        }

        return targetApps;
    }

    private static NgxModelStatus ResolveStatus(
        bool driverCompatible,
        LocalNgxModel? localModel,
        bool hasEmptyLocalFiles,
        List<PlannedPayloadDownload> pending,
        List<string> diagnostics)
    {
        if (!driverCompatible)
        {
            diagnostics.Add("DiagDriverTooOld");
            return NgxModelStatus.DriverIncompatible;
        }

        if (localModel is null || localModel.FileCount == 0)
        {
            return NgxModelStatus.MissingLocally;
        }

        if (hasEmptyLocalFiles)
        {
            return NgxModelStatus.CorruptOrEmpty;
        }

        return pending.Count > 0 ? NgxModelStatus.UpdateAvailable : NgxModelStatus.UpToDate;
    }

    private static int GetCategorySortOrder(NgxModelCategory category) => category switch
    {
        NgxModelCategory.CoreDlss => 0,
        NgxModelCategory.Streamline => 1,
        NgxModelCategory.StreamlineOverride => 2,
        NgxModelCategory.RtxVideo => 3,
        NgxModelCategory.Configuration => 4,
        NgxModelCategory.Broadcast => 5,
        NgxModelCategory.ProjectRise => 6,
        _ => 7
    };
}
