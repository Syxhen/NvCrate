using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NvCrate.App.Services;
using NvCrate.App.ViewModels;
using NvCrate.Core.Models;

namespace NvCrate.App.Views;

public sealed partial class ComponentsPage : Page
{
    public ComponentsViewModel ViewModel { get; }
    private readonly IElevationCoordinator _elevationCoordinator;

    public ComponentsPage()
    {
        ViewModel = App.Services.GetRequiredService<ComponentsViewModel>();
        _elevationCoordinator = App.Services.GetRequiredService<IElevationCoordinator>();
        InitializeComponent();
    }

    private async void SyncSelected_Click(object sender, RoutedEventArgs e)
    {
        IReadOnlyList<NgxComponentAudit> targets = ViewModel.GetSelectedSyncTargets();
        if (targets.Count == 0)
        {
            return;
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync())
        {
            return;
        }

        await ViewModel.Store.SyncComponentsAsync(targets);
    }

    private async void SyncCurrentDetail_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedComponent is not { CanSync: true } row)
        {
            return;
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync())
        {
            return;
        }

        await ViewModel.Store.SyncComponentsAsync(new[] { row.Audit });
    }
}
