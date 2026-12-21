using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NvCrate.App.Services;
using NvCrate.Core.Configuration;
using NvCrate.Core.Formatting;
using NvCrate.Core.Models;

namespace NvCrate.App.ViewModels;

public sealed partial class OverviewViewModel : ObservableObject
{
    public NgxWorkspaceStore Store { get; }
    private readonly IElevationService _elevationService;
    private readonly INavigationService _navigationService;
    private readonly IAppSettingsService _settings;
    private readonly ILocalizationService _loc;
    private readonly NgxUpdaterOptions _options;

    [ObservableProperty]
    public partial List<ComponentRowViewModel> ActionableComponents { get; set; } = [];

    [ObservableProperty]
    public partial string GpuTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string GpuDetailsInlineText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FoldersSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PendingSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string OtaSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ElevationBannerMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasActionableItems { get; set; }

    [ObservableProperty]
    public partial bool ShowAllUpToDateState { get; set; }

    [ObservableProperty]
    public partial bool ShowNotCheckedState { get; set; } = true;

    [ObservableProperty]
    public partial string ModeBadgeText { get; set; } = string.Empty;

    public string AppVersion { get; } = AppRuntimeInfo.VersionTag;

    public string FoldersMetricLabel => _loc.GetString("MetricFoldersLabel");
    public string PendingMetricLabel => _loc.GetString("MetricPendingLabel");
    public string OtaMetricLabel => _loc.GetString("MetricOtaLabel");
    public string NotCheckedTitle => _loc.GetString("OverviewNotCheckedTitle");
    public string NotCheckedSubtitle => _loc.GetString("OverviewNotCheckedSubtitle");
    public string QueueEmptyTitle => _loc.GetString("OverviewQueueEmptyTitle");
    public string QueueEmptySubtitle => _loc.GetString("OverviewQueueEmptySubtitle");

    public OverviewViewModel(
        NgxWorkspaceStore store,
        IElevationService elevationService,
        INavigationService navigationService,
        IAppSettingsService settings,
        ILocalizationService loc,
        NgxUpdaterOptions? options = null)
    {
        Store = store;
        _elevationService = elevationService;
        _navigationService = navigationService;
        _settings = settings;
        _loc = loc;
        _options = options ?? NgxUpdaterOptions.Default;

        Store.AuditUpdated += (_, _) => RefreshProjection();
        Store.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(NgxWorkspaceStore.DriverInfo) or nameof(NgxWorkspaceStore.HasCheckedOta))
            {
                RefreshProjection();
            }
        };

        RefreshProjection();
    }

    public void RefreshProjection()
    {
        DriverNgxInfo? driver = Store.DriverInfo;
        string rootPath = driver?.NgxRootPath ?? _settings.Current.NgxRootPath;
        ElevationBannerMessage = _loc.Format("ElevationBannerMessageFormat", rootPath);

        GpuTitle = string.IsNullOrWhiteSpace(driver?.GpuName)
            ? _loc.GetString("MetricGpuUnknown")
            : driver.GpuName;

        string driverSummary = driver is not null
            ? _loc.Format(
                "MetricDriverFormat",
                driver.DriverVersionString ?? "-",
                DisplayFormatters.FriendlyArchitectureName(driver.GpuArchPrefix, _loc))
            : "-";

        ModeBadgeText = Store.IsElevated
            ? _loc.GetString("AppSubtitleAdmin")
            : _loc.GetString("AppSubtitleReadOnly");

        GpuHardwareDetails? hw = driver?.HardwareDetails;
        string hardwareHighlights = string.Empty;
        bool hasHardwareHighlights = false;
        if (hw?.VramBytes is { } vramBytes)
        {
            string vramFormatted = ByteSizeFormatter.Format(vramBytes);
            hardwareHighlights = hw.ResizableBarEnabled switch
            {
                true => _loc.Format("OverviewHardwareFormat", vramFormatted, _loc.GetString("DriverRebarEnabled")),
                false => _loc.Format("OverviewHardwareFormat", vramFormatted, _loc.GetString("DriverRebarDisabled")),
                _ => _loc.Format("OverviewHardwareVramOnlyFormat", vramFormatted)
            };
            hasHardwareHighlights = true;
        }

        GpuDetailsInlineText = hasHardwareHighlights
            ? $" • {driverSummary} • {hardwareHighlights}"
            : driver is not null
                ? $" • {driverSummary}"
                : string.Empty;

        int localCount = Store.LocalSnapshot?.Models.Count ?? 0;
        int totalCount = Store.Components.Count;
        FoldersSummary = _loc.Format("MetricFoldersFormat", localCount, totalCount);

        var actionable = new List<ComponentRowViewModel>();
        long pendingBytes = 0;
        foreach (ComponentRowViewModel row in Store.Components)
        {
            if (!row.IsOptionalSuite && row.Status is not NgxModelStatus.UpToDate and not NgxModelStatus.LocalOnly)
            {
                actionable.Add(row);
                pendingBytes += row.Audit.PendingDownloadBytes;
            }
        }

        ActionableComponents = actionable;

        int syncableCount = Store.Components.Count(c => c.Audit.IsDefaultSyncTarget);
        PendingSummary = _loc.Format("MetricPendingFormat", syncableCount, ByteSizeFormatter.Format(pendingBytes));

        if (Store.OtaCatalog is { } catalog)
        {
            OtaSummary = _loc.Format(
                "MetricOtaSyncedFormat",
                catalog.FetchedAtUtc.ToLocalTime().ToString("t", CultureInfo.CurrentCulture));
        }
        else
        {
            OtaSummary = _loc.GetString("MetricOtaNotFetched");
        }

        HasActionableItems = ActionableComponents.Count > 0;
        ShowNotCheckedState = !Store.HasCheckedOta && !HasActionableItems;
        ShowAllUpToDateState = Store.HasCheckedOta && !HasActionableItems;
    }

    [RelayCommand]
    private Task CheckUpdatesAsync() => Store.CheckForUpdatesAsync();

    [RelayCommand]
    private Task RunOfficialUpdaterAsync() => Store.RunOfficialUpdaterAsync();

    [RelayCommand]
    private void OpenNgxFolder()
    {
        string path = Store.DriverInfo?.NgxModelsPath ?? _options.DefaultNgxRootPath;
        _elevationService.OpenFolderInExplorer(path);
    }

    [RelayCommand]
    private void CancelSync() => Store.CancelActiveSync();

    [RelayCommand]
    private void InspectComponent(ComponentRowViewModel? row)
    {
        if (row is not null)
        {
            _navigationService.NavigateToComponent(row.ModelName);
        }
    }

    [RelayCommand]
    private void NavigateToRoute(string? routeTag)
    {
        if (!string.IsNullOrWhiteSpace(routeTag))
        {
            _navigationService.Navigate(routeTag);
        }
    }

    public IReadOnlyList<NgxComponentAudit> GetRecommendedSyncTargets()
    {
        return Store.Components
            .Where(c => c.Audit.IsDefaultSyncTarget)
            .Select(c => c.Audit)
            .ToList();
    }
}
