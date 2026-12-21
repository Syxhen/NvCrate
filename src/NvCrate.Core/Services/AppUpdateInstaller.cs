using System.Diagnostics;
using System.IO.Compression;
using System.Text;

namespace NvCrate.Core.Services;

public interface IAppUpdateInstaller
{
    string ExtractArchiveSafely(string zipPath, string destinationDirectory);
    bool IsDirectoryWritable(string directoryPath);
    void LaunchSwapAndRestartScript(
        string extractedPayloadDirectory,
        string targetInstallDirectory,
        string executableName,
        int currentProcessId,
        bool requiresElevation);
}

public sealed class AppUpdateInstaller : IAppUpdateInstaller
{
    public string ExtractArchiveSafely(string zipPath, string destinationDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);

        if (Directory.Exists(destinationDirectory))
        {
            Directory.Delete(destinationDirectory, recursive: true);
        }

        Directory.CreateDirectory(destinationDirectory);
        string fullRoot = Path.GetFullPath(destinationDirectory);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            fullRoot += Path.DirectorySeparatorChar;
        }

        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }

            string destinationPath = Path.GetFullPath(Path.Combine(fullRoot, entry.FullName));
            if (!destinationPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Archive entry escapes destination directory: {entry.FullName}");
            }

            string? parentDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            entry.ExtractToFile(destinationPath, overwrite: true);
        }

        return fullRoot;
    }

    public bool IsDirectoryWritable(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            return false;
        }

        string probePath = Path.Combine(directoryPath, $".nvcrate_write_probe_{Guid.NewGuid():N}.tmp");
        try
        {
            using (File.Create(probePath))
            {
            }

            File.Delete(probePath);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }

    public void LaunchSwapAndRestartScript(
        string extractedPayloadDirectory,
        string targetInstallDirectory,
        string executableName,
        int currentProcessId,
        bool requiresElevation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(extractedPayloadDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetInstallDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(executableName);

        string stagingDir = Path.GetDirectoryName(extractedPayloadDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            ?? extractedPayloadDirectory;
        string scriptPath = Path.Combine(stagingDir, "apply_update.ps1");

        File.WriteAllText(scriptPath, BuildUpdaterScript(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        string targetClean = targetInstallDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string payloadClean = extractedPayloadDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string stagingClean = stagingDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        string arguments =
            $"-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass " +
            $"-File \"{scriptPath}\" " +
            $"-ParentPid {currentProcessId} " +
            $"-PayloadDir \"{payloadClean}\" " +
            $"-TargetDir \"{targetClean}\" " +
            $"-ExeName \"{executableName}\" " +
            $"-StagingDir \"{stagingClean}\"";

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = arguments,
            WorkingDirectory = stagingClean
        };

        if (requiresElevation)
        {
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            psi.WindowStyle = ProcessWindowStyle.Hidden;
        }
        else
        {
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
        }

        Process.Start(psi);
    }

    internal static string BuildUpdaterScript()
    {
        return """
            param(
                [Parameter(Mandatory = $true)][int]$ParentPid,
                [Parameter(Mandatory = $true)][string]$PayloadDir,
                [Parameter(Mandatory = $true)][string]$TargetDir,
                [Parameter(Mandatory = $true)][string]$ExeName,
                [Parameter(Mandatory = $true)][string]$StagingDir
            )

            $ErrorActionPreference = 'Stop'

            $deadline = (Get-Date).AddSeconds(30)
            while ((Get-Date) -lt $deadline) {
                if (-not (Get-Process -Id $ParentPid -ErrorAction SilentlyContinue)) {
                    break
                }
                Start-Sleep -Milliseconds 300
            }

            Start-Sleep -Milliseconds 400

            $copied = $false
            for ($attempt = 1; $attempt -le 10; $attempt++) {
                try {
                    Copy-Item -Path (Join-Path $PayloadDir '*') -Destination $TargetDir -Recurse -Force
                    $copied = $true
                    break
                } catch {
                    Start-Sleep -Milliseconds 500
                }
            }

            $exePath = Join-Path $TargetDir $ExeName
            if ($copied -and (Test-Path $exePath)) {
                Start-Process -FilePath $exePath -WorkingDirectory $TargetDir
            }

            Start-Sleep -Milliseconds 500
            Remove-Item -Path $StagingDir -Recurse -Force -ErrorAction SilentlyContinue
            """;
    }
}

