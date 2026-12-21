using Microsoft.UI.Xaml;
using NvCrate.Core.Services;

namespace NvCrate.App.Services;

public interface IElevationCoordinator
{
    Task<bool> EnsureElevatedAsync(string? targetDescription = null);
    void RestartAsAdministratorNow();
}

public sealed class ElevationCoordinator : IElevationCoordinator
{
    private readonly INvidiaSystemInspector _systemInspector;
    private readonly IDialogService _dialogs;
    private readonly IElevationService _elevation;
    private readonly IAppSettingsService _settings;

    public ElevationCoordinator(
        INvidiaSystemInspector systemInspector,
        IDialogService dialogs,
        IElevationService elevation,
        IAppSettingsService settings)
    {
        _systemInspector = systemInspector;
        _dialogs = dialogs;
        _elevation = elevation;
        _settings = settings;
    }

    public async Task<bool> EnsureElevatedAsync(string? targetDescription = null)
    {
        if (_systemInspector.IsRunningElevated())
        {
            return true;
        }

        string target = string.IsNullOrWhiteSpace(targetDescription)
            ? _settings.Current.NgxRootPath
            : targetDescription;

        if (await _dialogs.ConfirmElevationRestartAsync(target) &&
            _elevation.TryRestartAsAdministrator())
        {
            Application.Current.Exit();
        }

        return false;
    }

    public void RestartAsAdministratorNow()
    {
        if (_elevation.TryRestartAsAdministrator())
        {
            Application.Current.Exit();
        }
    }
}

