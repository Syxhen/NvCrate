using NvCrate.Core.Configuration;
using NvCrate.Core.Models;
using NvCrate.Core.Parsing;

namespace NvCrate.Core.Services;

public static class NgxStreamlineAuditor
{
    public static NgxComponentAudit AuditChild(
        string modelName,
        string parentName,
        NgxComponentAudit? parentAudit,
        LocalNgxSnapshot local)
    {
        NgxModelCategory category = NgxModelClassifier.Classify(modelName);
        local.Models.TryGetValue(modelName, out LocalNgxModel? localModel);
        local.ConfiguredAppEntries.TryGetValue(modelName, out IReadOnlyDictionary<string, string>? localConfig);
        localConfig ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        NgxVersion? targetVer = parentAudit?.RemoteLatestVersion;
        bool driverCompatible = parentAudit?.IsDriverCompatible ?? true;
        var diagnostics = new List<string>();

        NgxModelStatus status;
        if (localModel is null || localModel.FileCount == 0)
        {
            status = NgxModelStatus.MissingLocally;
            diagnostics.Add("DiagChildProvidedByParent");
        }
        else if (localModel.Versions.Any(v => v.HasEmptyFiles))
        {
            status = NgxModelStatus.CorruptOrEmpty;
            diagnostics.Add("DiagEmptyLocalFile");
        }
        else if (targetVer is not null && (localModel.LatestVersion is null || localModel.LatestVersion < targetVer))
        {
            status = NgxModelStatus.UpdateAvailable;
            diagnostics.Add("DiagChildProvidedByParent");
        }
        else
        {
            status = NgxModelStatus.UpToDate;
        }

        return new NgxComponentAudit(
            modelName,
            category,
            status,
            false,
            parentName,
            parentAudit?.MinDriverVersion,
            driverCompatible,
            localModel,
            localModel?.LatestVersion,
            targetVer,
            localConfig,
            parentAudit?.RemoteServerApps ?? new Dictionary<string, NgxVersion>(StringComparer.OrdinalIgnoreCase),
            [],
            diagnostics);
    }

    public static void PromoteParentIfChildrenNeedRepair(
        StreamlinePackageDefinition packageDef,
        Dictionary<string, NgxComponentAudit> results,
        NgxOtaCatalog catalog,
        DriverNgxInfo driverInfo,
        NgxUpdaterOptions options)
    {
        if (!results.TryGetValue(packageDef.ParentModelName, out NgxComponentAudit? parent) ||
            parent.PendingDownloads.Count > 0)
        {
            return;
        }

        bool anyChildNeedsSync = packageDef.ChildModelNames.Any(c =>
            results.TryGetValue(c, out NgxComponentAudit? child) &&
            child.Status is NgxModelStatus.MissingLocally or NgxModelStatus.UpdateAvailable or NgxModelStatus.CorruptOrEmpty);

        if (!anyChildNeedsSync || parent.RemoteLatestVersion is null)
        {
            return;
        }

        if (!catalog.PayloadsByModel.TryGetValue(packageDef.ParentModelName, out IReadOnlyList<NgxPayloadEntry>? payloads))
        {
            return;
        }

        NgxPayloadEntry? best = NgxPayloadSelector.SelectBestPayload(
            payloads,
            parent.RemoteLatestVersion.Value,
            packageDef.DefaultAppId,
            driverInfo.GpuArchPrefix,
            options.DefaultFallbackArchPrefix);

        if (best is null)
        {
            return;
        }

        var updatedPending = new List<PlannedPayloadDownload>
        {
            new(
                packageDef.ParentModelName,
                parent.RemoteLatestVersion.Value,
                packageDef.DefaultAppId,
                best,
                "ReasonRepairStreamlineChildren")
        };

        var diags = parent.DiagnosticCodes.ToList();
        diags.Add("DiagStreamlineChildrenIncomplete");

        results[packageDef.ParentModelName] = parent with
        {
            Status = NgxModelStatus.Incomplete,
            PendingDownloads = updatedPending,
            DiagnosticCodes = diags
        };
    }
}

