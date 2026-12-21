using NvCrate.App.Services;
using NvCrate.Core.Formatting;
using NvCrate.Core.Models;

namespace NvCrate.App.ViewModels;

public sealed class ScheduledTaskRowViewModel
{
    public NvidiaScheduledTaskInfo TaskInfo { get; }
    public string DisplayTitle { get; }
    public string FullTaskPath => TaskInfo.FullTaskPath;
    public string CategoryLabel { get; }
    public string Description { get; }
    public string StatusText { get; }
    public string ActionLabel { get; }
    public bool IsEnabled => TaskInfo.IsEnabled;
    public bool IsTelemetry => TaskInfo.Category == NvidiaTaskCategory.Telemetry;

    public ScheduledTaskRowViewModel(NvidiaScheduledTaskInfo taskInfo, ILocalizationService loc)
    {
        TaskInfo = taskInfo;
        (DisplayTitle, Description) = DisplayFormatters.DescribeScheduledTask(taskInfo, loc);
        CategoryLabel = taskInfo.Category switch
        {
            NvidiaTaskCategory.Telemetry => loc.GetString("TaskCategoryTelemetry"),
            NvidiaTaskCategory.ProfileUpdater => loc.GetString("TaskCategoryProfileUpdater"),
            NvidiaTaskCategory.Updater => loc.GetString("TaskCategoryUpdater"),
            _ => loc.GetString("TaskCategoryBackground")
        };
        StatusText = taskInfo.IsEnabled
            ? loc.GetString("StateEnabled")
            : loc.GetString("StateDisabled");
        ActionLabel = taskInfo.IsEnabled
            ? loc.GetString("BtnDisable")
            : loc.GetString("BtnEnable");
    }
}

public sealed class WindowsServiceRowViewModel
{
    public NvidiaWindowsServiceInfo ServiceInfo { get; }
    public string ServiceName => ServiceInfo.ServiceName;
    public string DisplayName => ServiceInfo.DisplayName;
    public string RoleLabel { get; }
    public string RunStateText { get; }
    public string StartModeText { get; }
    public string SummaryLine { get; }
    public bool CanRestart => ServiceInfo.CanRestart;
    public bool CanToggleDisable => ServiceInfo.CanDisable;
    public bool IsDisabled => ServiceInfo.StartMode == ServiceStartModeKind.Disabled;
    public bool IsCritical => ServiceInfo.Role == NvidiaServiceRole.DisplayCritical;
    public string ToggleDisableLabel { get; }

    public WindowsServiceRowViewModel(NvidiaWindowsServiceInfo info, ILocalizationService loc)
    {
        ServiceInfo = info;
        RoleLabel = info.Role switch
        {
            NvidiaServiceRole.DisplayCritical => loc.GetString("ServiceRoleCritical"),
            NvidiaServiceRole.Telemetry => loc.GetString("ServiceRoleTelemetry"),
            NvidiaServiceRole.AppContainer => loc.GetString("ServiceRoleContainer"),
            _ => loc.GetString("ServiceRoleOther")
        };
        RunStateText = info.RunState switch
        {
            ServiceRunState.Running => loc.GetString("ServiceStateRunning"),
            ServiceRunState.Stopped => loc.GetString("ServiceStateStopped"),
            ServiceRunState.StartPending => loc.GetString("ServiceStateStartPending"),
            ServiceRunState.StopPending => loc.GetString("ServiceStateStopPending"),
            _ => loc.GetString("ServiceStateUnknown")
        };
        StartModeText = info.StartMode switch
        {
            ServiceStartModeKind.Automatic => loc.GetString("ServiceStartAuto"),
            ServiceStartModeKind.Manual => loc.GetString("ServiceStartManual"),
            ServiceStartModeKind.Disabled => loc.GetString("ServiceStartDisabled"),
            _ => loc.GetString("ServiceStateUnknown")
        };
        SummaryLine = loc.Format("ServiceSummaryFormat", ServiceName, RunStateText, StartModeText);
        ToggleDisableLabel = IsDisabled
            ? loc.GetString("BtnEnable")
            : loc.GetString("BtnDisable");
    }
}

public sealed class LogFolderRowViewModel
{
    public NvidiaLogFolderInfo Folder { get; }
    public string Title { get; }
    public string Description { get; }
    public string FolderPath => Folder.FolderPath;
    public string SizeText => ByteSizeFormatter.Format(Folder.TotalBytes);
    public string FileCountText { get; }
    public bool Exists => Folder.Exists;
    public bool RequiresElevation => Folder.RequiresElevation;

    public LogFolderRowViewModel(NvidiaLogFolderInfo folder, ILocalizationService loc)
    {
        Folder = folder;
        (Title, Description) = folder.Id switch
        {
            "nv-telemetry-programdata" => (
                loc.GetString("LogTelemetryProgramDataTitle"),
                loc.GetString("LogTelemetryProgramDataDesc")),
            "nv-telemetry-local" => (
                loc.GetString("LogTelemetryLocalTitle"),
                loc.GetString("LogTelemetryLocalDesc")),
            "nv-crashdumps" => (
                loc.GetString("LogCrashDumpsTitle"),
                loc.GetString("LogCrashDumpsDesc")),
            "nv-app-logs" => (
                loc.GetString("LogAppLogsTitle"),
                loc.GetString("LogAppLogsDesc")),
            _ => (folder.Id, string.Empty)
        };
        FileCountText = folder.Exists
            ? loc.Format("CacheFileCountFormat", folder.FileCount)
            : loc.GetString("CacheFolderNotFound");
    }
}

