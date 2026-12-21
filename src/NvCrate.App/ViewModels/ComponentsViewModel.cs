using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NvCrate.App.Services;
using NvCrate.Core.Models;

namespace NvCrate.App.ViewModels;

public sealed record CategoryFilterOption(string Key, string Label, NgxModelCategory? Category);

public sealed partial class ComponentsViewModel : ObservableObject
{
    public NgxWorkspaceStore Store { get; }
    private readonly IElevationService _elevationService;
    private readonly ILocalizationService _loc;

    [ObservableProperty]
    public partial List<ComponentRowViewModel> FilteredComponents { get; set; } = [];
    public IReadOnlyList<CategoryFilterOption> FilterOptions { get; }

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial CategoryFilterOption SelectedFilter { get; set; }

    [ObservableProperty]
    public partial ComponentRowViewModel? SelectedComponent { get; set; }

    public ComponentsViewModel(
        NgxWorkspaceStore store,
        IElevationService elevationService,
        ILocalizationService loc)
    {
        Store = store;
        _elevationService = elevationService;
        _loc = loc;

        FilterOptions = (CategoryFilterOption[])
        [
            new("all", _loc.GetString("FilterAll"), null),
            new("actionable", _loc.GetString("FilterActionable"), null),
            new("uptodate", _loc.GetString("FilterUpToDate"), null),
            new("dlss", _loc.GetString("CategoryCoreDlss"), NgxModelCategory.CoreDlss),
            new("sl", _loc.GetString("CategoryStreamline"), NgxModelCategory.Streamline),
            new("sl_override", _loc.GetString("CategoryStreamlineOverride"), NgxModelCategory.StreamlineOverride),
            new("rtxvideo", _loc.GetString("CategoryRtxVideo"), NgxModelCategory.RtxVideo),
            new("config", _loc.GetString("CategoryConfiguration"), NgxModelCategory.Configuration),
            new("optional", _loc.GetString("FilterOptional"), null)
        ];

        SelectedFilter = FilterOptions[0];
        Store.AuditUpdated += (_, _) => ApplyFilter();
        ApplyFilter();
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilter();
    partial void OnSelectedFilterChanged(CategoryFilterOption value) => ApplyFilter();

    public void SelectComponentByName(string modelName)
    {
        SelectedFilter = FilterOptions[0];
        SearchQuery = string.Empty;
        ApplyFilter();

        ComponentRowViewModel? target = FilteredComponents.FirstOrDefault(c =>
            string.Equals(c.ModelName, modelName, StringComparison.OrdinalIgnoreCase));
        if (target is not null)
        {
            SelectedComponent = target;
        }
    }

    public void ApplyFilter()
    {
        string? previousName = SelectedComponent?.ModelName;
        string query = SearchQuery.Trim();

        var filtered = new List<ComponentRowViewModel>();
        foreach (ComponentRowViewModel row in Store.Components)
        {
            if (!MatchesFilter(row, SelectedFilter))
            {
                continue;
            }

            if (query.Length > 0 && !MatchesQuery(row, query))
            {
                continue;
            }

            filtered.Add(row);
        }

        FilteredComponents = filtered;

        SelectedComponent = previousName is not null
            ? filtered.FirstOrDefault(c => string.Equals(c.ModelName, previousName, StringComparison.OrdinalIgnoreCase))
              ?? filtered.FirstOrDefault()
            : filtered.FirstOrDefault();
    }

    [RelayCommand]
    private void SelectRecommended()
    {
        foreach (ComponentRowViewModel row in Store.Components)
        {
            row.IsSelected = row.Audit.IsDefaultSyncTarget;
        }
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (ComponentRowViewModel row in Store.Components)
        {
            row.IsSelected = false;
        }
    }

    [RelayCommand]
    private void OpenSelectedFolder()
    {
        if (SelectedComponent?.LocalFolderPath is { Length: > 0 } path)
        {
            _elevationService.OpenFolderInExplorer(path);
        }
    }

    [RelayCommand]
    private void CancelSync() => Store.CancelActiveSync();

    public IReadOnlyList<NgxComponentAudit> GetSelectedSyncTargets()
    {
        return Store.Components
            .Where(c => c.IsSelected && c.CanSync)
            .Select(c => c.Audit)
            .ToList();
    }

    private static bool MatchesFilter(ComponentRowViewModel row, CategoryFilterOption filter)
    {
        if (filter.Category is NgxModelCategory cat)
        {
            return row.Category == cat;
        }

        return filter.Key switch
        {
            "actionable" => row.Status is not NgxModelStatus.UpToDate and not NgxModelStatus.LocalOnly,
            "uptodate" => row.Status == NgxModelStatus.UpToDate,
            "optional" => row.IsOptionalSuite,
            _ => true
        };
    }

    private static bool MatchesQuery(ComponentRowViewModel row, string query)
    {
        if (row.ModelName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            row.FriendlyName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            row.CategoryLabel.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            row.LocalVersionText.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            row.RemoteVersionText.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return row.LocalFiles.Any(f => f.FileName.Contains(query, StringComparison.OrdinalIgnoreCase));
    }
}
