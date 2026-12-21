using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using NvCrate.App.ViewModels;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace NvCrate.App.Views;

public sealed partial class GamesPage : Page
{
    public GamesViewModel ViewModel { get; }
    private bool _hasInitialScan;

    public GamesPage()
    {
        ViewModel = App.Services.GetRequiredService<GamesViewModel>();
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (!_hasInitialScan)
        {
            _hasInitialScan = true;
            await ViewModel.ScanAsync();
        }
    }

    private async void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainAppWindow is null)
        {
            return;
        }

        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.ComputerFolder
        };
        picker.FileTypeFilter.Add("*");

        nint hwnd = WindowNative.GetWindowHandle(App.MainAppWindow);
        InitializeWithWindow.Initialize(picker, hwnd);

        StorageFolder? folder = await picker.PickSingleFolderAsync();
        if (folder is not null)
        {
            await ViewModel.AddCustomFolderAsync(folder.Path);
        }
    }

    private void OpenGameFolder_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.OpenSelectedGameFolder();
    }

    private async void RemoveCustomFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string folderPath })
        {
            await ViewModel.RemoveCustomFolderAsync(folderPath);
        }
    }

    private async void SwapDll_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GameDllRowViewModel dllRow } && ViewModel.SelectedGame is not null)
        {
            await ViewModel.SwapDllAsync(ViewModel.SelectedGame, dllRow);
        }
    }

    private async void RestoreDll_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GameDllRowViewModel dllRow } && ViewModel.SelectedGame is not null)
        {
            await ViewModel.RestoreDllAsync(ViewModel.SelectedGame, dllRow);
        }
    }
}

