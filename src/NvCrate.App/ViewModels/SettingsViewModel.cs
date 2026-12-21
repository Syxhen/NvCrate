using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using NvCrate.App.Services;
using NvCrate.Core.Configuration;
using NvCrate.Core.Models;
using NvCrate.Core.Services;

namespace NvCrate.App.ViewModels;

public sealed record NamespaceOption(string NamespaceId, string Label);
public sealed record ThemeOption(ElementTheme Theme, string Label);
public sealed record UpdateIntervalOption(AppUpdateCheckInterval Interval, string Label);

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IAppSettingsService _settings;
    private readonly NgxWorkspaceStore _store;
    private readonly INgxBackupService _backupService;
    private readonly IDialogService _dialogService;
    private readonly ILocalizationService _loc;
    private readonly NgxUpdaterOptions _options;

    public AppUpdateCoordinator AppUpdater { get; }

    [ObservableProperty]
    public partial List<NamespaceOption> NamespaceOptions { get; set; } = [];
    public IReadOnlyList<ThemeOption> ThemeOptions { get; }
    public IReadOnlyList<UpdateIntervalOption> UpdateIntervalOptions { get; }

    public string AppVersion { get; } = AppRuntimeInfo.VersionString;
    public string RuntimeVersion { get; } = AppRuntimeInfo.DotNetVersionString;
    public string OtaEndpoint => _options.OtaBaseEndpoint;
    public string BackupsDirectory => _backupService.BackupsRootPath;
    public Uri RepositoryUri { get; }
    public Uri IssuesUri { get; }
    public Uri LicenseUri { get; }
    public Uri ThirdPartyNoticesUri { get; }

    [ObservableProperty]
    public partial string NgxRootPath { get; set; }

    [ObservableProperty]
    public partial NamespaceOption? SelectedNamespace { get; set; }

    [ObservableProperty]
    public partial bool AutoBackupBeforeSync { get; set; }

    [ObservableProperty]
    public partial bool IncludeAllLegacyAppIds { get; set; }

    [ObservableProperty]
    public partial bool VerifySignaturesOnScan { get; set; }

    [ObservableProperty]
    public partial ThemeOption SelectedTheme { get; set; }

    [ObservableProperty]
    public partial bool CheckAppUpdatesOnStartup { get; set; }

    [ObservableProperty]
    public partial UpdateIntervalOption SelectedUpdateInterval { get; set; }

    public SettingsViewModel(
        IAppSettingsService settings,
        NgxWorkspaceStore store,
        INgxBackupService backupService,
        AppUpdateCoordinator appUpdater,
        IDialogService dialogService,
        ILocalizationService loc,
        NgxUpdaterOptions? options = null)
    {
        _settings = settings;
        _store = store;
        _backupService = backupService;
        AppUpdater = appUpdater;
        _dialogService = dialogService;
        _loc = loc;
        _options = options ?? NgxUpdaterOptions.Default;

        RepositoryUri = new Uri(_options.RepositoryBaseUrl);
        IssuesUri = new Uri($"{_options.RepositoryBaseUrl}/issues");
        LicenseUri = new Uri($"{_options.RepositoryBaseUrl}/blob/main/LICENSE");
        ThirdPartyNoticesUri = new Uri($"{_options.RepositoryBaseUrl}/blob/main/THIRD_PARTY_NOTICES.md");

        ThemeOptions = (ThemeOption[])
        [
            new(ElementTheme.Default, _loc.GetString("ThemeSystem")),
            new(ElementTheme.Light, _loc.GetString("ThemeLight")),
            new(ElementTheme.Dark, _loc.GetString("ThemeDark"))
        ];

        UpdateIntervalOptions = (UpdateIntervalOption[])
        [
            new(AppUpdateCheckInterval.Manual, _loc.GetString("AppUpdateIntervalManual")),
            new(AppUpdateCheckInterval.EveryHour, _loc.GetString("AppUpdateIntervalHourly")),
            new(AppUpdateCheckInterval.Every12Hours, _loc.GetString("AppUpdateInterval12Hours")),
            new(AppUpdateCheckInterval.EveryDay, _loc.GetString("AppUpdateIntervalDaily")),
            new(AppUpdateCheckInterval.EveryWeek, _loc.GetString("AppUpdateIntervalWeekly"))
        ];

        NgxRootPath = _settings.Current.NgxRootPath;
        AutoBackupBeforeSync = _settings.Current.AutoBackupBeforeSync;
        IncludeAllLegacyAppIds = _settings.Current.IncludeAllLegacyAppIds;
        VerifySignaturesOnScan = _settings.Current.VerifySignaturesOnScan;
        SelectedTheme = ThemeOptions.FirstOrDefault(t => t.Theme == _settings.Current.Theme) ?? ThemeOptions[0];
        CheckAppUpdatesOnStartup = _settings.Current.CheckAppUpdatesOnStartup;
        SelectedUpdateInterval = UpdateIntervalOptions.FirstOrDefault(i => i.Interval == _settings.Current.AppUpdateInterval)
            ?? UpdateIntervalOptions[3];

        _store.AvailableNamespaces.CollectionChanged += (_, _) => RebuildNamespaceOptions();
        RebuildNamespaceOptions();
    }

    partial void OnNgxRootPathChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            _settings.Current.NgxRootPath = value.Trim();
            _settings.Save();
        }
    }

    partial void OnSelectedNamespaceChanged(NamespaceOption? value)
    {
        if (value is not null)
        {
            _settings.Current.PreferredNamespaceId = value.NamespaceId;
            _settings.Save();
        }
    }

    partial void OnAutoBackupBeforeSyncChanged(bool value)
    {
        _settings.Current.AutoBackupBeforeSync = value;
        _settings.Save();
    }

    partial void OnIncludeAllLegacyAppIdsChanged(bool value)
    {
        _settings.Current.IncludeAllLegacyAppIds = value;
        _settings.Save();
    }

    partial void OnVerifySignaturesOnScanChanged(bool value)
    {
        _settings.Current.VerifySignaturesOnScan = value;
        _settings.Save();
    }

    partial void OnSelectedThemeChanged(ThemeOption value)
    {
        if (value is not null)
        {
            _settings.SetTheme(value.Theme);
        }
    }

    partial void OnCheckAppUpdatesOnStartupChanged(bool value)
    {
        _settings.Current.CheckAppUpdatesOnStartup = value;
        _settings.Save();
    }

    partial void OnSelectedUpdateIntervalChanged(UpdateIntervalOption value)
    {
        if (value is not null)
        {
            _settings.Current.AppUpdateInterval = value.Interval;
            _settings.Save();
            AppUpdater.ReconfigureSchedule();
        }
    }

    [RelayCommand]
    private void ResetNgxPath()
    {
        NgxRootPath = _options.DefaultNgxRootPath;
    }

    [RelayCommand]
    private Task CheckAppUpdatesAsync() => AppUpdater.CheckForUpdatesAsync(userInitiated: true);

    [RelayCommand]
    private Task InstallAppUpdateAsync() => AppUpdater.InstallAvailableUpdateAsync();

    [RelayCommand]
    private async Task ViewThirdPartyNoticesAsync()
    {
        string noticePath = Path.Combine(AppContext.BaseDirectory, "THIRD_PARTY_NOTICES.md");
        string content = File.Exists(noticePath)
            ? await File.ReadAllTextAsync(noticePath)
            : _loc.Format("ThirdPartyFileMissingMessageFormat", ThirdPartyNoticesUri.AbsoluteUri);

        await _dialogService.ShowMarkdownAsync(
            _loc.GetString("DialogThirdPartyTitle"),
            content,
            _loc.GetString("DialogClose"));
    }

    private void RebuildNamespaceOptions()
    {
        var options = new List<NamespaceOption>
        {
            new(string.Empty, _loc.GetString("NamespaceAutoOption"))
        };

        for (int i = 0; i < _store.AvailableNamespaces.Count; i++)
        {
            NgxNamespaceSummary ns = _store.AvailableNamespaces[i];
            string dateText = ns.LatestTimestamp.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string label = i == 0
                ? _loc.Format("NamespaceProductionOptionFormat", ns.ModelCount, dateText)
                : _loc.Format("NamespaceArchiveOptionFormat", i, ns.ModelCount, dateText);
            options.Add(new NamespaceOption(ns.NamespaceId, label));
        }

        NamespaceOptions = options;
        SelectedNamespace = options.FirstOrDefault(o =>
            string.Equals(o.NamespaceId, _settings.Current.PreferredNamespaceId, StringComparison.OrdinalIgnoreCase))
            ?? options[0];
    }
}
