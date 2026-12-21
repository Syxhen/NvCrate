using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Controls;
using NvCrate.App.Services;
using NvCrate.Core.Formatting;
using NvCrate.Core.Models;
using NvCrate.Core.Services;

namespace NvCrate.App.ViewModels;

public sealed record DllCandidateOption(LocalDllCandidate Candidate, string DisplayLabel);

public sealed partial class GameDllRowViewModel : ObservableObject
{
    public GameDllEntry Entry { get; }
    public string FileName => Entry.FileName;
    public string RelativePath { get; }
    public string CurrentVersionText { get; }
    public string SizeText => ByteSizeFormatter.Format(Entry.SizeBytes);
    public bool HasBackup => Entry.HasBackup;
    public string BackupCaption { get; }
    public List<DllCandidateOption> AvailableCandidates { get; }
    public bool CanSwap => AvailableCandidates.Count > 0;

    [ObservableProperty]
    public partial DllCandidateOption? SelectedCandidate { get; set; }

    public GameDllRowViewModel(
        GameDllEntry entry,
        string gameInstallPath,
        IReadOnlyList<LocalDllCandidate> allCandidates,
        ILocalizationService loc)
    {
        Entry = entry;
        RelativePath = Path.GetRelativePath(gameInstallPath, entry.FilePath);
        CurrentVersionText = string.IsNullOrWhiteSpace(entry.FileVersion)
            ? loc.GetString("VersionUnknown")
            : entry.FileVersion;
        BackupCaption = entry.HasBackup
            ? loc.Format("GameDllBackupCaptionFormat", entry.BackupFileVersion ?? loc.GetString("VersionUnknown"))
            : string.Empty;

        AvailableCandidates = allCandidates
            .Where(c => c.TargetFileName.Equals(entry.FileName, StringComparison.OrdinalIgnoreCase))
            .Select(c => new DllCandidateOption(c, $"{c.VersionString} ({c.SourceLabel})"))
            .ToList();

        SelectedCandidate = AvailableCandidates.FirstOrDefault();
    }
}

public sealed class GameRowViewModel
{
    public DiscoveredGame Game { get; }
    public string Name => Game.Name;
    public string InstallPath => Game.InstallPath;
    public string StoreLabel { get; }
    public bool HasAntiCheat => Game.HasAntiCheatDetected;
    public string DllCountLabel { get; }
    public List<GameDllRowViewModel> Dlls { get; }

    public GameRowViewModel(
        DiscoveredGame game,
        IReadOnlyList<LocalDllCandidate> candidates,
        ILocalizationService loc)
    {
        Game = game;
        StoreLabel = game.Source switch
        {
            GameStoreSource.Steam => "Steam",
            GameStoreSource.EpicGames => "Epic Games",
            GameStoreSource.Gog => "GOG",
            _ => loc.GetString("GameStoreCustom")
        };
        DllCountLabel = loc.Format("GameDllCountFormat", game.DllEntries.Count);
        Dlls = game.DllEntries
            .Select(d => new GameDllRowViewModel(d, game.InstallPath, candidates, loc))
            .ToList();
    }
}

public sealed partial class GamesViewModel : ObservableObject
{
    private readonly IGameLibraryScanner _scanner;
    private readonly IGameDllSwapService _swapService;
    private readonly IAppSettingsService _settings;
    private readonly IElevationService _elevationService;
    private readonly IDialogService _dialogService;
    private readonly ILocalizationService _loc;
    private readonly NgxWorkspaceStore _store;

    private List<GameRowViewModel> _allGames = [];

    [ObservableProperty]
    public partial List<GameRowViewModel> FilteredGames { get; set; } = [];

    [ObservableProperty]
    public partial GameRowViewModel? SelectedGame { get; set; }

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial List<string> CustomFolders { get; set; } = [];

    [ObservableProperty]
    public partial bool HasCustomFolders { get; set; }

    [ObservableProperty]
    public partial int CustomFolderCount { get; set; }

    [ObservableProperty]
    public partial bool HasGames { get; set; }

    [ObservableProperty]
    public partial bool ShowEmptyState { get; set; }

    public string EmptyTitle => _loc.GetString("GamesEmptyTitle");
    public string EmptySubtitle => _loc.GetString("GamesEmptySubtitle");

    partial void OnSearchQueryChanged(string value) => ApplyFilter();

    public GamesViewModel(
        IGameLibraryScanner scanner,
        IGameDllSwapService swapService,
        IAppSettingsService settings,
        IElevationService elevationService,
        IDialogService dialogService,
        ILocalizationService loc,
        NgxWorkspaceStore store)
    {
        _scanner = scanner;
        _swapService = swapService;
        _settings = settings;
        _elevationService = elevationService;
        _dialogService = dialogService;
        _loc = loc;
        _store = store;
        SyncCustomFoldersState();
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
            string? selectedPath = SelectedGame?.InstallPath;
            string? driverStorePath = _store.DriverInfo?.DriverStorePath;
            string? ngxModelsPath = _store.DriverInfo?.NgxModelsPath;

            Task<IReadOnlyList<LocalDllCandidate>> candidatesTask =
                _swapService.DiscoverLocalCandidatesAsync(driverStorePath, ngxModelsPath);
            Task<IReadOnlyList<DiscoveredGame>> gamesTask =
                _scanner.ScanGamesAsync(_settings.Current.CustomGameFolders);

            await Task.WhenAll(candidatesTask, gamesTask);

            IReadOnlyList<LocalDllCandidate> candidates = await candidatesTask;
            IReadOnlyList<DiscoveredGame> games = await gamesTask;

            _allGames = games.Select(g => new GameRowViewModel(g, candidates, _loc)).ToList();
            SummaryText = _loc.Format("GamesSummaryFormat", _allGames.Count, candidates.Count);
            SyncCustomFoldersState();

            ApplyFilter(selectedPath);
        }
        finally
        {
            IsScanning = false;
        }
    }

    public async Task AddCustomFolderAsync(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            return;
        }

        if (!_settings.Current.CustomGameFolders.Contains(folderPath, StringComparer.OrdinalIgnoreCase))
        {
            _settings.Current.CustomGameFolders.Add(folderPath);
            _settings.Save();
            SyncCustomFoldersState();
        }

        await ScanAsync();
    }

    public async Task RemoveCustomFolderAsync(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return;
        }

        int removed = _settings.Current.CustomGameFolders.RemoveAll(
            f => f.Equals(folderPath, StringComparison.OrdinalIgnoreCase));
        if (removed > 0)
        {
            _settings.Save();
            SyncCustomFoldersState();
            await ScanAsync();
        }
    }

    [RelayCommand]
    private async Task ClearCustomFoldersAsync()
    {
        if (_settings.Current.CustomGameFolders.Count == 0)
        {
            return;
        }

        _settings.Current.CustomGameFolders.Clear();
        _settings.Save();
        SyncCustomFoldersState();
        await ScanAsync();
    }

    private void SyncCustomFoldersState()
    {
        CustomFolders = _settings.Current.CustomGameFolders.ToList();
        CustomFolderCount = CustomFolders.Count;
        HasCustomFolders = CustomFolderCount > 0;
    }

    public async Task SwapDllAsync(GameRowViewModel game, GameDllRowViewModel dllRow)
    {
        if (dllRow.SelectedCandidate is null)
        {
            return;
        }

        string warningPrefix = game.HasAntiCheat
            ? _loc.GetString("GameSwapAntiCheatWarning") + "\n\n"
            : string.Empty;

        bool confirmed = await _dialogService.ConfirmAsync(
            _loc.GetString("GameSwapConfirmTitle"),
            warningPrefix + _loc.Format(
                "GameSwapConfirmMessageFormat",
                dllRow.FileName,
                game.Name,
                dllRow.CurrentVersionText,
                dllRow.SelectedCandidate.Candidate.VersionString),
            _loc.GetString("GameSwapConfirmAction"),
            _loc.GetString("DialogCancel"));

        if (!confirmed)
        {
            return;
        }

        try
        {
            await _swapService.SwapDllAsync(dllRow.Entry.FilePath, dllRow.SelectedCandidate.Candidate.SourceFilePath);
            _store.ShowBanner(
                _loc.Format("GameSwapSuccessFormat", dllRow.FileName, dllRow.SelectedCandidate.Candidate.VersionString, game.Name),
                InfoBarSeverity.Success);
            await ScanAsync();
        }
        catch (Exception ex)
        {
            _store.ShowBanner(ex.Message, InfoBarSeverity.Error);
        }
    }

    public async Task RestoreDllAsync(GameRowViewModel game, GameDllRowViewModel dllRow)
    {
        if (!dllRow.HasBackup)
        {
            return;
        }

        try
        {
            await _swapService.RestoreOriginalDllAsync(dllRow.Entry.FilePath);
            _store.ShowBanner(
                _loc.Format("GameRestoreSuccessFormat", dllRow.FileName, game.Name),
                InfoBarSeverity.Success);
            await ScanAsync();
        }
        catch (Exception ex)
        {
            _store.ShowBanner(ex.Message, InfoBarSeverity.Error);
        }
    }

    public void OpenSelectedGameFolder()
    {
        if (SelectedGame is not null)
        {
            _elevationService.OpenFolderInExplorer(SelectedGame.InstallPath);
        }
    }

    private void ApplyFilter(string? preferredPath = null)
    {
        string query = SearchQuery.Trim();
        List<GameRowViewModel> filtered = string.IsNullOrEmpty(query)
            ? _allGames.ToList()
            : _allGames.Where(g =>
                g.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                g.StoreLabel.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                g.Dlls.Any(d => d.FileName.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .ToList();

        FilteredGames = filtered;
        HasGames = filtered.Count > 0;
        ShowEmptyState = filtered.Count == 0 && !IsScanning;

        string? keepPath = preferredPath ?? SelectedGame?.InstallPath;
        SelectedGame = filtered.FirstOrDefault(g => g.InstallPath.Equals(keepPath, StringComparison.OrdinalIgnoreCase))
            ?? filtered.FirstOrDefault();
    }
}
