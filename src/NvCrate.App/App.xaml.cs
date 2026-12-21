using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using NvCrate.App.Services;
using NvCrate.App.ViewModels;
using NvCrate.Core.Configuration;
using NvCrate.Core.Services;

namespace NvCrate.App;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;
    public static MainWindow? MainAppWindow { get; private set; }

    public App()
    {
        InitializeComponent();
        Services = ConfigureServices();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        MainAppWindow = Services.GetRequiredService<MainWindow>();
        MainAppWindow.Activate();
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();
        var options = NgxUpdaterOptions.Default;

        services.AddSingleton(options);
        services.AddSingleton(sp =>
        {
            NgxUpdaterOptions opts = sp.GetRequiredService<NgxUpdaterOptions>();
            var client = new HttpClient
            {
                Timeout = opts.HttpTimeout
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(opts.UserAgent);
            return client;
        });

        services.AddSingleton<INvidiaSystemInspector, NvidiaSystemInspector>();
        services.AddSingleton<ILocalNgxScanner, LocalNgxScanner>();
        services.AddSingleton<INgxOtaClient, NgxOtaClient>();
        services.AddSingleton<INgxAuditEngine, NgxAuditEngine>();
        services.AddSingleton<INgxBackupService>(sp => new NgxBackupService(options: sp.GetRequiredService<NgxUpdaterOptions>()));
        services.AddSingleton<INgxSyncService, NgxSyncService>();
        services.AddSingleton<IShaderCacheService>(_ => new ShaderCacheService());
        services.AddSingleton<INvidiaServicesAndFixesService>(_ => new NvidiaServicesAndFixesService());
        services.AddSingleton<IDlssOverrideService>(_ => new DlssOverrideService());
        services.AddSingleton<IGameLibraryScanner>(_ => new GameLibraryScanner());
        services.AddSingleton<IGameDllSwapService, GameDllSwapService>();
        services.AddSingleton<IAppUpdateService, AppUpdateService>();
        services.AddSingleton<IAppUpdateInstaller, AppUpdateInstaller>();

        services.AddSingleton<ILocalizationService, LocalizationService>();
        services.AddSingleton<IAppSettingsService, AppSettingsService>();
        services.AddSingleton<IElevationService, ElevationService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IElevationCoordinator, ElevationCoordinator>();
        services.AddSingleton<AppUpdateCoordinator>();
        services.AddSingleton<INavigationService, NavigationService>();

        services.AddSingleton<NgxWorkspaceStore>();
        services.AddSingleton<OverviewViewModel>();
        services.AddSingleton<ComponentsViewModel>();
        services.AddSingleton<GamesViewModel>();
        services.AddSingleton<OverridesViewModel>();
        services.AddSingleton<CachesViewModel>();
        services.AddSingleton<ServicesViewModel>();
        services.AddSingleton<DriverViewModel>();
        services.AddSingleton<BackupsViewModel>();
        services.AddSingleton<SettingsViewModel>();

        services.AddSingleton<MainWindow>();

        return services.BuildServiceProvider();
    }
}
