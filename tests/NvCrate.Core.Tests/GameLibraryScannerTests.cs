using NvCrate.Core.Models;
using NvCrate.Core.Services;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class GameLibraryScannerTests : IDisposable
{
    private readonly string _tempRoot;

    public GameLibraryScannerTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "NvCrate_GameLibTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void ParseSteamLibraryRoot_FindsGamesAcrossLibraries()
    {
        string steamRoot = Path.Combine(_tempRoot, "Steam");
        string steamApps = Path.Combine(steamRoot, "steamapps");
        string gameDir = Path.Combine(steamApps, "common", "CyberDemo");
        Directory.CreateDirectory(gameDir);

        File.WriteAllText(
            Path.Combine(steamApps, "libraryfolders.vdf"),
            $"\"libraryfolders\"\n{{\n  \"0\"\n  {{\n    \"path\" \"{steamRoot.Replace("\\", "\\\\")}\"\n  }}\n}}");

        File.WriteAllText(
            Path.Combine(steamApps, "appmanifest_1234.acf"),
            "\"AppState\"\n{\n  \"name\" \"Cyber Demo\"\n  \"installdir\" \"CyberDemo\"\n}");

        IReadOnlyList<(string Name, string InstallPath)> games = GameLibraryScanner.ParseSteamLibraryRoot(steamRoot);

        (string name, string installPath) = Assert.Single(games);
        Assert.Equal("Cyber Demo", name);
        Assert.Equal(gameDir, installPath);
    }

    [Fact]
    public void ParseEpicManifestsDirectory_FindsValidGameInstallations()
    {
        string manifestsDir = Path.Combine(_tempRoot, "EpicManifests");
        string gameDir = Path.Combine(_tempRoot, "EpicGames", "AlanDemo");
        Directory.CreateDirectory(manifestsDir);
        Directory.CreateDirectory(gameDir);

        string json = $"{{\"DisplayName\":\"Alan Demo\",\"InstallLocation\":\"{gameDir.Replace("\\", "\\\\")}\"}}";
        File.WriteAllText(Path.Combine(manifestsDir, "demo.item"), json);

        IReadOnlyList<(string Name, string InstallPath)> games = GameLibraryScanner.ParseEpicManifestsDirectory(manifestsDir);

        (string name, string installPath) = Assert.Single(games);
        Assert.Equal("Alan Demo", name);
        Assert.Equal(gameDir, installPath);
    }

    [Fact]
    public async Task ScanAndSwap_CreatesBackupAndRestoresOriginalDll()
    {
        string libraryDir = Path.Combine(_tempRoot, "CustomGames");
        string gameDir = Path.Combine(libraryDir, "SpaceGame");
        string binDir = Path.Combine(gameDir, "Binaries", "Win64");
        string eacDir = Path.Combine(gameDir, "EasyAntiCheat");
        Directory.CreateDirectory(binDir);
        Directory.CreateDirectory(eacDir);

        string gameDll = Path.Combine(binDir, "nvngx_dlss.dll");
        string replacementDll = Path.Combine(_tempRoot, "new_dlss.bin");
        byte[] originalPayload = [(byte)'M', (byte)'Z', 1, 2, 3];
        byte[] newPayload = [(byte)'M', (byte)'Z', 9, 8, 7, 6];
        await File.WriteAllBytesAsync(gameDll, originalPayload);
        await File.WriteAllBytesAsync(replacementDll, newPayload);

        var scanner = new GameLibraryScanner(includeInstalledStores: false);
        IReadOnlyList<DiscoveredGame> games = await scanner.ScanGamesAsync([libraryDir]);

        DiscoveredGame game = Assert.Single(games);
        Assert.Equal("SpaceGame", game.Name);
        Assert.True(game.HasAntiCheatDetected);
        GameDllEntry dll = Assert.Single(game.DllEntries);
        Assert.Equal(GameDllKind.DlssSuperResolution, dll.Kind);
        Assert.False(dll.HasBackup);

        var swapper = new GameDllSwapService();
        await swapper.SwapDllAsync(gameDll, replacementDll);

        Assert.Equal(newPayload, await File.ReadAllBytesAsync(gameDll));
        Assert.True(File.Exists(gameDll + GameLibraryScanner.BackupExtension));

        await swapper.RestoreOriginalDllAsync(gameDll);

        Assert.Equal(originalPayload, await File.ReadAllBytesAsync(gameDll));
        Assert.False(File.Exists(gameDll + GameLibraryScanner.BackupExtension));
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
            // Ignore cleanup errors on temp directories.
        }
    }
}

