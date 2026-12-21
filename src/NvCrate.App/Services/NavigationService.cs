using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using NvCrate.App.ViewModels;
using NvCrate.App.Views;

namespace NvCrate.App.Services;

public interface INavigationService
{
    void Initialize(NavigationView navigationView, Frame contentFrame);
    void Navigate(string routeTag);
    void NavigateToComponent(string modelName);
}

public sealed class NavigationService : INavigationService
{
    private static readonly Dictionary<string, Type> RouteMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["overview"] = typeof(OverviewPage),
        ["components"] = typeof(ComponentsPage),
        ["games"] = typeof(GamesPage),
        ["overrides"] = typeof(OverridesPage),
        ["caches"] = typeof(CachesPage),
        ["services"] = typeof(ServicesPage),
        ["driver"] = typeof(DriverPage),
        ["backups"] = typeof(BackupsPage),
        ["settings"] = typeof(SettingsPage)
    };

    private readonly Lazy<ComponentsViewModel> _componentsViewModel;
    private NavigationView? _navigationView;
    private Frame? _contentFrame;

    public NavigationService(Lazy<ComponentsViewModel> componentsViewModel)
    {
        _componentsViewModel = componentsViewModel;
    }

    public NavigationService(IServiceProvider serviceProvider)
        : this(new Lazy<ComponentsViewModel>(() => (ComponentsViewModel)serviceProvider.GetService(typeof(ComponentsViewModel))!))
    {
    }

    public void Initialize(NavigationView navigationView, Frame contentFrame)
    {
        _navigationView = navigationView;
        _contentFrame = contentFrame;
    }

    public void Navigate(string routeTag)
    {
        if (_navigationView is null || _contentFrame is null)
        {
            return;
        }

        if (string.Equals(routeTag, "settings", StringComparison.OrdinalIgnoreCase))
        {
            _navigationView.SelectedItem = _navigationView.SettingsItem;
            NavigateFrame(typeof(SettingsPage));
            return;
        }

        foreach (object item in _navigationView.MenuItems)
        {
            if (item is NavigationViewItem navItem &&
                string.Equals(navItem.Tag as string, routeTag, StringComparison.OrdinalIgnoreCase))
            {
                _navigationView.SelectedItem = navItem;
                break;
            }
        }

        Type pageType = RouteMap.TryGetValue(routeTag, out Type? resolved)
            ? resolved
            : typeof(OverviewPage);

        NavigateFrame(pageType);
    }

    public void NavigateToComponent(string modelName)
    {
        ComponentsViewModel vm = _componentsViewModel.Value;
        vm.SelectComponentByName(modelName);
        Navigate("components");
    }

    private void NavigateFrame(Type pageType)
    {
        if (_contentFrame is not null && _contentFrame.CurrentSourcePageType != pageType)
        {
            _contentFrame.Navigate(pageType, null, new EntranceNavigationTransitionInfo());
        }
    }
}

