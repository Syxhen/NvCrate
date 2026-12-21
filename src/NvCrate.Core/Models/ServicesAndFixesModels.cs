namespace NvCrate.Core.Models;

public enum NvidiaTaskCategory
{
    Telemetry,
    ProfileUpdater,
    Updater,
    BackgroundHelper
}

public sealed record NvidiaScheduledTaskInfo(
    string TaskName,
    string FullTaskPath,
    NvidiaTaskCategory Category,
    bool IsEnabled);

public enum NvidiaServiceRole
{
    DisplayCritical,
    AppContainer,
    Telemetry,
    Other
}

public enum ServiceStartModeKind
{
    Automatic,
    Manual,
    Disabled,
    Unknown
}

public enum ServiceRunState
{
    Running,
    Stopped,
    StartPending,
    StopPending,
    Unknown
}

public sealed record NvidiaWindowsServiceInfo(
    string ServiceName,
    string DisplayName,
    NvidiaServiceRole Role,
    ServiceRunState RunState,
    ServiceStartModeKind StartMode,
    bool CanRestart,
    bool CanDisable);

public enum MpoFixState
{
    DefaultEnabled,
    DisabledByOverlayTestMode,
    CustomValue
}

public sealed record NvidiaLogFolderDescriptor(
    string Id,
    string FolderPath,
    bool RequiresElevation);

public sealed record NvidiaLogFolderInfo(
    string Id,
    string FolderPath,
    bool RequiresElevation,
    bool Exists,
    int FileCount,
    long TotalBytes);

public sealed record NvidiaLogCleanupResult(
    int DeletedFiles,
    int SkippedLockedFiles,
    long FreedBytes);

public sealed record ServicesAndFixesSnapshot(
    IReadOnlyList<NvidiaScheduledTaskInfo> Tasks,
    IReadOnlyList<NvidiaWindowsServiceInfo> Services,
    MpoFixState MpoState,
    int? RawOverlayTestMode,
    IReadOnlyList<NvidiaLogFolderInfo> LogFolders);

