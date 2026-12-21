namespace NvCrate.Core.Models;

public enum GameStoreSource
{
    Steam,
    EpicGames,
    Gog,
    CustomFolder
}

public enum GameDllKind
{
    DlssSuperResolution,
    DlssRayReconstruction,
    DlssFrameGeneration,
    StreamlineInterposer,
    StreamlinePlugin
}

public sealed record GameDllEntry(
    string FilePath,
    string FileName,
    GameDllKind Kind,
    string? FileVersion,
    long SizeBytes,
    bool HasBackup,
    string? BackupFileVersion);

public sealed record DiscoveredGame(
    string Name,
    string InstallPath,
    GameStoreSource Source,
    bool HasAntiCheatDetected,
    IReadOnlyList<GameDllEntry> DllEntries);

public sealed record LocalDllCandidate(
    string SourceLabel,
    string SourceFilePath,
    string TargetFileName,
    GameDllKind Kind,
    string VersionString,
    Version? ParsedVersion,
    long SizeBytes);

