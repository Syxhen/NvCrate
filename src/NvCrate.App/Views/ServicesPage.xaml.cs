using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using NvCrate.App.ViewModels;

namespace NvCrate.App.Views;

public sealed partial class ServicesPage : Page
{
    public ServicesViewModel ViewModel { get; }
    private bool _hasInitialLoad;

    public ServicesPage()
    {
        ViewModel = App.Services.GetRequiredService<ServicesViewModel>();
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (!_hasInitialLoad)
        {
            _hasInitialLoad = true;
            await ViewModel.RefreshAsync();
        }
    }

    private async void ToggleTask_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ScheduledTaskRowViewModel row })
        {
            await ViewModel.ToggleTaskAsync(row);
        }
    }

    private async void RestartService_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WindowsServiceRowViewModel row })
        {
            await ViewModel.RestartServiceAsync(row);
        }
    }

    private async void ToggleService_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WindowsServiceRowViewModel row })
        {
            await ViewModel.ToggleServiceDisabledAsync(row);
        }
    }

    private async void MpoToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle && _hasInitialLoad)
        {
            await ViewModel.ToggleMpoDisabledAsync(toggle.IsOn);
        }
    }

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: LogFolderRowViewModel row })
        {
            ViewModel.OpenLogFolder(row);
        }
    }
}

