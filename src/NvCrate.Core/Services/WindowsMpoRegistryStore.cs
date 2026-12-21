using Microsoft.Win32;

namespace NvCrate.Core.Services;

public interface IMpoRegistryStore
{
    int? ReadOverlayTestMode();
    void WriteOverlayTestMode(int? value);
}

public sealed class WindowsMpoRegistryStore : IMpoRegistryStore
{
    public const string DwmRegistrySubKey = @"SOFTWARE\Microsoft\Windows\Dwm";
    public const string OverlayTestModeValueName = "OverlayTestMode";

    public int? ReadOverlayTestMode()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(DwmRegistrySubKey, writable: false);
            return key?.GetValue(OverlayTestModeValueName) is int i ? i : null;
        }
        catch
        {
            return null;
        }
    }

    public void WriteOverlayTestMode(int? value)
    {
        using RegistryKey key = Registry.LocalMachine.CreateSubKey(DwmRegistrySubKey, writable: true)
            ?? throw new InvalidOperationException("Unable to open Windows DWM registry key.");

        if (value is null)
        {
            key.DeleteValue(OverlayTestModeValueName, throwOnMissingValue: false);
        }
        else
        {
            key.SetValue(OverlayTestModeValueName, value.Value, RegistryValueKind.DWord);
        }
    }
}

