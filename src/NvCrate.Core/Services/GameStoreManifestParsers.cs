using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NvCrate.Core.Services;

public static partial class GameStoreManifestParsers
{
    public static IReadOnlyList<(string Name, string InstallPath)> DiscoverSteamGames()
    {
        string? steamPath = null;
        try
        {
            using RegistryKey? hkcu = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Valve\Steam");
            steamPath = hkcu?.GetValue("SteamPath") as string;
            if (string.IsNullOrWhiteSpace(steamPath))
            {
                using RegistryKey? hklm = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
                steamPath = hklm?.GetValue("InstallPath") as string;
            }
        }
        catch
        {
            // Registry inaccessible.
        }

        return string.IsNullOrWhiteSpace(steamPath)
            ? []
            : ParseSteamLibraryRoot(steamPath.Replace('/', '\\'));
    }

    public static IReadOnlyList<(string Name, string InstallPath)> DiscoverEpicGames()
    {
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string manifestsDir = Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests");
        return ParseEpicManifestsDirectory(manifestsDir);
    }

    public static List<(string Name, string InstallPath)> DiscoverGogGames()
    {
        var games = new List<(string Name, string InstallPath)>();
        try
        {
            using RegistryKey? root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
            if (root is null)
            {
                return games;
            }

            foreach (string subKeyName in root.GetSubKeyNames())
            {
                using RegistryKey? gameKey = root.OpenSubKey(subKeyName);
                string? path = gameKey?.GetValue("path") as string;
                if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
                {
                    continue;
                }

                string name = gameKey?.GetValue("gameName") as string ?? Path.GetFileName(path);
                games.Add((name, path));
            }
        }
        catch
        {
            // Registry inaccessible.
        }

        return games;
    }

    public static IReadOnlyList<(string Name, string InstallPath)> ParseSteamLibraryRoot(string steamRootPath)
    {
        var games = new List<(string Name, string InstallPath)>();
        var libraryPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(steamRootPath))
        {
            libraryPaths.Add(steamRootPath);
        }

        string vdfPath = Path.Combine(steamRootPath, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdfPath))
        {
            try
            {
                string vdfText = File.ReadAllText(vdfPath);
                foreach (Match match in VdfPathRegex().Matches(vdfText))
                {
                    string rawPath = match.Groups[1].Value.Replace(@"\\", @"\", StringComparison.Ordinal);
                    if (Directory.Exists(rawPath))
                    {
                        libraryPaths.Add(rawPath);
                    }
                }
            }
            catch (IOException)
            {
                // Ignore unreadable Steam library manifest.
            }
        }

        foreach (string libraryRoot in libraryPaths)
        {
            string steamAppsDir = Path.Combine(libraryRoot, "steamapps");
            if (!Directory.Exists(steamAppsDir))
            {
                continue;
            }

            foreach (string acfPath in EnumerateFilesSafe(steamAppsDir, "appmanifest_*.acf"))
            {
                try
                {
                    string acfText = File.ReadAllText(acfPath);
                    Match nameMatch = AcfNameRegex().Match(acfText);
                    Match dirMatch = AcfInstallDirRegex().Match(acfText);
                    if (!dirMatch.Success)
                    {
                        continue;
                    }

                    string installDir = dirMatch.Groups[1].Value;
                    string fullPath = Path.Combine(steamAppsDir, "common", installDir);
                    if (Directory.Exists(fullPath))
                    {
                        string displayName = nameMatch.Success ? nameMatch.Groups[1].Value : installDir;
                        games.Add((displayName, fullPath));
                    }
                }
                catch (IOException)
                {
                    // Skip unreadable app manifest.
                }
            }
        }

        return games;
    }

    public static IReadOnlyList<(string Name, string InstallPath)> ParseEpicManifestsDirectory(string manifestsDir)
    {
        var games = new List<(string Name, string InstallPath)>();
        if (!Directory.Exists(manifestsDir))
        {
            return games;
        }

        foreach (string itemFile in EnumerateFilesSafe(manifestsDir, "*.item"))
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(itemFile));
                JsonElement root = doc.RootElement;
                if (!root.TryGetProperty("InstallLocation", out JsonElement locProp))
                {
                    continue;
                }

                string? installLocation = locProp.GetString();
                if (string.IsNullOrWhiteSpace(installLocation) || !Directory.Exists(installLocation))
                {
                    continue;
                }

                string name = root.TryGetProperty("DisplayName", out JsonElement nameProp) &&
                              !string.IsNullOrWhiteSpace(nameProp.GetString())
                    ? nameProp.GetString()!
                    : Path.GetFileName(installLocation);

                games.Add((name, installLocation));
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // Ignore malformed or unreadable Epic manifest.
            }
        }

        return games;
    }

    private static string[] EnumerateFilesSafe(string directory, string pattern)
    {
        try
        {
            return Directory.GetFiles(directory, pattern);
        }
        catch
        {
            return [];
        }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex VdfPathRegex();

    [GeneratedRegex("\"name\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex AcfNameRegex();

    [GeneratedRegex("\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex AcfInstallDirRegex();
}

