using NvCrate.Core.Models;
using NvCrate.Core.Services;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class DlssOverrideServiceTests
{
    [Fact]
    public async Task ReadStateAsync_MapsIndicatorAndDrsValues()
    {
        var reg = new FakeIndicatorStore { Value = 1024 };
        var drs = new FakeDrsClient
        {
            Values =
            {
                [DlssOverrideService.SettingSrOverride] = 1,
                [DlssOverrideService.SettingSrPreset] = (uint)DlssPresetChoice.PresetK,
                [DlssOverrideService.SettingRrOverride] = 1,
                [DlssOverrideService.SettingRrPreset] = (uint)DlssPresetChoice.Latest,
                [DlssOverrideService.SettingFgOverride] = 0
            }
        };

        var service = new DlssOverrideService(reg, drs);
        DlssOverrideState state = await service.ReadStateAsync();

        Assert.Equal(DlssIndicatorMode.On, state.IndicatorMode);
        Assert.True(state.IsDrsAvailable);
        Assert.True(state.SrModelOverrideEnabled);
        Assert.Equal(DlssPresetChoice.PresetK, state.SrPreset);
        Assert.True(state.RrModelOverrideEnabled);
        Assert.Equal(DlssPresetChoice.Latest, state.RrPreset);
        Assert.False(state.FgModelOverrideEnabled);
    }

    [Fact]
    public async Task SetIndicatorEnabledAsync_Writes1024WhenEnabled_AndZeroWhenDisabled()
    {
        var reg = new FakeIndicatorStore();
        var service = new DlssOverrideService(reg, new FakeDrsClient());

        await service.SetIndicatorEnabledAsync(true);
        Assert.Equal(1024, reg.Value);

        await service.SetIndicatorEnabledAsync(false);
        Assert.Equal(0, reg.Value);
    }

    [Fact]
    public async Task ApplyAndResetGlobalDrsOverrides_WritesAndClearsTrackedSettings()
    {
        var drs = new FakeDrsClient();
        var service = new DlssOverrideService(new FakeIndicatorStore(), drs);

        await service.ApplyGlobalDrsOverridesAsync(new DlssDrsOverrideRequest(
            SrModelOverrideEnabled: true,
            SrPreset: DlssPresetChoice.Latest,
            RrModelOverrideEnabled: false,
            RrPreset: DlssPresetChoice.PresetE,
            FgModelOverrideEnabled: true));

        Assert.Equal(1u, drs.Values[DlssOverrideService.SettingSrOverride]);
        Assert.Equal((uint)DlssPresetChoice.Latest, drs.Values[DlssOverrideService.SettingSrPreset]);
        Assert.False(drs.Values.ContainsKey(DlssOverrideService.SettingRrOverride));
        Assert.Equal((uint)DlssPresetChoice.PresetE, drs.Values[DlssOverrideService.SettingRrPreset]);
        Assert.Equal(1u, drs.Values[DlssOverrideService.SettingFgOverride]);

        await service.ResetGlobalDrsOverridesAsync();
        Assert.Empty(drs.Values);
    }

    private sealed class FakeIndicatorStore : IDlssIndicatorRegistryStore
    {
        public int Value { get; set; }
        public int ReadShowDlssIndicator() => Value;
        public void WriteShowDlssIndicator(int value) => Value = value;
    }

    private sealed class FakeDrsClient : INvApiDrsClient
    {
        public Dictionary<uint, uint> Values { get; } = [];

        public bool TryReadGlobalDwordSettings(
            IReadOnlyList<uint> settingIds,
            out Dictionary<uint, uint> values,
            out string? errorMessage)
        {
            errorMessage = null;
            values = [];
            foreach (uint id in settingIds)
            {
                if (Values.TryGetValue(id, out uint v))
                {
                    values[id] = v;
                }
            }

            return true;
        }

        public bool TryWriteGlobalDwordSettings(
            IReadOnlyDictionary<uint, uint?> values,
            out string? errorMessage)
        {
            errorMessage = null;
            foreach (KeyValuePair<uint, uint?> kvp in values)
            {
                if (kvp.Value is null)
                {
                    Values.Remove(kvp.Key);
                }
                else
                {
                    Values[kvp.Key] = kvp.Value.Value;
                }
            }

            return true;
        }
    }
}
