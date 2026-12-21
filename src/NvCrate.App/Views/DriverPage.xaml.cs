using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using NvCrate.App.ViewModels;

namespace NvCrate.App.Views;

public sealed partial class DriverPage : Page
{
    public DriverViewModel ViewModel { get; }

    public DriverPage()
    {
        ViewModel = App.Services.GetRequiredService<DriverViewModel>();
        InitializeComponent();
    }
}

