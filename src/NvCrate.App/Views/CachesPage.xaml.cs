using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using NvCrate.App.ViewModels;

namespace NvCrate.App.Views;

public sealed partial class CachesPage : Page
{
    public CachesViewModel ViewModel { get; }
    private bool _hasInitialScan;

    public CachesPage()
    {
        ViewModel = App.Services.GetRequiredService<CachesViewModel>();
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

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ShaderCacheRowViewModel row })
        {
            ViewModel.OpenCacheFolder(row);
        }
    }
}

