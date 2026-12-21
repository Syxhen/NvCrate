using System.ComponentModel;
using System.Diagnostics;

namespace NvCrate.App.Services;

public interface IElevationService
{
    bool TryRestartAsAdministrator();
    void OpenFolderInExplorer(string path);
    Task<int?> RunOfficialNgxUpdaterAsync(string updaterExePath, CancellationToken cancellationToken = default);
}

public sealed class ElevationService : IElevationService
{
    public bool TryRestartAsAdministrator()
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            return false;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas"
            };

            Process.Start(startInfo);
            return true;
        }
        catch (Win32Exception)
        {
            // User declined the UAC prompt.
            return false;
        }
    }

    public void OpenFolderInExplorer(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        string target = Directory.Exists(path)
            ? path
            : Path.GetDirectoryName(path) ?? path;

        if (!Directory.Exists(target))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{target}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvCrate] Failed to open Explorer for '{target}': {ex.Message}");
        }
    }

    public async Task<int?> RunOfficialNgxUpdaterAsync(string updaterExePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(updaterExePath) || !File.Exists(updaterExePath))
        {
            return null;
        }

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = updaterExePath,
                WorkingDirectory = Path.GetDirectoryName(updaterExePath) ?? string.Empty,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        if (!process.Start())
        {
            return null;
        }

        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return process.ExitCode;
    }
}

