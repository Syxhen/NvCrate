using Microsoft.UI.Xaml.Controls;
using NvCrate.App.Services;
using NvCrate.Core.Models;
using NvCrate.Core.Services;

namespace NvCrate.App.ViewModels;

internal static class NgxAuditProjectionHelper
{
    public static NgxOtaCatalog CreateEmptyCatalog() => new(
        string.Empty,
        [],
        new Dictionary<string, IReadOnlyList<NgxPayloadEntry>>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, IReadOnlyDictionary<string, NgxVersion>>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase),
        DateTimeOffset.UtcNow);

    public static (string Message, InfoBarSeverity Severity) FormatSyncOutcome(
        SyncExecutionResult result,
        ILocalizationService loc)
    {
        if (result.Succeeded)
        {
            string msg = result.BackupId is not null
                ? loc.Format("StatusSyncSucceeded", result.UpdatedFilesCount, result.ExtractedChildFilesCount, result.BackupId)
                : loc.Format("StatusSyncSucceededNoBackup", result.UpdatedFilesCount, result.ExtractedChildFilesCount);
            return (msg, InfoBarSeverity.Success);
        }

        return (loc.Format("StatusSyncFailed", result.ErrorMessage ?? string.Empty), InfoBarSeverity.Warning);
    }

    public static double ComputeProgressPercent(SyncProgressReport report)
    {
        double baseFrac = report.TotalItems > 0
            ? (report.CompletedItems + report.CurrentItemFraction) / report.TotalItems
            : report.CurrentItemFraction;
        return Math.Clamp(baseFrac * 100d, 0d, 100d);
    }

    public static IReadOnlyList<NgxComponentAudit> AuditCurrent(
        INgxAuditEngine auditEngine,
        LocalNgxSnapshot? localSnapshot,
        NgxOtaCatalog? otaCatalog,
        DriverNgxInfo? driverInfo,
        bool includeAllLegacyAppIds)
    {
        if (localSnapshot is null || driverInfo is null)
        {
            return [];
        }

        if (otaCatalog is not null)
        {
            return auditEngine.Audit(localSnapshot, otaCatalog, driverInfo, includeAllLegacyAppIds);
        }

        return auditEngine.Audit(localSnapshot, CreateEmptyCatalog(), driverInfo);
    }
}

