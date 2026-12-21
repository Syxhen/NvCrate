using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Controls;
using NvCrate.App.Services;
using NvCrate.Core.Formatting;
using NvCrate.Core.Models;
using NvCrate.Core.Services;

namespace NvCrate.App.ViewModels;

public sealed partial class ShaderCacheRowViewModel : ObservableObject
{
    private readonly Action _selectionChanged;

    public ShaderCacheLocation Location { get; }
    public string Title { get; }
    public string Description { get; }
    public string FolderPath => Location.FolderPath;
    public string SizeText => ByteSizeFormatter.Format(Location.TotalBytes);
    public string FileCountText { get; }
    public string LastUpdatedText { get; }
    public bool Exists => Location.Exists;
    public bool CanSelect => Location.Exists && Location.FileCount > 0;
    public bool RequiresElevation => Location.RequiresElevation;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value) => _selectionChanged();

    public ShaderCacheRowViewModel(
        ShaderCacheLocation location,
        ILocalizationService loc,
        Action selectionChanged)
    {
        Location = location;
        _selectionChanged = selectionChanged;
        (Title, Description) = ResolveLabels(location.Kind, loc);
        FileCountText = location.Exists
            ? loc.Format("CacheFileCountFormat", location.FileCount)
            : loc.GetString("CacheFolderNotFound");
        LastUpdatedText = location.LastModifiedUtc is { } dt
            ? dt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)
            : "-";
        IsSelected = location.Exists && location.FileCount > 0 && !location.RequiresElevation;
    }

    private static (string Title, string Description) ResolveLabels(ShaderCacheKind kind, ILocalizationService loc)
    {
        return kind switch
        {
            ShaderCacheKind.NvidiaDxCache => (loc.GetString("CacheNvidiaDxTitle"), loc.GetString("CacheNvidiaDxDesc")),
            ShaderCacheKind.NvidiaGlCache => (loc.GetString("CacheNvidiaGlTitle"), loc.GetString("CacheNvidiaGlDesc")),
            ShaderCacheKind.NvidiaPerDriverDxCache => (loc.GetString("CacheNvidiaPerDriverTitle"), loc.GetString("CacheNvidiaPerDriverDesc")),
            ShaderCacheKind.NvidiaComputeCache => (loc.GetString("CacheNvidiaComputeTitle"), loc.GetString("CacheNvidiaComputeDesc")),
            ShaderCacheKind.WindowsDirectXCache => (loc.GetString("CacheWindowsD3dTitle"), loc.GetString("CacheWindowsD3dDesc")),
            ShaderCacheKind.NvidiaLegacyProgramDataCache => (loc.GetString("CacheNvidiaLegacyTitle"), loc.GetString("CacheNvidiaLegacyDesc")),
            _ => (kind.ToString(), string.Empty)
        };
    }
}

public sealed partial class CachesViewModel : ObservableObject
{
    private readonly IShaderCacheService _cacheService;
    private readonly IElevationService _elevationService;
    private readonly IElevationCoordinator _elevationCoordinator;
    private readonly IDialogService _dialogService;
    private readonly ILocalizationService _loc;
    private readonly NgxWorkspaceStore _store;

    [ObservableProperty]
    public partial List<ShaderCacheRowViewModel> Caches { get; set; } = [];

    [ObservableProperty]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    public partial string TotalSizeText { get; set; } = "0 B";

    [ObservableProperty]
    public partial string TotalFilesText { get; set; } = "0";

    [ObservableProperty]
    public partial string SelectedSizeText { get; set; } = "0 B";

    [ObservableProperty]
    public partial bool HasSelection { get; set; }

    public string TotalSizeLabel => _loc.GetString("CacheMetricTotalSize");
    public string TotalFilesLabel => _loc.GetString("CacheMetricTotalFiles");
    public string SelectedSizeLabel => _loc.GetString("CacheMetricSelectedSize");

    public CachesViewModel(
        IShaderCacheService cacheService,
        IElevationService elevationService,
        IElevationCoordinator elevationCoordinator,
        IDialogService dialogService,
        ILocalizationService loc,
        NgxWorkspaceStore store)
    {
        _cacheService = cacheService;
        _elevationService = elevationService;
        _elevationCoordinator = elevationCoordinator;
        _dialogService = dialogService;
        _loc = loc;
        _store = store;
    }

    [RelayCommand]
    public async Task ScanAsync()
    {
        if (IsScanning)
        {
            return;
        }

        IsScanning = true;
        try
        {
            IReadOnlyList<ShaderCacheLocation> scanned = await _cacheService.ScanAsync();
            Caches = scanned
                .Select(location => new ShaderCacheRowViewModel(location, _loc, UpdateSummaryMetrics))
                .ToList();
            UpdateSummaryMetrics();
        }
        finally
        {
            IsScanning = false;
        }
    }

    [RelayCommand]
    private void SelectAll()
    {
        foreach (ShaderCacheRowViewModel row in Caches)
        {
            if (row.CanSelect)
            {
                row.IsSelected = true;
            }
        }

        UpdateSummaryMetrics();
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (ShaderCacheRowViewModel row in Caches)
        {
            row.IsSelected = false;
        }

        UpdateSummaryMetrics();
    }

    [RelayCommand]
    private async Task ClearSelectedAsync()
    {
        List<ShaderCacheRowViewModel> selected = Caches.Where(c => c.IsSelected && c.CanSelect).ToList();
        if (selected.Count == 0)
        {
            return;
        }

        bool needsAdmin = selected.Any(c => c.RequiresElevation);
        if (needsAdmin && !await _elevationCoordinator.EnsureElevatedAsync(@"C:\ProgramData\NVIDIA Corporation\NV_Cache"))
        {
            return;
        }

        long bytes = selected.Sum(c => c.Location.TotalBytes);
        int files = selected.Sum(c => c.Location.FileCount);

        bool confirmed = await _dialogService.ConfirmAsync(
            _loc.GetString("CacheClearConfirmTitle"),
            _loc.Format("CacheClearConfirmMessageFormat", selected.Count, files, ByteSizeFormatter.Format(bytes)),
            _loc.GetString("CacheClearConfirmAction"),
            _loc.GetString("DialogCancel"));
        if (!confirmed)
        {
            return;
        }

        IsScanning = true;
        try
        {
            ShaderCacheCleanupResult result = await _cacheService.ClearAsync(selected.Select(s => s.Location));
            string message = result.SkippedLockedFiles > 0
                ? _loc.Format("CacheClearSuccessWithSkippedFormat", result.DeletedFiles, ByteSizeFormatter.Format(result.FreedBytes), result.SkippedLockedFiles)
                : _loc.Format("CacheClearSuccessFormat", result.DeletedFiles, ByteSizeFormatter.Format(result.FreedBytes));
            _store.ShowBanner(message, InfoBarSeverity.Success);
        }
        finally
        {
            IsScanning = false;
        }

        await ScanAsync();
    }

    public void OpenCacheFolder(ShaderCacheRowViewModel? row)
    {
        if (row is not null && row.Exists)
        {
            _elevationService.OpenFolderInExplorer(row.FolderPath);
        }
    }

    private void UpdateSummaryMetrics()
    {
        long totalBytes = Caches.Sum(c => c.Location.TotalBytes);
        int totalFiles = Caches.Sum(c => c.Location.FileCount);
        long selectedBytes = Caches.Where(c => c.IsSelected && c.CanSelect).Sum(c => c.Location.TotalBytes);

        TotalSizeText = ByteSizeFormatter.Format(totalBytes);
        TotalFilesText = totalFiles.ToString("N0", CultureInfo.CurrentCulture);
        SelectedSizeText = ByteSizeFormatter.Format(selectedBytes);
        HasSelection = Caches.Any(c => c.IsSelected && c.CanSelect);
    }
}
