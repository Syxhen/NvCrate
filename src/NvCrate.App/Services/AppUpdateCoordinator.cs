using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using NvCrate.Core.Configuration;
using NvCrate.Core.Formatting;
using NvCrate.Core.Models;
using NvCrate.Core.Services;

namespace NvCrate.App.Services;

public sealed partial class AppUpdateCoordinator : ObservableObject
{
    private readonly IAppUpdateService _updateService;
    private readonly IAppUpdateInstaller _installer;
    private readonly IAppSettingsService _settings;
    private readonly IDialogService _dialogService;
    private readonly ILocalizationService _loc;
    private readonly NgxUpdaterOptions _options;

    private DispatcherQueue? _dispatcherQueue;
    private DispatcherQueueTimer? _scheduleTimer;
    private bool _initialized;

    public Version CurrentVersion { get; } = AppRuntimeInfo.Version;
    public string RuntimeIdentifier { get; } = AppRuntimeInfo.RuntimeIdentifier;
    public string InstallButtonLabel => _loc.GetString("BtnInstallAppUpdate");

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsDownloading { get; set; }

    [ObservableProperty]
    public partial double DownloadProgressPercent { get; set; }

    [ObservableProperty]
    public partial Visibility ProgressVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial AppReleaseInfo? AvailableRelease { get; set; }

    [ObservableProperty]
    public partial bool HasAvailableUpdate { get; set; }

    [ObservableProperty]
    public partial Visibility InstallButtonVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial bool CanCheck { get; set; } = true;

    [ObservableProperty]
    public partial bool CanInstallUpdate { get; set; }

    [ObservableProperty]
    public partial bool IsUpdateBannerOpen { get; set; }

    [ObservableProperty]
    public partial string UpdateBannerTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UpdateBannerMessage { get; set; } = string.Empty;

    public AppUpdateCoordinator(
        IAppUpdateService updateService,
        IAppUpdateInstaller installer,
        IAppSettingsService settings,
        IDialogService dialogService,
        ILocalizationService loc,
        NgxUpdaterOptions? options = null)
    {
        _updateService = updateService;
        _installer = installer;
        _settings = settings;
        _dialogService = dialogService;
        _loc = loc;
        _options = options ?? NgxUpdaterOptions.Default;

        StatusText = BuildIdleStatusText();
    }

    public void Initialize(DispatcherQueue dispatcherQueue)
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _dispatcherQueue = dispatcherQueue;
        ReconfigureSchedule();

        if (_settings.Current.CheckAppUpdatesOnStartup)
        {
            _ = CheckForUpdatesAsync(userInitiated: false);
        }
    }

    public void ReconfigureSchedule()
    {
        if (_dispatcherQueue is null)
        {
            return;
        }

        _scheduleTimer?.Stop();
        _scheduleTimer = null;

        if (_settings.Current.AppUpdateInterval == AppUpdateCheckInterval.Manual)
        {
            return;
        }

        DispatcherQueueTimer timer = _dispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMinutes(15);
        timer.IsRepeating = true;
        timer.Tick += OnScheduleTimerTick;
        timer.Start();
        _scheduleTimer = timer;
    }

    public async Task CheckForUpdatesAsync(bool userInitiated)
    {
        if (IsBusy)
        {
            return;
        }

        SetBusyState(isBusy: true, isDownloading: false);
        if (userInitiated)
        {
            StatusText = _loc.GetString("AppUpdateStatusChecking");
        }

        try
        {
            AppUpdateCheckResult result = await _updateService.CheckForUpdateAsync(CurrentVersion, RuntimeIdentifier);
            _settings.Current.LastAppUpdateCheckUtc = DateTimeOffset.UtcNow;
            _settings.Save();

            if (result.IsUpdateAvailable && result.LatestRelease is { } release)
            {
                AvailableRelease = release;
                HasAvailableUpdate = true;
                InstallButtonVisibility = Visibility.Visible;
                StatusText = _loc.Format("AppUpdateStatusAvailableFormat", release.TagName);
                UpdateBannerTitle = _loc.Format("AppUpdateBannerTitleFormat", release.TagName);
                UpdateBannerMessage = _loc.Format(
                    "AppUpdateBannerMessageFormat",
                    $"v{CurrentVersion}",
                    release.TagName,
                    ByteSizeFormatter.Format(release.PortableAssetSize));
                IsUpdateBannerOpen = true;
            }
            else if (result.NoPublishedRelease)
            {
                ClearAvailableUpdate();
                StatusText = userInitiated
                    ? _loc.GetString("AppUpdateStatusNoRelease")
                    : BuildIdleStatusText();
            }
            else
            {
                ClearAvailableUpdate();
                StatusText = _loc.Format("AppUpdateStatusUpToDateFormat", $"v{CurrentVersion}");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvCrate] App update check failed: {ex.Message}");
            if (userInitiated)
            {
                StatusText = _loc.Format("AppUpdateStatusCheckErrorFormat", ex.Message);
            }
        }
        finally
        {
            SetBusyState(isBusy: false, isDownloading: false);
        }
    }

    public async Task InstallAvailableUpdateAsync()
    {
        if (IsBusy || AvailableRelease is not { } release)
        {
            return;
        }

        string installDir = AppContext.BaseDirectory;
        bool requiresElevation = !_installer.IsDirectoryWritable(installDir);
        string sizeText = release.PortableAssetSize > 0
            ? ByteSizeFormatter.Format(release.PortableAssetSize)
            : "-";

        string confirmBody = requiresElevation
            ? _loc.Format("AppUpdateConfirmAdminBodyFormat", $"v{CurrentVersion}", release.TagName, sizeText)
            : _loc.Format("AppUpdateConfirmBodyFormat", $"v{CurrentVersion}", release.TagName, sizeText);

        bool confirmed = await _dialogService.ConfirmAsync(
            _loc.Format("AppUpdateConfirmTitleFormat", release.TagName),
            confirmBody,
            _loc.GetString("BtnInstallAppUpdate"),
            _loc.GetString("DialogCancel"));

        if (!confirmed)
        {
            return;
        }

        SetBusyState(isBusy: true, isDownloading: true);
        DownloadProgressPercent = 0;
        StatusText = _loc.Format("AppUpdateStageDownloadingFormat", release.TagName);

        string stagingDir = Path.Combine(
            _options.UpdateStagingRootPath,
            SanitizeFolderName(release.TagName));

        try
        {
            var progress = new Progress<AppUpdateProgress>(p =>
            {
                DownloadProgressPercent = p.Percent;
                StatusText = p.Stage == "Verifying"
                    ? _loc.GetString("AppUpdateStageVerifying")
                    : _loc.Format("AppUpdateStageDownloadingFormat", release.TagName);
            });

            string verifiedZip = await _updateService.DownloadAndVerifyArchiveAsync(release, stagingDir, progress);

            StatusText = _loc.GetString("AppUpdateStageExtracting");
            DownloadProgressPercent = 92;
            string payloadDir = Path.Combine(stagingDir, "payload");
            await Task.Run(() => _installer.ExtractArchiveSafely(verifiedZip, payloadDir));

            StatusText = _loc.GetString("AppUpdateStageRestarting");
            DownloadProgressPercent = 100;

            _installer.LaunchSwapAndRestartScript(
                payloadDir,
                installDir,
                AppRuntimeInfo.ExecutableName,
                Environment.ProcessId,
                requiresElevation);

            Application.Current.Exit();
        }
        catch (Exception ex)
        {
            StatusText = _loc.Format("AppUpdateStatusInstallErrorFormat", ex.Message);
            SetBusyState(isBusy: false, isDownloading: false);
        }
    }

    private void OnScheduleTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (IsBusy || HasAvailableUpdate)
        {
            return;
        }

        TimeSpan? interval = GetIntervalDuration(_settings.Current.AppUpdateInterval);
        if (interval is null)
        {
            return;
        }

        DateTimeOffset? lastCheck = _settings.Current.LastAppUpdateCheckUtc;
        if (lastCheck is null || DateTimeOffset.UtcNow - lastCheck.Value >= interval.Value)
        {
            _ = CheckForUpdatesAsync(userInitiated: false);
        }
    }

    private void ClearAvailableUpdate()
    {
        AvailableRelease = null;
        HasAvailableUpdate = false;
        InstallButtonVisibility = Visibility.Collapsed;
        IsUpdateBannerOpen = false;
    }

    private void SetBusyState(bool isBusy, bool isDownloading)
    {
        IsBusy = isBusy;
        IsDownloading = isDownloading;
        ProgressVisibility = isDownloading ? Visibility.Visible : Visibility.Collapsed;
        CanCheck = !isBusy;
        CanInstallUpdate = !isBusy && HasAvailableUpdate;
    }

    private string BuildIdleStatusText()
    {
        if (_settings.Current.LastAppUpdateCheckUtc is { } last)
        {
            return _loc.Format(
                "AppUpdateStatusLastCheckedFormat",
                last.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
        }

        return _loc.Format("AppUpdateStatusCurrentFormat", $"v{CurrentVersion}");
    }

    private static TimeSpan? GetIntervalDuration(AppUpdateCheckInterval interval) => interval switch
    {
        AppUpdateCheckInterval.EveryHour => TimeSpan.FromHours(1),
        AppUpdateCheckInterval.Every12Hours => TimeSpan.FromHours(12),
        AppUpdateCheckInterval.EveryDay => TimeSpan.FromDays(1),
        AppUpdateCheckInterval.EveryWeek => TimeSpan.FromDays(7),
        _ => null
    };

    private static string SanitizeFolderName(string tag)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(tag.Where(c => !invalid.Contains(c)).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "latest" : cleaned;
    }
}

