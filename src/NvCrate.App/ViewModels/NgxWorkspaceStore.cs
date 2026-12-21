using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NvCrate.App.Services;
using NvCrate.Core.Models;
using NvCrate.Core.Services;

namespace NvCrate.App.ViewModels;

public sealed partial class NgxWorkspaceStore : ObservableObject, IDisposable
{
    private readonly INvidiaSystemInspector _systemInspector;
    private readonly ILocalNgxScanner _localScanner;
    private readonly INgxOtaClient _otaClient;
    private readonly INgxAuditEngine _auditEngine;
    private readonly INgxSyncService _syncService;
    private readonly INgxBackupService _backupService;
    private readonly IAppSettingsService _settings;
    private readonly IElevationService _elevationService;
    private readonly ILocalizationService _loc;

    private CancellationTokenSource? _activeSyncCts;

    public ObservableCollection<ComponentRowViewModel> Components { get; } = [];
    public ObservableCollection<NgxNamespaceSummary> AvailableNamespaces { get; } = [];
    public ObservableCollection<NgxBackupSnapshot> Backups { get; } = [];

    [ObservableProperty]
    public partial DriverNgxInfo? DriverInfo { get; set; }

    [ObservableProperty]
    public partial LocalNgxSnapshot? LocalSnapshot { get; set; }

    [ObservableProperty]
    public partial NgxOtaCatalog? OtaCatalog { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsSyncing { get; set; }

    [ObservableProperty]
    public partial bool HasCheckedOta { get; set; }

    [ObservableProperty]
    public partial int ActionableCount { get; set; }

    [ObservableProperty]
    public partial bool HasActionableUpdates { get; set; }

    [ObservableProperty]
    public partial double SyncProgressPercent { get; set; }

    [ObservableProperty]
    public partial string SyncStageText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBannerOpen { get; set; }

    [ObservableProperty]
    public partial InfoBarSeverity BannerSeverity { get; set; } = InfoBarSeverity.Informational;

    [ObservableProperty]
    public partial string BannerMessage { get; set; } = string.Empty;

    public bool IsElevated => DriverInfo?.IsElevated ?? _systemInspector.IsRunningElevated();
    public Visibility ActionableBadgeVisibility => HasActionableUpdates ? Visibility.Visible : Visibility.Collapsed;
    public string ActionableBadgeAutomationName => _loc.Format("NavComponentsBadgeTooltip", ActionableCount);

    public event EventHandler? AuditUpdated;

    public NgxWorkspaceStore(
        INvidiaSystemInspector systemInspector,
        ILocalNgxScanner localScanner,
        INgxOtaClient otaClient,
        INgxAuditEngine auditEngine,
        INgxSyncService syncService,
        INgxBackupService backupService,
        IAppSettingsService settings,
        IElevationService elevationService,
        ILocalizationService loc)
    {
        _systemInspector = systemInspector;
        _localScanner = localScanner;
        _otaClient = otaClient;
        _auditEngine = auditEngine;
        _syncService = syncService;
        _backupService = backupService;
        _settings = settings;
        _elevationService = elevationService;
        _loc = loc;
    }

    public async Task RefreshLocalAndSystemAsync(bool verifySignatures = false, CancellationToken cancellationToken = default)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            string rootPath = _settings.Current.NgxRootPath;
            bool checkSigs = verifySignatures || _settings.Current.VerifySignaturesOnScan;

            DriverInfo = await Task.Run(() => _systemInspector.Inspect(rootPath, checkSigs), cancellationToken);
            OnPropertyChanged(nameof(IsElevated));

            LocalSnapshot = await _localScanner.ScanAsync(rootPath, checkSigs, cancellationToken);

            RebuildAudit();

            await RefreshBackupsAsync(cancellationToken);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ShowBanner(_loc.GetString("StatusScanningLocal"), InfoBarSeverity.Informational);

        try
        {
            string rootPath = _settings.Current.NgxRootPath;
            bool checkSigs = _settings.Current.VerifySignaturesOnScan;
            string? preferredNs = string.IsNullOrWhiteSpace(_settings.Current.PreferredNamespaceId)
                ? null
                : _settings.Current.PreferredNamespaceId;

            Task<DriverNgxInfo> driverTask = Task.Run(() => _systemInspector.Inspect(rootPath, checkSigs), cancellationToken);
            Task<LocalNgxSnapshot> localTask = _localScanner.ScanAsync(rootPath, checkSigs, cancellationToken);
            Task<NgxOtaCatalog> otaTask = _otaClient.FetchCatalogAsync(preferredNs, cancellationToken);

            await Task.WhenAll(driverTask, localTask, otaTask);

            DriverInfo = await driverTask;
            OnPropertyChanged(nameof(IsElevated));
            LocalSnapshot = await localTask;
            OtaCatalog = await otaTask;
            HasCheckedOta = true;

            AvailableNamespaces.Clear();
            foreach (NgxNamespaceSummary ns in OtaCatalog.AvailableNamespaces)
            {
                AvailableNamespaces.Add(ns);
            }

            RebuildAudit();
            await RefreshBackupsAsync(cancellationToken);

            ShowBanner(_loc.Format("StatusScanComplete", Components.Count, ActionableCount), InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowBanner(_loc.Format("StatusOtaError", ex.Message), InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<SyncExecutionResult?> SyncComponentsAsync(IReadOnlyList<NgxComponentAudit> targets)
    {
        if (IsBusy || IsSyncing || targets.Count == 0 || DriverInfo is null)
        {
            return null;
        }

        IsBusy = true;
        IsSyncing = true;
        SyncProgressPercent = 0;
        _activeSyncCts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<SyncProgressReport>(report =>
            {
                SyncProgressPercent = NgxAuditProjectionHelper.ComputeProgressPercent(report);
                SyncStageText = _loc.Format(report.StageCode, report.CurrentModel, report.CurrentFile);
            });

            string backupReason = _loc.Format("BackupReasonSyncFormat", targets.Count);

            SyncExecutionResult result = await _syncService.SyncAsync(
                targets,
                DriverInfo.NgxModelsPath,
                _settings.Current.AutoBackupBeforeSync,
                progress,
                backupReason,
                _activeSyncCts.Token);

            (string message, InfoBarSeverity severity) = NgxAuditProjectionHelper.FormatSyncOutcome(result, _loc);
            ShowBanner(message, severity);

            await RescanLocalAndAuditAsync();
            await RefreshBackupsAsync();

            return result;
        }
        catch (OperationCanceledException)
        {
            ShowBanner(_loc.GetString("StatusSyncCancelled"), InfoBarSeverity.Informational);
            return null;
        }
        catch (Exception ex)
        {
            ShowBanner(_loc.Format("StatusSyncFailed", ex.Message), InfoBarSeverity.Error);
            return null;
        }
        finally
        {
            _activeSyncCts?.Dispose();
            _activeSyncCts = null;
            IsSyncing = false;
            IsBusy = false;
            SyncProgressPercent = 0;
            SyncStageText = string.Empty;
        }
    }

    public void CancelActiveSync() => _activeSyncCts?.Cancel();

    public void Dispose()
    {
        _activeSyncCts?.Dispose();
        _activeSyncCts = null;
    }

    public async Task RunOfficialUpdaterAsync()
    {
        if (IsBusy)
        {
            return;
        }

        string? exePath = DriverInfo?.NgxUpdaterExePath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            ShowBanner(_loc.GetString("StatusOfficialUpdaterMissing"), InfoBarSeverity.Warning);
            return;
        }

        IsBusy = true;
        try
        {
            int? exitCode = await _elevationService.RunOfficialNgxUpdaterAsync(exePath);
            ShowBanner(_loc.Format("StatusOfficialUpdaterStarted", exitCode ?? -1), InfoBarSeverity.Informational);

            await RescanLocalAndAuditAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RefreshBackupsAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<NgxBackupSnapshot> snapshots = await _backupService.ListBackupsAsync(cancellationToken);
        Backups.Clear();
        foreach (NgxBackupSnapshot snap in snapshots)
        {
            Backups.Add(snap);
        }
    }

    public async Task RestoreBackupAsync(string backupId)
    {
        if (IsBusy || DriverInfo is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _backupService.RestoreBackupAsync(backupId, DriverInfo.NgxModelsPath);
            ShowBanner(_loc.Format("StatusBackupRestored", backupId), InfoBarSeverity.Success);

            await RescanLocalAndAuditAsync();
        }
        catch (Exception ex)
        {
            ShowBanner(_loc.Format("StatusSyncFailed", ex.Message), InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task DeleteBackupAsync(string backupId)
    {
        await _backupService.DeleteBackupAsync(backupId);
        await RefreshBackupsAsync();
        ShowBanner(_loc.Format("StatusBackupDeleted", backupId), InfoBarSeverity.Informational);
    }

    public void ShowBanner(string message, InfoBarSeverity severity)
    {
        (BannerMessage, BannerSeverity, IsBannerOpen) = (message, severity, true);
    }

    private async Task RescanLocalAndAuditAsync()
    {
        LocalSnapshot = await _localScanner.ScanAsync(
            _settings.Current.NgxRootPath,
            _settings.Current.VerifySignaturesOnScan);
        RebuildAudit();
    }

    private void RebuildAudit()
    {
        if (LocalSnapshot is null || DriverInfo is null)
        {
            return;
        }

        IReadOnlyList<NgxComponentAudit> audited = NgxAuditProjectionHelper.AuditCurrent(
            _auditEngine, LocalSnapshot, OtaCatalog, DriverInfo, _settings.Current.IncludeAllLegacyAppIds);
        ApplyAuditedRows(audited);
    }

    private void ApplyAuditedRows(IReadOnlyList<NgxComponentAudit> audited)
    {
        Components.Clear();
        foreach (NgxComponentAudit item in audited)
        {
            Components.Add(new ComponentRowViewModel(item, _loc));
        }

        ActionableCount = Components.Count(c => c.Audit.IsDefaultSyncTarget);
        HasActionableUpdates = ActionableCount > 0;
        OnPropertyChanged(nameof(ActionableBadgeVisibility));
        OnPropertyChanged(nameof(ActionableBadgeAutomationName));
        AuditUpdated?.Invoke(this, EventArgs.Empty);
    }
}
