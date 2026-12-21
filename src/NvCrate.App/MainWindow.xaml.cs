using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NvCrate.App.Services;
using NvCrate.App.ViewModels;
using Windows.Graphics;

namespace NvCrate.App;

public sealed partial class MainWindow : Window
{
    private const int DefaultWindowWidth = 1240;
    private const int DefaultWindowHeight = 820;

    public NgxWorkspaceStore Store { get; }
    public AppUpdateCoordinator AppUpdater { get; }
    private readonly IAppSettingsService _settings;
    private readonly ILocalizationService _loc;
    private readonly IDialogService _dialogService;
    private readonly INavigationService _navigationService;

    public MainWindow(
        NgxWorkspaceStore store,
        AppUpdateCoordinator appUpdater,
        IAppSettingsService settings,
        ILocalizationService loc,
        IDialogService dialogService,
        INavigationService navigationService)
    {
        Store = store;
        AppUpdater = appUpdater;
        _settings = settings;
        _loc = loc;
        _dialogService = dialogService;
        _navigationService = navigationService;

        InitializeComponent();

        Title = _loc.GetString("AppTitle");
        AppTitleBar.Title = Title;
        AppTitleBar.Subtitle = Store.IsElevated
            ? _loc.GetString("AppSubtitleAdmin")
            : _loc.GetString("AppSubtitleReadOnly");

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        if (AppWindow is not null)
        {
            AppWindow.Resize(new SizeInt32(DefaultWindowWidth, DefaultWindowHeight));
            string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(iconPath))
            {
                AppWindow.SetIcon(iconPath);
            }
        }

        _dialogService.Initialize(() => RootLayout.XamlRoot);
        _navigationService.Initialize(RootNav, ContentFrame);

        ApplyTheme(_settings.Current.Theme);
        _settings.ThemeChanged += (_, theme) => ApplyTheme(theme);

        _navigationService.Navigate("overview");
        RootLayout.Loaded += OnFirstLoaded;
    }

    private async void OnFirstLoaded(object sender, RoutedEventArgs e)
    {
        RootLayout.Loaded -= OnFirstLoaded;
        await Store.RefreshLocalAndSystemAsync();
        AppUpdater.Initialize(DispatcherQueue);
    }

    private async void InstallAppUpdate_Click(object sender, RoutedEventArgs e)
    {
        await AppUpdater.InstallAvailableUpdateAsync();
    }

    private void ApplyTheme(ElementTheme theme)
    {
        RootLayout.RequestedTheme = theme;
        if (AppWindow?.TitleBar is not null)
        {
            AppWindow.TitleBar.PreferredTheme = theme switch
            {
                ElementTheme.Light => TitleBarTheme.Light,
                ElementTheme.Dark => TitleBarTheme.Dark,
                _ => TitleBarTheme.UseDefaultAppMode
            };
        }
    }

    private void AppTitleBar_PaneToggleRequested(TitleBar sender, object args)
    {
        RootNav.IsPaneOpen = !RootNav.IsPaneOpen;
    }

    private void RootNav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            _navigationService.Navigate("settings");
            return;
        }

        if (args.SelectedItemContainer?.Tag is string tag)
        {
            _navigationService.Navigate(tag);
        }
    }
}
