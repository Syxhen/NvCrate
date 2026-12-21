using System.Text.RegularExpressions;
using NvCrate.App.Services;
using NvCrate.Core.Models;
using NvCrate.Core.Services;

namespace NvCrate.App.ViewModels;

public static partial class DisplayFormatters
{
    public static string CategoryLabel(NgxModelCategory category, ILocalizationService loc) => category switch
    {
        NgxModelCategory.CoreDlss => loc.GetString("CategoryCoreDlss"),
        NgxModelCategory.Streamline => loc.GetString("CategoryStreamline"),
        NgxModelCategory.StreamlineOverride => loc.GetString("CategoryStreamlineOverride"),
        NgxModelCategory.RtxVideo => loc.GetString("CategoryRtxVideo"),
        NgxModelCategory.Configuration => loc.GetString("CategoryConfiguration"),
        NgxModelCategory.Broadcast => loc.GetString("CategoryBroadcast"),
        NgxModelCategory.ProjectRise => loc.GetString("CategoryProjectRise"),
        _ => loc.GetString("CategoryOther")
    };

    public static string StatusLabel(NgxModelStatus status, ILocalizationService loc) => status switch
    {
        NgxModelStatus.UpToDate => loc.GetString("StatusUpToDate"),
        NgxModelStatus.UpdateAvailable => loc.GetString("StatusUpdateAvailable"),
        NgxModelStatus.MissingLocally => loc.GetString("StatusMissingLocally"),
        NgxModelStatus.CorruptOrEmpty => loc.GetString("StatusCorruptOrEmpty"),
        NgxModelStatus.Incomplete => loc.GetString("StatusIncomplete"),
        NgxModelStatus.LocalOnly => loc.GetString("StatusLocalOnly"),
        NgxModelStatus.DriverIncompatible => loc.GetString("StatusDriverIncompatible"),
        _ => status.ToString()
    };

    public static string TrustLabel(AuthenticodeTrustState state, ILocalizationService loc) => state switch
    {
        AuthenticodeTrustState.ValidNvidia => loc.GetString("TrustValidNvidia"),
        AuthenticodeTrustState.ValidOther => loc.GetString("TrustValidOther"),
        AuthenticodeTrustState.NotSigned => loc.GetString("TrustUnsigned"),
        AuthenticodeTrustState.Invalid => loc.GetString("TrustInvalid"),
        _ => loc.GetString("TrustNotChecked")
    };

    public static string StatusGlyph(NgxModelStatus status) => status switch
    {
        NgxModelStatus.UpToDate => "\uE73E",
        NgxModelStatus.UpdateAvailable => "\uE896",
        NgxModelStatus.MissingLocally => "\uE7BA",
        NgxModelStatus.CorruptOrEmpty => "\uEA39",
        NgxModelStatus.Incomplete => "\uE7BA",
        NgxModelStatus.DriverIncompatible => "\uE72E",
        _ => "\uE946"
    };

    public static string? FriendlyModelName(string modelName, ILocalizationService loc)
    {
        string key = $"ModelName_{modelName}";
        string localized = loc.GetString(key);
        return string.Equals(localized, key, StringComparison.Ordinal) ? null : localized;
    }

    public static string FriendlyArchitectureName(string? archPrefix, ILocalizationService loc) =>
        (archPrefix?.Trim().ToUpperInvariant()) switch
        {
            "1B0" => "Blackwell",
            "190" => "Ada Lovelace",
            "180" => "Hopper",
            "170" => "Ampere",
            "160" => "Turing",
            _ => loc.GetString("ArchUnknown")
        };

    public static string FriendlyAppProfileName(string appId, ILocalizationService loc) =>
        appId.Trim().ToUpperInvariant() switch
        {
            "E658703" => loc.GetString("ProfileUniversal"),
            "E658700" => loc.GetString("ProfileOverride"),
            _ => loc.Format("ProfileGameFormat", appId)
        };

    public static (string Title, string Description) DescribeScheduledTask(
        NvidiaScheduledTaskInfo task,
        ILocalizationService loc)
    {
        string baseName = NvidiaServicesAndFixesService.StripTaskGuidSuffix(task.TaskName);

        Match crashMatch = CrashReportIndexRegex().Match(baseName);
        if (crashMatch.Success)
        {
            string title = crashMatch.Groups[1].Success
                ? loc.Format("TaskTitleCrashReporterIndexedFormat", crashMatch.Groups[1].Value)
                : loc.GetString("TaskTitleCrashReporter");
            return (title, loc.GetString("TaskDescCrashReporter"));
        }

        if (baseName.StartsWith("NvTmRepOnLogon", StringComparison.OrdinalIgnoreCase))
        {
            return (loc.GetString("TaskTitleCrashReporterLogon"), loc.GetString("TaskDescCrashReporterLogon"));
        }

        if (baseName.StartsWith("NvTmMon", StringComparison.OrdinalIgnoreCase))
        {
            return (loc.GetString("TaskTitleTelemetryMonitor"), loc.GetString("TaskDescTelemetryMonitor"));
        }

        if (baseName.StartsWith("NvProfileUpdaterOnLogon", StringComparison.OrdinalIgnoreCase))
        {
            return (loc.GetString("TaskTitleProfileUpdaterLogon"), loc.GetString("TaskDescProfileUpdaterLogon"));
        }

        if (baseName.StartsWith("NvProfileUpdaterDaily", StringComparison.OrdinalIgnoreCase))
        {
            return (loc.GetString("TaskTitleProfileUpdaterDaily"), loc.GetString("TaskDescProfileUpdaterDaily"));
        }

        if (baseName.StartsWith("NvDriverUpdateCheckDaily", StringComparison.OrdinalIgnoreCase))
        {
            return (loc.GetString("TaskTitleDriverUpdateCheckDaily"), loc.GetString("TaskDescDriverUpdateCheckDaily"));
        }

        if (baseName.StartsWith("NVIDIA App SelfUpdate", StringComparison.OrdinalIgnoreCase))
        {
            return (loc.GetString("TaskTitleAppSelfUpdate"), loc.GetString("TaskDescAppSelfUpdate"));
        }

        if (baseName.StartsWith("NvNodeLauncher", StringComparison.OrdinalIgnoreCase))
        {
            return (loc.GetString("TaskTitleNodeLauncher"), loc.GetString("TaskDescNodeLauncher"));
        }

        if (baseName.StartsWith("NvBatteryBoostCheck", StringComparison.OrdinalIgnoreCase))
        {
            return (loc.GetString("TaskTitleBatteryBoostCheck"), loc.GetString("TaskDescBatteryBoostCheck"));
        }

        string humanized = HumanizeTaskName(baseName);
        return (
            string.IsNullOrWhiteSpace(humanized) ? loc.GetString("TaskTitleUnknown") : humanized,
            loc.GetString("TaskDescBackground"));
    }

    private static string HumanizeTaskName(string baseName)
    {
        string spaced = baseName.Replace('_', ' ').Trim();
        if (spaced.Length == 0)
        {
            return string.Empty;
        }

        return CamelCaseBoundaryRegex().Replace(spaced, "$1 $2");
    }

    [GeneratedRegex(@"^NvTmRep_CrashReport(\d*)", RegexOptions.IgnoreCase)]
    private static partial Regex CrashReportIndexRegex();

    [GeneratedRegex(@"([a-z0-9])([A-Z])")]
    private static partial Regex CamelCaseBoundaryRegex();
}
