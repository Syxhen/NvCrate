using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using NvCrate.App.ViewModels;

namespace NvCrate.App.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel ViewModel { get; }

    public SettingsPage()
    {
        ViewModel = App.Services.GetRequiredService<SettingsViewModel>();
        InitializeComponent();
    }
}

