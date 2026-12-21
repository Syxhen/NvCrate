using NvCrate.Core.Models;
using NvCrate.Core.Services;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class NvidiaServicesAndFixesTests : IDisposable
{
    private readonly string _tempRoot;

    public NvidiaServicesAndFixesTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "NvCrate_ServicesTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void ParseCsvTaskPaths_FiltersNvidiaTasksAcrossLocales()
    {
        const string csv = """
            "\NvTmRep_CrashReport1_{B2FE1952}","19/12/2026 12:00:00","Pronto"
            "\NvTmMon_{B2FE1952}","N/D","Disabilitato"
            "\NvProfileUpdaterOnLogon_{B2FE1952}","N/A","Ready"
            "\NvDriverUpdateCheckDaily_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}","N/A","Ready"
            "\NVIDIA App SelfUpdate_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}","N/A","Ready"
            "\NVIDIA\CustomHelper","N/A","Ready"
            "\Microsoft\Windows\Defrag\ScheduledDefrag","N/A","Ready"
            "\NvTmRep_CrashReport1_{B2FE1952}","19/12/2026 12:00:00","Pronto"
            """;

        List<(string TaskName, string FullTaskPath, NvidiaTaskCategory Category)> tasks =
            NvidiaServicesAndFixesService.ParseCsvTaskPaths(csv);

        Assert.Equal(6, tasks.Count);
        Assert.Contains(tasks, t => t.TaskName == "NvTmRep_CrashReport1_{B2FE1952}" && t.Category == NvidiaTaskCategory.Telemetry);
        Assert.Contains(tasks, t => t.TaskName == "NvTmMon_{B2FE1952}" && t.Category == NvidiaTaskCategory.Telemetry);
        Assert.Contains(tasks, t => t.TaskName == "NvProfileUpdaterOnLogon_{B2FE1952}" && t.Category == NvidiaTaskCategory.ProfileUpdater);
        Assert.Contains(tasks, t => t.TaskName == "NvDriverUpdateCheckDaily_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}" && t.Category == NvidiaTaskCategory.Updater);
        Assert.Contains(tasks, t => t.TaskName == "NVIDIA App SelfUpdate_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}" && t.Category == NvidiaTaskCategory.Updater);
        Assert.Contains(tasks, t => t.TaskName == "CustomHelper" && t.Category == NvidiaTaskCategory.BackgroundHelper);
    }

    [Theory]
    [InlineData("NvDriverUpdateCheckDaily_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}", "NvDriverUpdateCheckDaily")]
    [InlineData("NVIDIA App SelfUpdate_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}", "NVIDIA App SelfUpdate")]
    [InlineData("NvTmRep_CrashReport1_{B2FE1952}", "NvTmRep_CrashReport1")]
    [InlineData("CustomTask", "CustomTask")]
    public void StripTaskGuidSuffix_RemovesTrailingGuid(string raw, string expected)
    {
        Assert.Equal(expected, NvidiaServicesAndFixesService.StripTaskGuidSuffix(raw));
    }

    [Fact]
    public void ParseTaskXmlEnabled_HandlesTrueFalseAndOmittedDefault()
    {
        const string xmlDisabled = """
            <?xml version="1.0" encoding="UTF-16"?>
            <Task xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Settings><Enabled>false</Enabled></Settings>
            </Task>
            """;
        const string xmlEnabled = """
            <Task xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Settings><Enabled>true</Enabled></Settings>
            </Task>
            """;
        const string xmlOmitted = """
            <Task xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Settings><Hidden>false</Hidden></Settings>
            </Task>
            """;

        Assert.False(NvidiaServicesAndFixesService.ParseTaskXmlEnabled(xmlDisabled));
        Assert.True(NvidiaServicesAndFixesService.ParseTaskXmlEnabled(xmlEnabled));
        Assert.True(NvidiaServicesAndFixesService.ParseTaskXmlEnabled(xmlOmitted));
        Assert.True(NvidiaServicesAndFixesService.ParseTaskXmlEnabled(null));
    }

    [Fact]
    public void ClassifyServiceRole_ProtectsDisplayContainerAndFlagsTelemetry()
    {
        (NvidiaServiceRole displayRole, bool displayRestart, bool displayDisable) =
            WindowsServiceControlClient.ClassifyServiceRole("NVDisplay.ContainerLocalSystem", "NVIDIA Display Container LS");
        Assert.Equal(NvidiaServiceRole.DisplayCritical, displayRole);
        Assert.True(displayRestart);
        Assert.False(displayDisable);

        (NvidiaServiceRole telemetryRole, bool telemetryRestart, bool telemetryDisable) =
            WindowsServiceControlClient.ClassifyServiceRole("NvTelemetryContainer", "NVIDIA Telemetry Container");
        Assert.Equal(NvidiaServiceRole.Telemetry, telemetryRole);
        Assert.False(telemetryRestart);
        Assert.True(telemetryDisable);

        (NvidiaServiceRole appRole, bool appRestart, bool appDisable) =
            WindowsServiceControlClient.ClassifyServiceRole("NvContainerLocalSystem", "NVIDIA LocalSystem Container");
        Assert.Equal(NvidiaServiceRole.AppContainer, appRole);
        Assert.True(appRestart);
        Assert.True(appDisable);
    }

    [Fact]
    public async Task MpoFix_ReadDisableAndRestoreRoundTrip()
    {
        var mpoStore = new FakeMpoRegistryStore();
        var service = new NvidiaServicesAndFixesService(
            new FakeScheduledTaskRunner(),
            new FakeServiceClient(),
            mpoStore,
            []);

        ServicesAndFixesSnapshot initial = await service.InspectAsync();
        Assert.Equal(MpoFixState.DefaultEnabled, initial.MpoState);
        Assert.Null(initial.RawOverlayTestMode);

        await service.SetMpoDisabledAsync(true);
        ServicesAndFixesSnapshot disabled = await service.InspectAsync();
        Assert.Equal(MpoFixState.DisabledByOverlayTestMode, disabled.MpoState);
        Assert.Equal(NvidiaServicesAndFixesService.MpoDisabledValue, disabled.RawOverlayTestMode);

        await service.SetMpoDisabledAsync(false);
        ServicesAndFixesSnapshot restored = await service.InspectAsync();
        Assert.Equal(MpoFixState.DefaultEnabled, restored.MpoState);
        Assert.Null(restored.RawOverlayTestMode);
    }

    [Fact]
    public async Task CleanLogFoldersAsync_DeletesUnlockedFilesAndSkipsLockedFiles()
    {
        string logDir = Path.Combine(_tempRoot, "NvTelemetry");
        string subDir = Path.Combine(logDir, "events");
        Directory.CreateDirectory(subDir);

        string removablePath = Path.Combine(subDir, "old.log");
        string lockedPath = Path.Combine(logDir, "active.log");
        await File.WriteAllBytesAsync(removablePath, new byte[128]);
        await File.WriteAllBytesAsync(lockedPath, new byte[64]);

        var service = new NvidiaServicesAndFixesService(
            new FakeScheduledTaskRunner(),
            new FakeServiceClient(),
            new FakeMpoRegistryStore(),
            [new NvidiaLogFolderDescriptor("nv-telemetry-test", logDir, RequiresElevation: false)]);

        ServicesAndFixesSnapshot snapshot = await service.InspectAsync();
        NvidiaLogFolderInfo folder = Assert.Single(snapshot.LogFolders);
        Assert.Equal(2, folder.FileCount);
        Assert.Equal(192, folder.TotalBytes);

        NvidiaLogCleanupResult result;
        await using (new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            result = await service.CleanLogFoldersAsync(snapshot.LogFolders);
        }

        Assert.Equal(1, result.DeletedFiles);
        Assert.Equal(1, result.SkippedLockedFiles);
        Assert.Equal(128, result.FreedBytes);
        Assert.True(Directory.Exists(logDir));
        Assert.False(File.Exists(removablePath));
        Assert.False(Directory.Exists(subDir));
        Assert.True(File.Exists(lockedPath));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup failures.
        }
    }

    private sealed class FakeMpoRegistryStore : IMpoRegistryStore
    {
        private int? _value;
        public int? ReadOverlayTestMode() => _value;
        public void WriteOverlayTestMode(int? value) => _value = value;
    }

    private sealed class FakeScheduledTaskRunner : IScheduledTaskRunner
    {
        public string QueryCsvNoHeader() => string.Empty;
        public string? QueryTaskXml(string fullTaskPath) => null;
        public void SetTaskEnabled(string fullTaskPath, bool enabled) { }
    }

    private sealed class FakeServiceClient : IWindowsServiceControlClient
    {
        public ServiceRunState QueryRunState(string serviceName) => ServiceRunState.Stopped;
        public void RestartService(string serviceName, TimeSpan timeout) { }
        public void SetServiceStartMode(string serviceName, ServiceStartModeKind startMode, bool stopIfDisabling, TimeSpan timeout) { }
    }
}

