using System.Diagnostics;
using NvCrate.Core.Models;
using NvCrate.Core.Parsing;

namespace NvCrate.Core.Services;

public interface ILocalNgxScanner
{
    Task<LocalNgxSnapshot> ScanAsync(
        string ngxRootPath,
        bool verifySignatures = false,
        CancellationToken cancellationToken = default);
}

public sealed class LocalNgxScanner : ILocalNgxScanner
{
    public Task<LocalNgxSnapshot> ScanAsync(
        string ngxRootPath,
        bool verifySignatures = false,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => ScanInternal(ngxRootPath, verifySignatures, cancellationToken), cancellationToken);
    }

    private static LocalNgxSnapshot ScanInternal(
        string ngxRootPath,
        bool verifySignatures,
        CancellationToken cancellationToken)
    {
        string modelsPath = Path.Combine(ngxRootPath, "models");
        string configPath = Path.Combine(modelsPath, "nvngx_config.txt");

        if (!Directory.Exists(modelsPath))
        {
            return new LocalNgxSnapshot(
                ngxRootPath,
                modelsPath,
                configPath,
                false,
                new Dictionary<string, LocalNgxModel>(StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase),
                DateTimeOffset.UtcNow);
        }

        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> configuredApps;
        if (File.Exists(configPath))
        {
            string rawConfig = File.ReadAllText(configPath);
            Dictionary<string, Dictionary<string, string>> parsed = NgxConfigIniParser.ParseRaw(rawConfig);
            configuredApps = parsed.ToDictionary(
                kvp => kvp.Key,
                kvp => (IReadOnlyDictionary<string, string>)kvp.Value,
                StringComparer.OrdinalIgnoreCase);
        }
        else
        {
            configuredApps = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        }

        var models = new Dictionary<string, LocalNgxModel>(StringComparer.OrdinalIgnoreCase);

        foreach (string modelDir in Directory.EnumerateDirectories(modelsPath))
        {
            cancellationToken.ThrowIfCancellationRequested();

            string modelName = Path.GetFileName(modelDir);
            string versionsDir = Path.Combine(modelDir, "versions");
            var versions = new List<LocalNgxVersion>();

            if (Directory.Exists(versionsDir))
            {
                foreach (string versionDir in Directory.EnumerateDirectories(versionsDir))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    string rawFolderName = Path.GetFileName(versionDir);
                    if (!NgxVersion.TryParseRaw(rawFolderName, out NgxVersion parsedVersion))
                    {
                        continue;
                    }

                    string filesRoot = Path.Combine(versionDir, "files");
                    string scanRoot = Directory.Exists(filesRoot) ? filesRoot : versionDir;

                    var localFiles = new List<LocalNgxFile>();
                    var packageRules = new List<NgxPackageRule>();

                    foreach (string filePath in Directory.EnumerateFiles(scanRoot, "*", SearchOption.AllDirectories))
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var fi = new FileInfo(filePath);
                        string relPath = Path.GetRelativePath(modelsPath, filePath);
                        string fileName = fi.Name;

                        if (string.Equals(fileName, "nvngx_package_config.txt", StringComparison.OrdinalIgnoreCase) && fi.Length > 0)
                        {
                            try
                            {
                                packageRules.AddRange(NgxPackageConfigParser.Parse(File.ReadAllText(filePath)));
                            }
                            catch
                            {
                                // Keep scanning if package config is unreadable.
                            }
                        }

                        string? peVer = null;
                        string? peDesc = null;
                        string? origName = null;
                        AuthenticodeTrustState trust = AuthenticodeTrustState.NotChecked;
                        string? signer = null;

                        bool isPeCandidate = fi.Length > 1024 &&
                            (fileName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) ||
                             fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));

                        if (isPeCandidate)
                        {
                            try
                            {
                                FileVersionInfo vi = FileVersionInfo.GetVersionInfo(filePath);
                                peVer = NvidiaGpuArchResolver.NormalizeVersionString(vi.FileVersion ?? vi.ProductVersion);
                                peDesc = string.IsNullOrWhiteSpace(vi.FileDescription) ? null : vi.FileDescription.Trim();
                                origName = string.IsNullOrWhiteSpace(vi.OriginalFilename) ? null : vi.OriginalFilename.Trim();
                            }
                            catch
                            {
                                // Some .bin files are non-PE neural network weights.
                            }

                            if (verifySignatures)
                            {
                                (trust, signer) = AuthenticodeVerifier.VerifyFile(filePath);
                            }
                        }

                        localFiles.Add(new LocalNgxFile(
                            relPath,
                            filePath,
                            fileName,
                            fi.Length,
                            fi.LastWriteTimeUtc,
                            peVer,
                            peDesc,
                            origName,
                            trust,
                            signer));
                    }

                    versions.Add(new LocalNgxVersion(
                        parsedVersion,
                        rawFolderName,
                        versionDir,
                        localFiles,
                        packageRules));
                }
            }

            versions.Sort((a, b) => b.Version.CompareTo(a.Version));
            models[modelName] = new LocalNgxModel(modelName, modelDir, versions);
        }

        return new LocalNgxSnapshot(
            ngxRootPath,
            modelsPath,
            configPath,
            true,
            models,
            configuredApps,
            DateTimeOffset.UtcNow);
    }
}

