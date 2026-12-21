using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;
using NvCrate.Core.Configuration;
using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public interface INvidiaSystemInspector
{
    DriverNgxInfo Inspect(string? customNgxRootPath = null, bool verifySignatures = false);
    bool IsRunningElevated();
}

public sealed class NvidiaSystemInspector : INvidiaSystemInspector
{
    private readonly NgxUpdaterOptions _options;

    public NvidiaSystemInspector(NgxUpdaterOptions? options = null)
    {
        _options = options ?? NgxUpdaterOptions.Default;
    }

    public static bool? ComputeResizableBarState(long? vramBytes, long? bar1Bytes) =>
        NvidiaSmiTelemetryReader.ComputeResizableBarState(vramBytes, bar1Bytes);

    public static SmiGpuTelemetry ParseNvidiaSmiXml(string? xml) =>
        NvidiaSmiTelemetryReader.ParseXml(xml);

    public bool IsRunningElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public DriverNgxInfo Inspect(string? customNgxRootPath = null, bool verifySignatures = false)
    {
        string ngxRoot = string.IsNullOrWhiteSpace(customNgxRootPath)
            ? _options.DefaultNgxRootPath
            : customNgxRootPath;
        string modelsPath = Path.Combine(ngxRoot, "models");

        string? driverStorePath = ReadNgxCoreDriverStorePath();
        RegistryAdapterInfo regInfo = ReadGpuAndDriverFromRegistry();
        SmiGpuTelemetry smiInfo = NvidiaSmiTelemetryReader.TryRead();

        string? gpuName = regInfo.GpuName ?? smiInfo.GpuName;
        string? driverVersionText = regInfo.DriverVersion ?? smiInfo.DriverVersion;

        Version? parsedDriver = NvidiaGpuArchResolver.ParseNvidiaDriverVersion(driverVersionText);
        string archPrefix = NvidiaGpuArchResolver.DetectArchPrefix(gpuName, modelsPath, _options.DefaultFallbackArchPrefix);

        long? vramBytes = smiInfo.VramBytes ?? regInfo.VramBytes;
        bool? rebarEnabled = ComputeResizableBarState(vramBytes, smiInfo.Bar1Bytes);
        string? cudaVersion = smiInfo.CudaVersion ?? ReadSystemDllVersion("nvcuda.dll");
        string? vulkanVersion = ReadSystemDllVersion("vulkan-1.dll");

        var hardwareDetails = new GpuHardwareDetails(
            vramBytes,
            smiInfo.Bar1Bytes,
            rebarEnabled,
            smiInfo.PcieLinkSummary,
            smiInfo.VbiosVersion,
            regInfo.DriverDate,
            regInfo.PciDeviceId,
            cudaVersion,
            vulkanVersion);

        var builtinFiles = new List<DriverNgxFile>();
        string? updaterExe = null;

        if (!string.IsNullOrWhiteSpace(driverStorePath) && Directory.Exists(driverStorePath))
        {
            foreach (string fileName in _options.DriverBuiltinFileNames)
            {
                string fullPath = Path.Combine(driverStorePath, fileName);
                if (!File.Exists(fullPath))
                {
                    continue;
                }

                if (string.Equals(fileName, "nvngx_update.exe", StringComparison.OrdinalIgnoreCase))
                {
                    updaterExe = fullPath;
                }

                builtinFiles.Add(InspectDriverFile(fileName, fullPath, verifySignatures));
            }

            string builtinsDir = Path.Combine(driverStorePath, "ngx-builtins");
            if (Directory.Exists(builtinsDir))
            {
                foreach (string file in Directory.EnumerateFiles(builtinsDir, "*", SearchOption.AllDirectories))
                {
                    string relName = Path.Combine("ngx-builtins", Path.GetRelativePath(builtinsDir, file));
                    builtinFiles.Add(InspectDriverFile(relName, file, verifySignatures));
                }
            }
        }

        return new DriverNgxInfo(
            gpuName,
            archPrefix,
            driverVersionText,
            parsedDriver,
            driverStorePath,
            updaterExe,
            builtinFiles,
            ngxRoot,
            modelsPath,
            IsRunningElevated(),
            hardwareDetails);
    }

    private static string? ReadSystemDllVersion(string dllName)
    {
        try
        {
            string fullPath = Path.Combine(Environment.SystemDirectory, dllName);
            if (!File.Exists(fullPath))
            {
                return null;
            }

            FileVersionInfo vi = FileVersionInfo.GetVersionInfo(fullPath);
            return NvidiaGpuArchResolver.NormalizeVersionString(vi.FileVersion ?? vi.ProductVersion);
        }
        catch
        {
            return null;
        }
    }

    private static DriverNgxFile InspectDriverFile(string displayName, string fullPath, bool verifySignatures)
    {
        var fi = new FileInfo(fullPath);
        string? peVersion = null;
        string? peDescription = null;

        try
        {
            FileVersionInfo vi = FileVersionInfo.GetVersionInfo(fullPath);
            peVersion = NvidiaGpuArchResolver.NormalizeVersionString(vi.FileVersion ?? vi.ProductVersion);
            peDescription = string.IsNullOrWhiteSpace(vi.FileDescription) ? null : vi.FileDescription.Trim();
        }
        catch
        {
            // Ignore unreadable PE metadata.
        }

        (AuthenticodeTrustState trust, string? signer) = verifySignatures
            ? AuthenticodeVerifier.VerifyFile(fullPath)
            : (AuthenticodeTrustState.NotChecked, null);

        return new DriverNgxFile(displayName, fullPath, fi.Length, fi.LastWriteTimeUtc, peVersion, peDescription, trust, signer);
    }

    private static string? ReadNgxCoreDriverStorePath()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\NVIDIA Corporation\Global\NGXCore");
            return key?.GetValue("FullPath") as string;
        }
        catch
        {
            return null;
        }
    }

    private static RegistryAdapterInfo ReadGpuAndDriverFromRegistry()
    {
        const string displayClassPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
        try
        {
            using RegistryKey? classKey = Registry.LocalMachine.OpenSubKey(displayClassPath);
            if (classKey is null)
            {
                return RegistryAdapterInfo.Empty;
            }

            foreach (string subKeyName in classKey.GetSubKeyNames())
            {
                if (subKeyName.Length != 4 || !subKeyName.All(char.IsDigit))
                {
                    continue;
                }

                using RegistryKey? adapterKey = classKey.OpenSubKey(subKeyName);
                string? provider = adapterKey?.GetValue("ProviderName") as string;
                string? desc = adapterKey?.GetValue("DriverDesc") as string;
                if ((provider?.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (desc?.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ?? false))
                {
                    string? rawDriver = adapterKey?.GetValue("DriverVersion") as string;
                    Version? parsed = NvidiaGpuArchResolver.ParseNvidiaDriverVersion(rawDriver);
                    string? displayDriver = parsed is not null
                        ? $"{parsed.Major}.{parsed.Minor:D2}"
                        : rawDriver;

                    string? driverDate = adapterKey?.GetValue("DriverDate") as string;
                    string? pciId = adapterKey?.GetValue("MatchingDeviceId") as string;
                    long? vram = ReadQwordOrBinaryMemorySize(adapterKey?.GetValue("HardwareInformation.qwMemorySize"));

                    return new RegistryAdapterInfo(desc, displayDriver, driverDate, pciId, vram);
                }
            }
        }
        catch
        {
            // Fallback to nvidia-smi if registry access is restricted.
        }

        return RegistryAdapterInfo.Empty;
    }

    private static long? ReadQwordOrBinaryMemorySize(object? raw) => raw switch
    {
        long l when l > 0 => l,
        ulong ul when ul > 0 && ul <= long.MaxValue => (long)ul,
        byte[] { Length: >= 8 } bytes => BitConverter.ToInt64(bytes, 0) is > 0 and var val ? val : null,
        _ => null
    };

    private sealed record RegistryAdapterInfo(
        string? GpuName,
        string? DriverVersion,
        string? DriverDate,
        string? PciDeviceId,
        long? VramBytes)
    {
        public static RegistryAdapterInfo Empty { get; } = new(null, null, null, null, null);
    }
}
