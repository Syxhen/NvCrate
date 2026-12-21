using System.Diagnostics;
using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public interface IGameLibraryScanner
{
    Task<IReadOnlyList<DiscoveredGame>> ScanGamesAsync(
        IEnumerable<string>? customFolders = null,
        CancellationToken cancellationToken = default);
}

public sealed class GameLibraryScanner : IGameLibraryScanner
{
    public const string BackupExtension = ".nvcrate.bak";

    private static readonly Dictionary<string, GameDllKind> TrackedDllNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["nvngx_dlss.dll"] = GameDllKind.DlssSuperResolution,
        ["nvngx_dlssd.dll"] = GameDllKind.DlssRayReconstruction,
        ["nvngx_dlssg.dll"] = GameDllKind.DlssFrameGeneration,
        ["sl.interposer.dll"] = GameDllKind.StreamlineInterposer,
        ["sl.dlss.dll"] = GameDllKind.StreamlinePlugin,
        ["sl.dlss_d.dll"] = GameDllKind.StreamlinePlugin,
        ["sl.dlss_g.dll"] = GameDllKind.StreamlinePlugin,
        ["sl.reflex.dll"] = GameDllKind.StreamlinePlugin,
        ["sl.pcl.dll"] = GameDllKind.StreamlinePlugin,
        ["sl.nis.dll"] = GameDllKind.StreamlinePlugin,
        ["sl.common.dll"] = GameDllKind.StreamlinePlugin
    };

    private static readonly string[] AntiCheatDirectoryMarkers =
    [
        "EasyAntiCheat",
        "BattlEye",
        "Riot Vanguard",
        "EAAntiCheat"
    ];

    private readonly bool _includeInstalledStores;

    public GameLibraryScanner(bool includeInstalledStores = true)
    {
        _includeInstalledStores = includeInstalledStores;
    }

    public static IReadOnlyList<(string Name, string InstallPath)> ParseSteamLibraryRoot(string steamRootPath) =>
        GameStoreManifestParsers.ParseSteamLibraryRoot(steamRootPath);

    public static IReadOnlyList<(string Name, string InstallPath)> ParseEpicManifestsDirectory(string manifestsDir) =>
        GameStoreManifestParsers.ParseEpicManifestsDirectory(manifestsDir);

    public Task<IReadOnlyList<DiscoveredGame>> ScanGamesAsync(
        IEnumerable<string>? customFolders = null,
        CancellationToken cancellationToken = default)
    {
        List<string> customList = customFolders?.Where(p => !string.IsNullOrWhiteSpace(p)).ToList() ?? [];

        return Task.Run<IReadOnlyList<DiscoveredGame>>(() =>
        {
            var candidates = new List<(string Name, string InstallPath, GameStoreSource Source)>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddCandidate(string name, string path, GameStoreSource source)
            {
                if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
                {
                    return;
                }

                string normalized = Path.GetFullPath(path).TrimEnd('\\', '/');
                if (seenPaths.Add(normalized))
                {
                    candidates.Add((string.IsNullOrWhiteSpace(name) ? Path.GetFileName(normalized) : name, normalized, source));
                }
            }

            if (_includeInstalledStores)
            {
                foreach ((string name, string path) in GameStoreManifestParsers.DiscoverSteamGames())
                {
                    AddCandidate(name, path, GameStoreSource.Steam);
                }

                foreach ((string name, string path) in GameStoreManifestParsers.DiscoverEpicGames())
                {
                    AddCandidate(name, path, GameStoreSource.EpicGames);
                }

                foreach ((string name, string path) in GameStoreManifestParsers.DiscoverGogGames())
                {
                    AddCandidate(name, path, GameStoreSource.Gog);
                }
            }

            foreach (string folder in customList)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Directory.Exists(folder))
                {
                    continue;
                }

                if (HasDirectOrShallowTrackedDlls(folder))
                {
                    AddCandidate(Path.GetFileName(folder.TrimEnd('\\', '/')), folder, GameStoreSource.CustomFolder);
                }
                else
                {
                    foreach (string subDir in EnumerateDirectoriesSafe(folder))
                    {
                        AddCandidate(Path.GetFileName(subDir), subDir, GameStoreSource.CustomFolder);
                    }
                }
            }

            var discovered = new List<DiscoveredGame>();
            foreach ((string name, string installPath, GameStoreSource source) in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                List<GameDllEntry> dlls = ScanGameDirectoryForDlls(installPath, cancellationToken);
                if (dlls.Count == 0)
                {
                    continue;
                }

                discovered.Add(new DiscoveredGame(name, installPath, source, DetectAntiCheat(installPath), dlls));
            }

            return discovered
                .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }, cancellationToken);
    }

    internal static string? ReadFileVersion(string filePath)
    {
        try
        {
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(filePath);
            string? normalized = NvidiaGpuArchResolver.NormalizeVersionString(info.FileVersion ?? info.ProductVersion);
            if (!string.IsNullOrWhiteSpace(normalized))
            {
                return normalized;
            }

            if (info.FileMajorPart > 0 || info.FileMinorPart > 0)
            {
                return $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}.{info.FilePrivatePart}";
            }
        }
        catch
        {
            // Non-PE or unreadable file.
        }

        return null;
    }

    private static List<GameDllEntry> ScanGameDirectoryForDlls(
        string installPath,
        CancellationToken cancellationToken)
    {
        var entries = new List<GameDllEntry>();
        var stack = new Stack<(string Dir, int Depth)>();
        stack.Push((installPath, 0));

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (string current, int depth) = stack.Pop();

            foreach (string file in EnumerateFilesSafe(current, "*.dll"))
            {
                string fileName = Path.GetFileName(file);
                if (!TrackedDllNames.TryGetValue(fileName, out GameDllKind kind))
                {
                    continue;
                }

                string backupPath = file + BackupExtension;
                bool hasBackup = File.Exists(backupPath);
                entries.Add(new GameDllEntry(
                    file,
                    fileName,
                    kind,
                    ReadFileVersion(file),
                    SafeFileLength(file),
                    hasBackup,
                    hasBackup ? ReadFileVersion(backupPath) : null));
            }

            if (depth >= 6)
            {
                continue;
            }

            foreach (string subDir in EnumerateDirectoriesSafe(current))
            {
                string dirName = Path.GetFileName(subDir);
                if (dirName.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                    dirName.Equals("node_modules", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                stack.Push((subDir, depth + 1));
            }
        }

        return entries
            .OrderBy(e => e.Kind)
            .ThenBy(e => e.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool HasDirectOrShallowTrackedDlls(string folder) =>
        EnumerateFilesSafe(folder, "*.dll")
            .Any(file => TrackedDllNames.ContainsKey(Path.GetFileName(file)));

    private static bool DetectAntiCheat(string installPath)
    {
        if (AntiCheatDirectoryMarkers.Any(marker => Directory.Exists(Path.Combine(installPath, marker))))
        {
            return true;
        }

        return EnumerateDirectoriesSafe(installPath)
            .Select(Path.GetFileName)
            .Any(name => name is not null && AntiCheatDirectoryMarkers.Any(m => name.Contains(m, StringComparison.OrdinalIgnoreCase)));
    }

    private static long SafeFileLength(string filePath)
    {
        try { return new FileInfo(filePath).Length; }
        catch { return 0; }
    }

    private static string[] EnumerateFilesSafe(string directory, string pattern)
    {
        try { return Directory.GetFiles(directory, pattern); }
        catch { return []; }
    }

    private static string[] EnumerateDirectoriesSafe(string directory)
    {
        try { return Directory.GetDirectories(directory); }
        catch { return []; }
    }
}
