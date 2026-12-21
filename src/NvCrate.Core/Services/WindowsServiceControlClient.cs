using System.ComponentModel;
using System.Runtime.InteropServices;
using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public interface IWindowsServiceControlClient
{
    ServiceRunState QueryRunState(string serviceName);
    void RestartService(string serviceName, TimeSpan timeout);
    void SetServiceStartMode(
        string serviceName,
        ServiceStartModeKind startMode,
        bool stopIfDisabling,
        TimeSpan timeout);
}

public sealed partial class WindowsServiceControlClient : IWindowsServiceControlClient
{
    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryStatus = 0x0004;
    private const uint ServiceChangeConfig = 0x0002;
    private const uint ServiceStart = 0x0010;
    private const uint ServiceStop = 0x0020;

    private const uint ServiceControlStop = 0x00000001;
    private const uint ServiceNoChange = 0xFFFFFFFF;

    private const uint StateStopped = 0x00000001;
    private const uint StateStartPending = 0x00000002;
    private const uint StateStopPending = 0x00000003;
    private const uint StateRunning = 0x00000004;

    private const uint StartAuto = 0x00000002;
    private const uint StartDemand = 0x00000003;
    private const uint StartDisabled = 0x00000004;

    private const int ErrorServiceNotActive = 1062;
    private const int ErrorServiceAlreadyRunning = 1056;

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public uint DwServiceType;
        public uint DwCurrentState;
        public uint DwControlsAccepted;
        public uint DwWin32ExitCode;
        public uint DwServiceSpecificExitCode;
        public uint DwCheckPoint;
        public uint DwWaitHint;
    }

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenSCManagerW(string? machineName, string? databaseName, uint desiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenServiceW(nint scManager, string serviceName, uint desiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(nint handle);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryServiceStatus(nint service, out ServiceStatus serviceStatus);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ControlService(nint service, uint controlCode, out ServiceStatus serviceStatus);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool StartServiceW(nint service, uint numServiceArgs, nint serviceArgVectors);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ChangeServiceConfigW(
        nint service,
        uint serviceType,
        uint startType,
        uint errorControl,
        string? binaryPathName,
        string? loadOrderGroup,
        nint tagId,
        string? dependencies,
        string? serviceStartName,
        string? password,
        string? displayName);

    public ServiceRunState QueryRunState(string serviceName)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(serviceName))
        {
            return ServiceRunState.Unknown;
        }

        nint scm = OpenSCManagerW(null, null, ScManagerConnect);
        if (scm == 0)
        {
            return ServiceRunState.Unknown;
        }

        try
        {
            nint svc = OpenServiceW(scm, serviceName, ServiceQueryStatus);
            if (svc == 0)
            {
                return ServiceRunState.Unknown;
            }

            try
            {
                return QueryServiceStatus(svc, out ServiceStatus status)
                    ? MapRunState(status.DwCurrentState)
                    : ServiceRunState.Unknown;
            }
            finally
            {
                _ = CloseServiceHandle(svc);
            }
        }
        finally
        {
            _ = CloseServiceHandle(scm);
        }
    }

    public void RestartService(string serviceName, TimeSpan timeout)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows Service Control Manager is only available on Windows.");
        }

        nint scm = OpenSCManagerW(null, null, ScManagerConnect);
        if (scm == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Unable to connect to the Windows Service Control Manager.");
        }

        try
        {
            nint svc = OpenServiceW(scm, serviceName, ServiceStop | ServiceStart | ServiceQueryStatus);
            if (svc == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Unable to open service '{serviceName}'.");
            }

            try
            {
                StopServiceAndWait(svc, serviceName, timeout);
                StartServiceAndWait(svc, serviceName, timeout);
            }
            finally
            {
                _ = CloseServiceHandle(svc);
            }
        }
        finally
        {
            _ = CloseServiceHandle(scm);
        }
    }

    public void SetServiceStartMode(
        string serviceName,
        ServiceStartModeKind startMode,
        bool stopIfDisabling,
        TimeSpan timeout)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows Service Control Manager is only available on Windows.");
        }

        uint nativeStartType = startMode switch
        {
            ServiceStartModeKind.Automatic => StartAuto,
            ServiceStartModeKind.Manual => StartDemand,
            ServiceStartModeKind.Disabled => StartDisabled,
            _ => throw new ArgumentOutOfRangeException(nameof(startMode), startMode, "Unsupported service startup mode.")
        };

        uint access = ServiceChangeConfig | ServiceQueryStatus | (stopIfDisabling ? ServiceStop : ServiceStart);
        nint scm = OpenSCManagerW(null, null, ScManagerConnect);
        if (scm == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Unable to connect to the Windows Service Control Manager.");
        }

        try
        {
            nint svc = OpenServiceW(scm, serviceName, access);
            if (svc == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Unable to open service '{serviceName}'.");
            }

            try
            {
                bool changed = ChangeServiceConfigW(
                    svc,
                    ServiceNoChange,
                    nativeStartType,
                    ServiceNoChange,
                    null,
                    null,
                    0,
                    null,
                    null,
                    null,
                    null);

                if (!changed)
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Unable to change startup mode for '{serviceName}'.");
                }

                if (startMode == ServiceStartModeKind.Disabled && stopIfDisabling)
                {
                    StopServiceAndWait(svc, serviceName, timeout);
                }
            }
            finally
            {
                _ = CloseServiceHandle(svc);
            }
        }
        finally
        {
            _ = CloseServiceHandle(scm);
        }
    }

    public static ServiceRunState MapRunState(uint dwCurrentState)
    {
        return dwCurrentState switch
        {
            StateStopped => ServiceRunState.Stopped,
            StateStartPending => ServiceRunState.StartPending,
            StateStopPending => ServiceRunState.StopPending,
            StateRunning => ServiceRunState.Running,
            _ => ServiceRunState.Unknown
        };
    }

    public static ServiceStartModeKind MapStartMode(int rawStartValue)
    {
        return rawStartValue switch
        {
            2 => ServiceStartModeKind.Automatic,
            3 => ServiceStartModeKind.Manual,
            4 => ServiceStartModeKind.Disabled,
            _ => ServiceStartModeKind.Unknown
        };
    }

    public static (NvidiaServiceRole Role, bool CanRestart, bool CanDisable) ClassifyServiceRole(
        string serviceName,
        string displayName)
    {
        if (serviceName.Equals("NVDisplay.ContainerLocalSystem", StringComparison.OrdinalIgnoreCase))
        {
            return (NvidiaServiceRole.DisplayCritical, CanRestart: true, CanDisable: false);
        }

        if (serviceName.Equals("NvTelemetryContainer", StringComparison.OrdinalIgnoreCase) ||
            serviceName.Contains("Telemetry", StringComparison.OrdinalIgnoreCase) ||
            displayName.Contains("Telemetry", StringComparison.OrdinalIgnoreCase))
        {
            return (NvidiaServiceRole.Telemetry, CanRestart: false, CanDisable: true);
        }

        if (serviceName.Equals("NvContainerLocalSystem", StringComparison.OrdinalIgnoreCase) ||
            serviceName.Contains("Container", StringComparison.OrdinalIgnoreCase))
        {
            return (NvidiaServiceRole.AppContainer, CanRestart: true, CanDisable: true);
        }

        return (NvidiaServiceRole.Other, CanRestart: true, CanDisable: true);
    }

    private static void StopServiceAndWait(nint serviceHandle, string serviceName, TimeSpan timeout)
    {
        if (!QueryServiceStatus(serviceHandle, out ServiceStatus current))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Unable to query status for '{serviceName}'.");
        }

        if (current.DwCurrentState != StateStopped)
        {
            if (current.DwCurrentState != StateStopPending &&
                !ControlService(serviceHandle, ServiceControlStop, out _))
            {
                int err = Marshal.GetLastPInvokeError();
                if (err != ErrorServiceNotActive)
                {
                    throw new Win32Exception(err, $"Unable to stop service '{serviceName}'.");
                }
            }

            WaitForState(serviceHandle, serviceName, StateStopped, timeout);
        }
    }

    private static void StartServiceAndWait(nint serviceHandle, string serviceName, TimeSpan timeout)
    {
        if (!StartServiceW(serviceHandle, 0, 0))
        {
            int err = Marshal.GetLastPInvokeError();
            if (err != ErrorServiceAlreadyRunning)
            {
                throw new Win32Exception(err, $"Unable to start service '{serviceName}'.");
            }
        }

        WaitForState(serviceHandle, serviceName, StateRunning, timeout);
    }

    private static void WaitForState(nint serviceHandle, string serviceName, uint targetState, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (!QueryServiceStatus(serviceHandle, out ServiceStatus status))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Unable to poll status for '{serviceName}'.");
            }

            if (status.DwCurrentState == targetState)
            {
                return;
            }

            Thread.Sleep(250);
        }

        throw new TimeoutException($"Timed out waiting for service '{serviceName}' to reach expected state.");
    }
}

