using Microsoft.Win32;
using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public interface INvidiaServicesAndFixesService
{
    Task<ServicesAndFixesSnapshot> InspectAsync(CancellationToken cancellationToken = default);
    Task SetTaskEnabledAsync(string fullTaskPath, bool enabled, CancellationToken cancellationToken = default);
    Task SetTelemetryTasksEnabledAsync(
        IEnumerable<NvidiaScheduledTaskInfo> tasks,
        bool enabled,
        CancellationToken cancellationToken = default);
    Task RestartServiceAsync(string serviceName, CancellationToken cancellationToken = default);
    Task SetServiceEnabledAsync(string serviceName, bool enabled, CancellationToken cancellationToken = default);
    Task SetMpoDisabledAsync(bool disableMpo, CancellationToken cancellationToken = default);
    Task<NvidiaLogCleanupResult> CleanLogFoldersAsync(
        IEnumerable<NvidiaLogFolderInfo> folders,
        CancellationToken cancellationToken = default);
}

public sealed class NvidiaServicesAndFixesService : INvidiaServicesAndFixesService
{
    public const int MpoDisabledValue = 5;

    private static readonly TimeSpan ServiceTransitionTimeout = TimeSpan.FromSeconds(15);

    private static readonly string[] KnownServicePrefixes =
    [
        "NVDisplay",
        "NvContainer",
        "NvTelemetry",
        "NvBroadcast",
        "NvFrameView"
    ];

    private readonly IScheduledTaskRunner _taskRunner;
    private readonly IWindowsServiceControlClient _serviceClient;
    private readonly IMpoRegistryStore _mpoStore;
    private readonly IReadOnlyList<NvidiaLogFolderDescriptor> _logDescriptors;

    public NvidiaServicesAndFixesService(
        IScheduledTaskRunner? taskRunner = null,
        IWindowsServiceControlClient? serviceClient = null,
        IMpoRegistryStore? mpoStore = null,
        IReadOnlyList<NvidiaLogFolderDescriptor>? logDescriptors = null)
    {
        _taskRunner = taskRunner ?? new WindowsSchtasksRunner();
        _serviceClient = serviceClient ?? new WindowsServiceControlClient();
        _mpoStore = mpoStore ?? new WindowsMpoRegistryStore();
        _logDescriptors = logDescriptors ?? CreateDefaultLogDescriptors();
    }

    public static IReadOnlyList<NvidiaLogFolderDescriptor> CreateDefaultLogDescriptors()
    {
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return
        [
            new("nv-telemetry-programdata", Path.Combine(programData, "NVIDIA Corporation", "NvTelemetry"), RequiresElevation: true),
            new("nv-telemetry-local", Path.Combine(localAppData, "NVIDIA Corporation", "NvTelemetry"), RequiresElevation: false),
            new("nv-crashdumps", Path.Combine(programData, "NVIDIA Corporation", "CrashDumps"), RequiresElevation: true),
            new("nv-app-logs", Path.Combine(localAppData, "NVIDIA Corporation", "NVIDIA App", "Logs"), RequiresElevation: false)
        ];
    }

    public static List<(string TaskName, string FullTaskPath, NvidiaTaskCategory Category)> ParseCsvTaskPaths(string? csvOutput) =>
        NvidiaTaskParser.ParseCsvTaskPaths(csvOutput);

    public static bool ParseTaskXmlEnabled(string? xml) => NvidiaTaskParser.ParseTaskXmlEnabled(xml);

    public static string StripTaskGuidSuffix(string rawTaskName) => NvidiaTaskParser.StripTaskGuidSuffix(rawTaskName);

    public static MpoFixState EvaluateMpoState(int? rawOverlayTestMode) => rawOverlayTestMode switch
    {
        null or 0 => MpoFixState.DefaultEnabled,
        MpoDisabledValue => MpoFixState.DisabledByOverlayTestMode,
        _ => MpoFixState.CustomValue
    };

    public Task<ServicesAndFixesSnapshot> InspectAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            List<NvidiaScheduledTaskInfo> tasks = InspectScheduledTasks(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            List<NvidiaWindowsServiceInfo> services = InspectWindowsServices(cancellationToken);
            int? rawMpo = _mpoStore.ReadOverlayTestMode();
            List<NvidiaLogFolderInfo> logFolders = InspectLogFolders(cancellationToken);
            return new ServicesAndFixesSnapshot(tasks, services, EvaluateMpoState(rawMpo), rawMpo, logFolders);
        }, cancellationToken);

    public Task SetTaskEnabledAsync(string fullTaskPath, bool enabled, CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            _taskRunner.SetTaskEnabled(fullTaskPath, enabled);
        }, cancellationToken);

    public Task SetTelemetryTasksEnabledAsync(
        IEnumerable<NvidiaScheduledTaskInfo> tasks,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        List<NvidiaScheduledTaskInfo> targets = tasks
            .Where(t => t.Category == NvidiaTaskCategory.Telemetry && t.IsEnabled != enabled)
            .ToList();

        return Task.Run(() =>
        {
            foreach (NvidiaScheduledTaskInfo task in targets)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _taskRunner.SetTaskEnabled(task.FullTaskPath, enabled);
            }
        }, cancellationToken);
    }

    public Task RestartServiceAsync(string serviceName, CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            _serviceClient.RestartService(serviceName, ServiceTransitionTimeout);
        }, cancellationToken);

    public Task SetServiceEnabledAsync(string serviceName, bool enabled, CancellationToken cancellationToken = default)
    {
        if (!enabled && serviceName.Equals("NVDisplay.ContainerLocalSystem", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Disabling the NVIDIA Display Container is blocked to prevent display issues.");
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            ServiceStartModeKind targetMode = enabled ? ServiceStartModeKind.Automatic : ServiceStartModeKind.Disabled;
            _serviceClient.SetServiceStartMode(serviceName, targetMode, stopIfDisabling: !enabled, ServiceTransitionTimeout);
        }, cancellationToken);
    }

    public Task SetMpoDisabledAsync(bool disableMpo, CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            _mpoStore.WriteOverlayTestMode(disableMpo ? MpoDisabledValue : null);
        }, cancellationToken);

    public Task<NvidiaLogCleanupResult> CleanLogFoldersAsync(
        IEnumerable<NvidiaLogFolderInfo> folders,
        CancellationToken cancellationToken = default)
    {
        List<NvidiaLogFolderInfo> targetList = folders.ToList();
        return Task.Run(() =>
        {
            int deletedFiles = 0;
            int skippedLocked = 0;
            long freedBytes = 0;

            foreach (NvidiaLogFolderInfo folder in targetList)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Directory.Exists(folder.FolderPath))
                {
                    continue;
                }

                foreach (string filePath in EnumerateFilesSafe(folder.FolderPath))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        var info = new FileInfo(filePath);
                        long size = info.Exists ? info.Length : 0;
                        if (info.IsReadOnly)
                        {
                            info.IsReadOnly = false;
                        }

                        File.Delete(filePath);
                        deletedFiles++;
                        freedBytes += size;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        skippedLocked++;
                    }
                }

                DeleteEmptySubdirectories(folder.FolderPath);
            }

            return new NvidiaLogCleanupResult(deletedFiles, skippedLocked, freedBytes);
        }, cancellationToken);
    }

    private List<NvidiaScheduledTaskInfo> InspectScheduledTasks(CancellationToken cancellationToken)
    {
        List<(string TaskName, string FullTaskPath, NvidiaTaskCategory Category)> discovered =
            NvidiaTaskParser.ParseCsvTaskPaths(_taskRunner.QueryCsvNoHeader());
        var tasks = new List<NvidiaScheduledTaskInfo>(discovered.Count);
        foreach ((string taskName, string fullTaskPath, NvidiaTaskCategory category) in discovered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool isEnabled = NvidiaTaskParser.ParseTaskXmlEnabled(_taskRunner.QueryTaskXml(fullTaskPath));
            tasks.Add(new NvidiaScheduledTaskInfo(taskName, fullTaskPath, category, isEnabled));
        }

        return tasks;
    }

    private List<NvidiaWindowsServiceInfo> InspectWindowsServices(CancellationToken cancellationToken)
    {
        var services = new List<NvidiaWindowsServiceInfo>();
        if (!OperatingSystem.IsWindows())
        {
            return services;
        }

        try
        {
            using RegistryKey? servicesRoot = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services", writable: false);
            if (servicesRoot is null)
            {
                return services;
            }

            foreach (string serviceName in servicesRoot.GetSubKeyNames())
            {
                cancellationToken.ThrowIfCancellationRequested();
                using RegistryKey? key = servicesRoot.OpenSubKey(serviceName, writable: false);
                if (key is null)
                {
                    continue;
                }

                int? typeVal = key.GetValue("Type") as int?;
                // Exclude kernel/filesystem drivers (keep Win32 service types only).
                if (typeVal is null || (typeVal.Value & 0x30) == 0)
                {
                    continue;
                }

                string displayName = key.GetValue("DisplayName") as string ?? serviceName;
                if (!IsCandidateServiceName(serviceName) && !displayName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                int rawStart = key.GetValue("Start") is int s ? s : -1;
                (NvidiaServiceRole role, bool canRestart, bool canDisable) =
                    WindowsServiceControlClient.ClassifyServiceRole(serviceName, displayName);
                services.Add(new NvidiaWindowsServiceInfo(
                    serviceName,
                    displayName,
                    role,
                    _serviceClient.QueryRunState(serviceName),
                    WindowsServiceControlClient.MapStartMode(rawStart),
                    canRestart,
                    canDisable));
            }
        }
        catch
        {
            // Registry read failure should not crash the page.
        }

        return services
            .OrderBy(s => s.Role)
            .ThenBy(s => s.ServiceName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private List<NvidiaLogFolderInfo> InspectLogFolders(CancellationToken cancellationToken)
    {
        var list = new List<NvidiaLogFolderInfo>(_logDescriptors.Count);
        foreach (NvidiaLogFolderDescriptor descriptor in _logDescriptors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(descriptor.FolderPath))
            {
                list.Add(new(descriptor.Id, descriptor.FolderPath, descriptor.RequiresElevation, Exists: false, FileCount: 0, TotalBytes: 0));
                continue;
            }

            int fileCount = 0;
            long totalBytes = 0;
            foreach (string file in EnumerateFilesSafe(descriptor.FolderPath))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var info = new FileInfo(file);
                    if (info.Exists)
                    {
                        fileCount++;
                        totalBytes += info.Length;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Skip unreadable or protected entry.
                }
            }

            list.Add(new(descriptor.Id, descriptor.FolderPath, descriptor.RequiresElevation, Exists: true, fileCount, totalBytes));
        }

        return list;
    }

    private static bool IsCandidateServiceName(string serviceName) =>
        serviceName.Equals("FvSvc", StringComparison.OrdinalIgnoreCase) ||
        KnownServicePrefixes.Any(prefix => serviceName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    private static List<string> EnumerateFilesSafe(string rootDirectory)
    {
        var results = new List<string>();
        var pending = new Stack<string>();
        pending.Push(rootDirectory);
        while (pending.Count > 0)
        {
            string current = pending.Pop();
            try { results.AddRange(Directory.GetFiles(current)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            try { foreach (string sub in Directory.GetDirectories(current)) pending.Push(sub); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        return results;
    }

    private static void DeleteEmptySubdirectories(string rootDirectory)
    {
        try
        {
            foreach (string subDir in Directory.GetDirectories(rootDirectory))
            {
                DeleteEmptySubdirectories(subDir);
                try { if (!Directory.EnumerateFileSystemEntries(subDir).Any()) Directory.Delete(subDir, recursive: false); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
