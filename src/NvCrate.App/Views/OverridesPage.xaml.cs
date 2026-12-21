using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using NvCrate.App.ViewModels;

namespace NvCrate.App.Views;

public sealed partial class OverridesPage : Page
{
    public OverridesViewModel ViewModel { get; }
    private bool _hasInitialLoad;

    public OverridesPage()
    {
        ViewModel = App.Services.GetRequiredService<OverridesViewModel>();
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (!_hasInitialLoad)
        {
            _hasInitialLoad = true;
            await ViewModel.LoadAsync();
        }
    }

    private async void IndicatorToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle && _hasInitialLoad)
        {
            await ViewModel.ToggleIndicatorAsync(toggle.IsOn);
        }
    }
}

