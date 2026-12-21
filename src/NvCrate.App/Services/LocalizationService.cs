using System.Diagnostics;
using System.Globalization;
using Microsoft.Windows.ApplicationModel.Resources;

namespace NvCrate.App.Services;

public interface ILocalizationService
{
    string GetString(string key);
    string Format(string key, params object[] args);
}

public sealed class LocalizationService : ILocalizationService
{
    private readonly ResourceManager? _resourceManager;
    private readonly ResourceMap? _mainMap;

    public LocalizationService()
    {
        try
        {
            _resourceManager = new ResourceManager();
            _mainMap = _resourceManager.MainResourceMap.TryGetSubtree("Resources");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvCrate] Failed to initialize ResourceManager: {ex.Message}");
            _resourceManager = null;
            _mainMap = null;
        }
    }

    public string GetString(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        try
        {
            ResourceCandidate? candidate = _mainMap?.TryGetValue(key);
            if (candidate is not null && !string.IsNullOrEmpty(candidate.ValueAsString))
            {
                return candidate.ValueAsString;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvCrate] Resource lookup failed for '{key}': {ex.Message}");
        }

        return key;
    }

    public string Format(string key, params object[] args)
    {
        string template = GetString(key);
        try
        {
            return string.Format(CultureInfo.CurrentCulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }
}

