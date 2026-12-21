namespace NvCrate.Core.Models;

public sealed record LocalNgxFile(
    string RelativePath,
    string FullPath,
    string FileName,
    long Size,
    DateTimeOffset LastWriteTimeUtc,
    string? PeFileVersion,
    string? PeDescription,
    string? OriginalFilename,
    AuthenticodeTrustState TrustState = AuthenticodeTrustState.NotChecked,
    string? SignerName = null);

public sealed record LocalNgxVersion(
    NgxVersion Version,
    string RawFolderName,
    string DirectoryPath,
    IReadOnlyList<LocalNgxFile> Files,
    IReadOnlyList<NgxPackageRule> PackageRules)
{
    public long TotalBytes => Files.Sum(f => f.Size);
    public bool HasEmptyFiles => Files.Any(f => f.Size == 0);
}

public sealed record LocalNgxModel(
    string ModelName,
    string DirectoryPath,
    IReadOnlyList<LocalNgxVersion> Versions)
{
    public long TotalBytes => Versions.Sum(v => v.TotalBytes);
    public int FileCount => Versions.Sum(v => v.Files.Count);
    public NgxVersion? LatestVersion => Versions.Count == 0 ? null : Versions.Max(v => v.Version);
}

public sealed record LocalNgxSnapshot(
    string RootPath,
    string ModelsPath,
    string ConfigFilePath,
    bool DirectoryExists,
    IReadOnlyDictionary<string, LocalNgxModel> Models,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> ConfiguredAppEntries,
    DateTimeOffset ScannedAtUtc);

