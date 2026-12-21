using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NvCrate.App.Services;
using NvCrate.App.ViewModels;
using NvCrate.Core.Models;

namespace NvCrate.App.Views;

public sealed partial class OverviewPage : Page
{
    private const double WideLayoutMinWidth = 940;
    private const double MediumLayoutMinWidth = 620;

    public OverviewViewModel ViewModel { get; }
    private readonly IElevationCoordinator _elevationCoordinator;
    private string _currentVisualState = string.Empty;

    public OverviewPage()
    {
        ViewModel = App.Services.GetRequiredService<OverviewViewModel>();
        _elevationCoordinator = App.Services.GetRequiredService<IElevationCoordinator>();
        InitializeComponent();
    }

    private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout(e.NewSize.Width);
    }

    private void UpdateResponsiveLayout(double width)
    {
        string nextState = width >= WideLayoutMinWidth
            ? "WideLayout"
            : width >= MediumLayoutMinWidth
                ? "MediumLayout"
                : "NarrowLayout";

        if (nextState == _currentVisualState)
        {
            return;
        }

        _currentVisualState = nextState;
        VisualStateManager.GoToState(this, nextState, false);
    }

    private void RestartAdmin_Click(object sender, RoutedEventArgs e)
    {
        _elevationCoordinator.RestartAsAdministratorNow();
    }

    private async void SyncRecommended_Click(object sender, RoutedEventArgs e)
    {
        IReadOnlyList<NgxComponentAudit> targets = ViewModel.GetRecommendedSyncTargets();
        if (targets.Count == 0)
        {
            await ViewModel.Store.CheckForUpdatesAsync();
            targets = ViewModel.GetRecommendedSyncTargets();
            if (targets.Count == 0)
            {
                return;
            }
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync())
        {
            return;
        }

        await ViewModel.Store.SyncComponentsAsync(targets);
    }

    private async void SyncSingleItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ComponentRowViewModel row } || !row.CanSync)
        {
            return;
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync())
        {
            return;
        }

        await ViewModel.Store.SyncComponentsAsync(new[] { row.Audit });
    }

    private void InspectItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ComponentRowViewModel row })
        {
            ViewModel.InspectComponentCommand.Execute(row);
        }
    }
}
