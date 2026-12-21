namespace NvCrate.Core.Models;

public enum DlssIndicatorMode
{
    Off = 0,
    On = 1024,
    Custom = -1
}

public enum DlssPresetChoice : uint
{
    Default = 0x00000000,
    PresetA = 0x00000001,
    PresetB = 0x00000002,
    PresetC = 0x00000003,
    PresetD = 0x00000004,
    PresetE = 0x00000005,
    PresetF = 0x00000006,
    PresetJ = 0x0000000A,
    PresetK = 0x0000000B,
    PresetL = 0x0000000C,
    PresetM = 0x0000000D,
    Latest = 0x00FFFFFF
}

public sealed record DlssOverrideState(
    DlssIndicatorMode IndicatorMode,
    int RawIndicatorValue,
    bool IsDrsAvailable,
    string? DrsStatusMessage,
    bool SrModelOverrideEnabled,
    DlssPresetChoice SrPreset,
    bool RrModelOverrideEnabled,
    DlssPresetChoice RrPreset,
    bool FgModelOverrideEnabled);

public sealed record DlssDrsOverrideRequest(
    bool SrModelOverrideEnabled,
    DlssPresetChoice SrPreset,
    bool RrModelOverrideEnabled,
    DlssPresetChoice RrPreset,
    bool FgModelOverrideEnabled);

