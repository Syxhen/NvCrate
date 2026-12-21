using Microsoft.Win32;
using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public interface IDlssIndicatorRegistryStore
{
    int ReadShowDlssIndicator();
    void WriteShowDlssIndicator(int value);
}

public sealed class WindowsDlssIndicatorRegistryStore : IDlssIndicatorRegistryStore
{
    public const string NgxCoreRegistrySubKey = @"SOFTWARE\NVIDIA Corporation\Global\NGXCore";
    public const string ShowDlssIndicatorValueName = "ShowDlssIndicator";

    public int ReadShowDlssIndicator()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(NgxCoreRegistrySubKey, writable: false);
            object? raw = key?.GetValue(ShowDlssIndicatorValueName);
            return raw is int i ? i : 0;
        }
        catch
        {
            return 0;
        }
    }

    public void WriteShowDlssIndicator(int value)
    {
        using RegistryKey key = Registry.LocalMachine.CreateSubKey(NgxCoreRegistrySubKey, writable: true)
            ?? throw new InvalidOperationException("Unable to open NGXCore registry key.");

        if (value == 0)
        {
            key.DeleteValue(ShowDlssIndicatorValueName, throwOnMissingValue: false);
        }
        else
        {
            key.SetValue(ShowDlssIndicatorValueName, value, RegistryValueKind.DWord);
        }
    }
}

public interface IDlssOverrideService
{
    Task<DlssOverrideState> ReadStateAsync(CancellationToken cancellationToken = default);
    Task SetIndicatorEnabledAsync(bool enabled, CancellationToken cancellationToken = default);
    Task ApplyGlobalDrsOverridesAsync(DlssDrsOverrideRequest request, CancellationToken cancellationToken = default);
    Task ResetGlobalDrsOverridesAsync(CancellationToken cancellationToken = default);
}

public sealed class DlssOverrideService : IDlssOverrideService
{
    public const int StandardIndicatorOnValue = 1024;

    public const uint SettingSrOverride = 0x10E41E01;
    public const uint SettingRrOverride = 0x10E41E02;
    public const uint SettingFgOverride = 0x10E41E03;
    public const uint SettingSrPreset = 0x10E41DF3;
    public const uint SettingRrPreset = 0x10E41DF7;

    private static readonly uint[] TrackedDrsSettings =
    [
        SettingSrOverride,
        SettingRrOverride,
        SettingFgOverride,
        SettingSrPreset,
        SettingRrPreset
    ];

    private readonly IDlssIndicatorRegistryStore _indicatorStore;
    private readonly INvApiDrsClient _drsClient;

    public DlssOverrideService(
        IDlssIndicatorRegistryStore? indicatorStore = null,
        INvApiDrsClient? drsClient = null)
    {
        _indicatorStore = indicatorStore ?? new WindowsDlssIndicatorRegistryStore();
        _drsClient = drsClient ?? new NvApiDrsClient();
    }

    public Task<DlssOverrideState> ReadStateAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            int rawIndicator = _indicatorStore.ReadShowDlssIndicator();
            DlssIndicatorMode mode = rawIndicator switch
            {
                0 => DlssIndicatorMode.Off,
                StandardIndicatorOnValue => DlssIndicatorMode.On,
                _ => DlssIndicatorMode.Custom
            };

            bool drsOk = _drsClient.TryReadGlobalDwordSettings(
                TrackedDrsSettings,
                out Dictionary<uint, uint> values,
                out string? error);

            bool srEnabled = values.TryGetValue(SettingSrOverride, out uint srVal) && srVal != 0;
            bool rrEnabled = values.TryGetValue(SettingRrOverride, out uint rrVal) && rrVal != 0;
            bool fgEnabled = values.TryGetValue(SettingFgOverride, out uint fgVal) && fgVal != 0;

            DlssPresetChoice srPreset = values.TryGetValue(SettingSrPreset, out uint srPresetRaw)
                ? MapPreset(srPresetRaw)
                : DlssPresetChoice.Default;

            DlssPresetChoice rrPreset = values.TryGetValue(SettingRrPreset, out uint rrPresetRaw)
                ? MapPreset(rrPresetRaw)
                : DlssPresetChoice.Default;

            return new DlssOverrideState(
                mode,
                rawIndicator,
                drsOk,
                error,
                srEnabled,
                srPreset,
                rrEnabled,
                rrPreset,
                fgEnabled);
        }, cancellationToken);
    }

    public Task SetIndicatorEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            _indicatorStore.WriteShowDlssIndicator(enabled ? StandardIndicatorOnValue : 0);
        }, cancellationToken);
    }

    public Task ApplyGlobalDrsOverridesAsync(
        DlssDrsOverrideRequest request,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var updates = new Dictionary<uint, uint?>
            {
                [SettingSrOverride] = request.SrModelOverrideEnabled ? 1u : null,
                [SettingRrOverride] = request.RrModelOverrideEnabled ? 1u : null,
                [SettingFgOverride] = request.FgModelOverrideEnabled ? 1u : null,
                [SettingSrPreset] = request.SrPreset == DlssPresetChoice.Default ? null : (uint)request.SrPreset,
                [SettingRrPreset] = request.RrPreset == DlssPresetChoice.Default ? null : (uint)request.RrPreset
            };

            if (!_drsClient.TryWriteGlobalDwordSettings(updates, out string? error))
            {
                throw new InvalidOperationException(error ?? "Failed to save NVIDIA DRS settings.");
            }
        }, cancellationToken);
    }

    public Task ResetGlobalDrsOverridesAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var resets = TrackedDrsSettings.ToDictionary(id => id, _ => (uint?)null);
            if (!_drsClient.TryWriteGlobalDwordSettings(resets, out string? error))
            {
                throw new InvalidOperationException(error ?? "Failed to reset NVIDIA DRS settings.");
            }
        }, cancellationToken);
    }

    public static DlssPresetChoice MapPreset(uint rawValue)
    {
        return Enum.IsDefined(typeof(DlssPresetChoice), rawValue)
            ? (DlssPresetChoice)rawValue
            : DlssPresetChoice.Default;
    }
}

