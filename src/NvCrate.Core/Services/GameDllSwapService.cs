using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public interface IGameDllSwapService
{
    Task<IReadOnlyList<LocalDllCandidate>> DiscoverLocalCandidatesAsync(
        string? driverStorePath,
        string? ngxModelsPath,
        CancellationToken cancellationToken = default);

    Task SwapDllAsync(
        string targetGameDllPath,
        string sourceDllPath,
        CancellationToken cancellationToken = default);

    Task RestoreOriginalDllAsync(
        string targetGameDllPath,
        CancellationToken cancellationToken = default);
}

public sealed class GameDllSwapService : IGameDllSwapService
{
    private static readonly (string FileName, GameDllKind Kind, string NgxModelFolder)[] DlssTargets =
    [
        ("nvngx_dlss.dll", GameDllKind.DlssSuperResolution, "dlss"),
        ("nvngx_dlssd.dll", GameDllKind.DlssRayReconstruction, "dlssd"),
        ("nvngx_dlssg.dll", GameDllKind.DlssFrameGeneration, "dlssg")
    ];

    public Task<IReadOnlyList<LocalDllCandidate>> DiscoverLocalCandidatesAsync(
        string? driverStorePath,
        string? ngxModelsPath,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<LocalDllCandidate>>(() =>
        {
            var candidates = new List<LocalDllCandidate>();

            // 1. DriverStore signed built-in DLSS DLLs
            if (!string.IsNullOrWhiteSpace(driverStorePath) && Directory.Exists(driverStorePath))
            {
                foreach ((string fileName, GameDllKind kind, _) in DlssTargets)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string path = Path.Combine(driverStorePath, fileName);
                    if (!File.Exists(path) || !IsPeBinary(path))
                    {
                        continue;
                    }

                    AddCandidateIfValid(candidates, "DriverStore", path, fileName, kind);
                }
            }

            // 2. Local NGX models (PE-formatted .bin payloads for dlss/dlssd/dlssg and Streamline .dlls)
            if (!string.IsNullOrWhiteSpace(ngxModelsPath) && Directory.Exists(ngxModelsPath))
            {
                foreach ((string fileName, GameDllKind kind, string modelFolder) in DlssTargets)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string versionsDir = Path.Combine(ngxModelsPath, modelFolder, "versions");
                    if (!Directory.Exists(versionsDir))
                    {
                        continue;
                    }

                    foreach (string binFile in EnumerateFilesRecursiveSafe(versionsDir, "*.bin"))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!IsPeBinary(binFile))
                        {
                            continue;
                        }

                        AddCandidateIfValid(candidates, "NGX OTA cache", binFile, fileName, kind);
                    }
                }

                // Streamline child plugin folders
                foreach (string modelDir in EnumerateDirectoriesSafe(ngxModelsPath))
                {
                    string folderName = Path.GetFileName(modelDir);
                    if (!folderName.StartsWith("sl_", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string versionsDir = Path.Combine(modelDir, "versions");
                    if (!Directory.Exists(versionsDir))
                    {
                        continue;
                    }

                    foreach (string dllFile in EnumerateFilesRecursiveSafe(versionsDir, "sl.*.dll"))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string fileName = Path.GetFileName(dllFile);
                        GameDllKind kind = fileName.Equals("sl.interposer.dll", StringComparison.OrdinalIgnoreCase)
                            ? GameDllKind.StreamlineInterposer
                            : GameDllKind.StreamlinePlugin;
                        AddCandidateIfValid(candidates, "NGX Streamline", dllFile, fileName, kind);
                    }
                }
            }

            // Deduplicate by (TargetFileName, VersionString) preferring DriverStore / newest
            return candidates
                .GroupBy(c => $"{c.TargetFileName}|{c.VersionString}", StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(c => c.TargetFileName, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(c => c.ParsedVersion)
                .ThenByDescending(c => c.VersionString, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }, cancellationToken);
    }

    public Task SwapDllAsync(
        string targetGameDllPath,
        string sourceDllPath,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!File.Exists(targetGameDllPath))
            {
                throw new FileNotFoundException("Target game DLL was not found.", targetGameDllPath);
            }

            if (!File.Exists(sourceDllPath))
            {
                throw new FileNotFoundException("Replacement DLL source was not found.", sourceDllPath);
            }

            if (!IsPeBinary(sourceDllPath))
            {
                throw new InvalidOperationException("Selected replacement file is not a valid Windows PE DLL binary.");
            }

            string backupPath = targetGameDllPath + GameLibraryScanner.BackupExtension;
            if (!File.Exists(backupPath))
            {
                File.Copy(targetGameDllPath, backupPath, overwrite: false);
            }

            File.Copy(sourceDllPath, targetGameDllPath, overwrite: true);
        }, cancellationToken);
    }

    public Task RestoreOriginalDllAsync(
        string targetGameDllPath,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            string backupPath = targetGameDllPath + GameLibraryScanner.BackupExtension;
            if (!File.Exists(backupPath))
            {
                throw new FileNotFoundException("No NvCrate backup exists for this game DLL.", backupPath);
            }

            File.Copy(backupPath, targetGameDllPath, overwrite: true);
            File.Delete(backupPath);
        }, cancellationToken);
    }

    private static void AddCandidateIfValid(
        List<LocalDllCandidate> candidates,
        string sourceLabel,
        string filePath,
        string targetFileName,
        GameDllKind kind)
    {
        string? versionText = GameLibraryScanner.ReadFileVersion(filePath);
        if (string.IsNullOrWhiteSpace(versionText))
        {
            return;
        }

        Version? parsed = Version.TryParse(versionText, out Version? v) ? v : null;
        long size = new FileInfo(filePath).Length;
        candidates.Add(new LocalDllCandidate(
            sourceLabel,
            filePath,
            targetFileName,
            kind,
            versionText,
            parsed,
            size));
    }

    internal static bool IsPeBinary(string filePath)
    {
        try
        {
            Span<byte> header = stackalloc byte[2];
            using FileStream fs = File.OpenRead(filePath);
            int read = fs.Read(header);
            return read == 2 && header[0] == (byte)'M' && header[1] == (byte)'Z';
        }
        catch
        {
            return false;
        }
    }

    private static IEnumerable<string> EnumerateFilesRecursiveSafe(string root, string pattern)
    {
        try
        {
            return Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories);
        }
        catch
        {
            return [];
        }
    }

    private static string[] EnumerateDirectoriesSafe(string root)
    {
        try
        {
            return Directory.GetDirectories(root);
        }
        catch
        {
            return [];
        }
    }
}
