using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Controls;
using NvCrate.App.Services;
using NvCrate.Core.Formatting;
using NvCrate.Core.Models;
using NvCrate.Core.Services;

namespace NvCrate.App.ViewModels;

public sealed partial class ServicesViewModel : ObservableObject
{
    private readonly INvidiaServicesAndFixesService _service;
    private readonly IElevationService _elevationService;
    private readonly IElevationCoordinator _elevationCoordinator;
    private readonly IDialogService _dialogService;
    private readonly ILocalizationService _loc;
    private readonly NgxWorkspaceStore _store;
    private bool _isLoading;

    [ObservableProperty]
    public partial List<ScheduledTaskRowViewModel> Tasks { get; set; } = [];

    [ObservableProperty]
    public partial List<WindowsServiceRowViewModel> Services { get; set; } = [];

    [ObservableProperty]
    public partial List<LogFolderRowViewModel> LogFolders { get; set; } = [];

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool HasTasks { get; set; }

    [ObservableProperty]
    public partial bool ShowNoTasksState { get; set; }

    [ObservableProperty]
    public partial bool HasServices { get; set; }

    [ObservableProperty]
    public partial bool ShowNoServicesState { get; set; }

    [ObservableProperty]
    public partial bool IsMpoDisabled { get; set; }

    [ObservableProperty]
    public partial string MpoStatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TotalLogSizeText { get; set; } = "0 B";

    [ObservableProperty]
    public partial bool HasCleanableLogs { get; set; }

    public string NoTasksTitle => _loc.GetString("ServicesNoTasksTitle");
    public string NoTasksSubtitle => _loc.GetString("ServicesNoTasksSubtitle");
    public string NoServicesTitle => _loc.GetString("ServicesNoServicesTitle");
    public string NoServicesSubtitle => _loc.GetString("ServicesNoServicesSubtitle");

    public string MpoRegistryPathCaption { get; } =
        @"HKLM\" + WindowsMpoRegistryStore.DwmRegistrySubKey + @"\" + WindowsMpoRegistryStore.OverlayTestModeValueName;

    public ServicesViewModel(
        INvidiaServicesAndFixesService service,
        IElevationService elevationService,
        IElevationCoordinator elevationCoordinator,
        IDialogService dialogService,
        ILocalizationService loc,
        NgxWorkspaceStore store)
    {
        _service = service;
        _elevationService = elevationService;
        _elevationCoordinator = elevationCoordinator;
        _dialogService = dialogService;
        _loc = loc;
        _store = store;
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        _isLoading = true;
        try
        {
            ServicesAndFixesSnapshot snapshot = await _service.InspectAsync();
            Tasks = snapshot.Tasks.Select(t => new ScheduledTaskRowViewModel(t, _loc)).ToList();
            Services = snapshot.Services.Select(s => new WindowsServiceRowViewModel(s, _loc)).ToList();
            LogFolders = snapshot.LogFolders.Select(f => new LogFolderRowViewModel(f, _loc)).ToList();

            HasTasks = Tasks.Count > 0;
            ShowNoTasksState = !HasTasks;
            HasServices = Services.Count > 0;
            ShowNoServicesState = !HasServices;

            IsMpoDisabled = snapshot.MpoState == MpoFixState.DisabledByOverlayTestMode;
            MpoStatusText = snapshot.MpoState switch
            {
                MpoFixState.DisabledByOverlayTestMode => _loc.GetString("MpoStatusDisabled"),
                MpoFixState.CustomValue => _loc.Format("MpoStatusCustomFormat", snapshot.RawOverlayTestMode ?? 0),
                _ => _loc.GetString("MpoStatusDefault")
            };

            long totalBytes = LogFolders.Sum(f => f.Folder.TotalBytes);
            int totalFiles = LogFolders.Sum(f => f.Folder.FileCount);
            TotalLogSizeText = ByteSizeFormatter.Format(totalBytes);
            HasCleanableLogs = totalFiles > 0;
        }
        catch (Exception ex)
        {
            _store.ShowBanner(ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            _isLoading = false;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DisableAllTelemetryTasksAsync()
    {
        List<NvidiaScheduledTaskInfo> targets = Tasks
            .Where(t => t.IsTelemetry && t.IsEnabled)
            .Select(t => t.TaskInfo)
            .ToList();
        if (targets.Count == 0)
        {
            _store.ShowBanner(_loc.GetString("TasksNoActiveTelemetryBanner"), InfoBarSeverity.Informational);
            return;
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync(_loc.GetString("ElevationTargetTasks")))
        {
            return;
        }

        await RunActionAsync(async () =>
        {
            await _service.SetTelemetryTasksEnabledAsync(targets, enabled: false);
            _store.ShowBanner(_loc.Format("TasksTelemetryDisabledFormat", targets.Count), InfoBarSeverity.Success);
        });
    }

    [RelayCommand]
    private async Task RestoreAllTelemetryTasksAsync()
    {
        List<NvidiaScheduledTaskInfo> targets = Tasks
            .Where(t => t.IsTelemetry && !t.IsEnabled)
            .Select(t => t.TaskInfo)
            .ToList();
        if (targets.Count == 0)
        {
            _store.ShowBanner(_loc.GetString("TasksNoDisabledTelemetryBanner"), InfoBarSeverity.Informational);
            return;
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync(_loc.GetString("ElevationTargetTasks")))
        {
            return;
        }

        await RunActionAsync(async () =>
        {
            await _service.SetTelemetryTasksEnabledAsync(targets, enabled: true);
            _store.ShowBanner(_loc.Format("TasksTelemetryRestoredFormat", targets.Count), InfoBarSeverity.Success);
        });
    }

    public async Task ToggleTaskAsync(ScheduledTaskRowViewModel? row)
    {
        if (row is null || IsBusy)
        {
            return;
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync(_loc.GetString("ElevationTargetTasks")))
        {
            return;
        }

        bool enable = !row.IsEnabled;
        await RunActionAsync(async () =>
        {
            await _service.SetTaskEnabledAsync(row.FullTaskPath, enable);
            _store.ShowBanner(
                _loc.Format(enable ? "TaskEnabledBannerFormat" : "TaskDisabledBannerFormat", row.DisplayTitle),
                InfoBarSeverity.Success);
        });
    }

    public async Task RestartServiceAsync(WindowsServiceRowViewModel? row)
    {
        if (row is null || IsBusy || !row.CanRestart)
        {
            return;
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync(row.ServiceName))
        {
            return;
        }

        bool confirmed = await _dialogService.ConfirmAsync(
            _loc.GetString("ServiceRestartConfirmTitle"),
            _loc.Format(
                row.IsCritical ? "ServiceRestartCriticalConfirmFormat" : "ServiceRestartConfirmFormat",
                row.DisplayName),
            _loc.GetString("BtnRestart"),
            _loc.GetString("DialogCancel"));
        if (!confirmed)
        {
            return;
        }

        await RunActionAsync(async () =>
        {
            await _service.RestartServiceAsync(row.ServiceName);
            _store.ShowBanner(_loc.Format("ServiceRestartedBannerFormat", row.DisplayName), InfoBarSeverity.Success);
        });
    }

    public async Task ToggleServiceDisabledAsync(WindowsServiceRowViewModel? row)
    {
        if (row is null || IsBusy || row.IsCritical || !row.CanToggleDisable)
        {
            return;
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync(row.ServiceName))
        {
            return;
        }

        bool enable = row.IsDisabled;
        await RunActionAsync(async () =>
        {
            await _service.SetServiceEnabledAsync(row.ServiceName, enable);
            _store.ShowBanner(
                _loc.Format(enable ? "ServiceEnabledBannerFormat" : "ServiceDisabledBannerFormat", row.DisplayName),
                InfoBarSeverity.Success);
        });
    }

    public async Task ToggleMpoDisabledAsync(bool disableMpo)
    {
        if (_isLoading || IsBusy)
        {
            return;
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync(MpoRegistryPathCaption))
        {
            _isLoading = true;
            IsMpoDisabled = !disableMpo;
            _isLoading = false;
            return;
        }

        await RunActionAsync(async () =>
        {
            await _service.SetMpoDisabledAsync(disableMpo);
            _store.ShowBanner(
                disableMpo ? _loc.GetString("MpoDisabledBanner") : _loc.GetString("MpoRestoredBanner"),
                InfoBarSeverity.Success);
        });
    }

    [RelayCommand]
    private async Task CleanLogsAsync()
    {
        List<NvidiaLogFolderInfo> targets = LogFolders
            .Where(f => f.Folder.Exists && f.Folder.FileCount > 0)
            .Select(f => f.Folder)
            .ToList();
        if (targets.Count == 0 || IsBusy)
        {
            return;
        }

        if (targets.Any(t => t.RequiresElevation) &&
            !await _elevationCoordinator.EnsureElevatedAsync(_loc.GetString("ElevationTargetLogs")))
        {
            return;
        }

        int totalFiles = targets.Sum(t => t.FileCount);
        long totalBytes = targets.Sum(t => t.TotalBytes);

        bool confirmed = await _dialogService.ConfirmAsync(
            _loc.GetString("LogsCleanConfirmTitle"),
            _loc.Format("LogsCleanConfirmFormat", totalFiles, ByteSizeFormatter.Format(totalBytes), targets.Count),
            _loc.GetString("LogsCleanConfirmAction"),
            _loc.GetString("DialogCancel"));
        if (!confirmed)
        {
            return;
        }

        await RunActionAsync(async () =>
        {
            NvidiaLogCleanupResult result = await _service.CleanLogFoldersAsync(targets);
            string message = result.SkippedLockedFiles > 0
                ? _loc.Format("LogsCleanSuccessWithSkippedFormat", result.DeletedFiles, ByteSizeFormatter.Format(result.FreedBytes), result.SkippedLockedFiles)
                : _loc.Format("LogsCleanSuccessFormat", result.DeletedFiles, ByteSizeFormatter.Format(result.FreedBytes));
            _store.ShowBanner(message, InfoBarSeverity.Success);
        });
    }

    public void OpenLogFolder(LogFolderRowViewModel? row)
    {
        if (row is not null && row.Exists)
        {
            _elevationService.OpenFolderInExplorer(row.FolderPath);
        }
    }

    private async Task RunActionAsync(Func<Task> action)
    {
        IsBusy = true;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _store.ShowBanner(ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshAsync();
    }
}

