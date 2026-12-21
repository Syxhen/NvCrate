using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Xaml;
using NvCrate.Core.Configuration;
using NvCrate.Core.Models;

namespace NvCrate.App.Services;

public sealed class AppSettingsData
{
    public string NgxRootPath { get; set; } = NgxUpdaterOptions.Default.DefaultNgxRootPath;
    public string PreferredNamespaceId { get; set; } = string.Empty;
    public bool AutoBackupBeforeSync { get; set; } = true;
    public bool IncludeAllLegacyAppIds { get; set; }
    public bool VerifySignaturesOnScan { get; set; }
    public ElementTheme Theme { get; set; } = ElementTheme.Default;
    public List<string> CustomGameFolders { get; set; } = [];
    public bool CheckAppUpdatesOnStartup { get; set; } = true;
    public AppUpdateCheckInterval AppUpdateInterval { get; set; } = AppUpdateCheckInterval.EveryDay;
    public DateTimeOffset? LastAppUpdateCheckUtc { get; set; }
}

public interface IAppSettingsService
{
    AppSettingsData Current { get; }
    event EventHandler<ElementTheme>? ThemeChanged;
    void Save();
    void SetTheme(ElementTheme theme);
}

public sealed class AppSettingsService : IAppSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsFilePath;
    private readonly NgxUpdaterOptions _options;

    public AppSettingsData Current { get; private set; }
    public event EventHandler<ElementTheme>? ThemeChanged;

    public AppSettingsService(NgxUpdaterOptions? options = null)
    {
        _options = options ?? NgxUpdaterOptions.Default;
        _settingsFilePath = _options.SettingsFilePath;
        Current = Load();
    }

    public void Save()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(_settingsFilePath, JsonSerializer.Serialize(Current, JsonOptions));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvCrate] Failed to save settings to '{_settingsFilePath}': {ex.Message}");
        }
    }

    public void SetTheme(ElementTheme theme)
    {
        Current.Theme = theme;
        Save();
        ThemeChanged?.Invoke(this, theme);
    }

    private AppSettingsData Load()
    {
        try
        {
            if (File.Exists(_settingsFilePath))
            {
                AppSettingsData? loaded = JsonSerializer.Deserialize<AppSettingsData>(
                    File.ReadAllText(_settingsFilePath),
                    JsonOptions);
                if (loaded is not null)
                {
                    if (string.IsNullOrWhiteSpace(loaded.NgxRootPath))
                    {
                        loaded.NgxRootPath = _options.DefaultNgxRootPath;
                    }

                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvCrate] Failed to load settings from '{_settingsFilePath}', using defaults: {ex.Message}");
        }

        return new AppSettingsData { NgxRootPath = _options.DefaultNgxRootPath };
    }
}
