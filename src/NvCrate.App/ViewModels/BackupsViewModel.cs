using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NvCrate.App.Services;
using NvCrate.Core.Formatting;
using NvCrate.Core.Models;
using NvCrate.Core.Services;

namespace NvCrate.App.ViewModels;

public sealed record BackupDisplayItem(
    string Id,
    string CreatedAtText,
    string Reason,
    string DetailLineText);

public sealed partial class BackupsViewModel : ObservableObject
{
    public NgxWorkspaceStore Store { get; }
    private readonly INgxBackupService _backupService;
    private readonly IElevationService _elevationService;
    private readonly ILocalizationService _loc;

    [ObservableProperty]
    public partial List<BackupDisplayItem> BackupItems { get; set; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    public string EmptyTitle => _loc.GetString("BackupsEmptyTitle");
    public string EmptySubtitle => _loc.GetString("BackupsEmptySubtitle");

    public BackupsViewModel(
        NgxWorkspaceStore store,
        INgxBackupService backupService,
        IElevationService elevationService,
        ILocalizationService loc)
    {
        Store = store;
        _backupService = backupService;
        _elevationService = elevationService;
        _loc = loc;

        Store.Backups.CollectionChanged += (_, _) => RefreshProjection();
        RefreshProjection();
    }

    public void RefreshProjection()
    {
        var items = new List<BackupDisplayItem>(Store.Backups.Count);
        foreach (NgxBackupSnapshot snap in Store.Backups)
        {
            string summary = _loc.Format("BackupSummaryFormat", snap.Entries.Count, ByteSizeFormatter.Format(snap.TotalBytes));
            string preview = string.Join(", ", snap.Entries.Take(4).Select(e => Path.GetFileName(e.RelativePath)));
            if (snap.Entries.Count > 4)
            {
                preview = _loc.Format("BackupPreviewMoreFormat", preview, snap.Entries.Count - 4);
            }

            string detailLine = _loc.Format("BackupDetailLineFormat", summary, preview);

            items.Add(new BackupDisplayItem(
                snap.Id,
                snap.CreatedAtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture),
                snap.Reason,
                detailLine));
        }

        BackupItems = items;
        IsEmpty = items.Count == 0;
    }

    [RelayCommand]
    private Task RefreshAsync() => Store.RefreshBackupsAsync();

    [RelayCommand]
    private void OpenBackupsFolder()
    {
        Directory.CreateDirectory(_backupService.BackupsRootPath);
        _elevationService.OpenFolderInExplorer(_backupService.BackupsRootPath);
    }

    [RelayCommand]
    private Task DeleteAsync(string backupId) => Store.DeleteBackupAsync(backupId);
}
