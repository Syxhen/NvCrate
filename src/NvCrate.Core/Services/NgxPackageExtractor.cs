using System.IO.Compression;
using NvCrate.Core.Configuration;
using NvCrate.Core.Models;
using NvCrate.Core.Parsing;

namespace NvCrate.Core.Services;

public static class NgxPackageExtractor
{
    public static int StagePayloadForInstall(
        PlannedPayloadDownload item,
        string downloadedFilePath,
        string extractDir,
        List<(string StagedPath, string TargetRelativePath)> installTargets,
        Dictionary<string, Dictionary<string, string>> configUpdates,
        NgxUpdaterOptions? options = null)
    {
        options ??= NgxUpdaterOptions.Default;
        NgxPayloadEntry payload = item.Payload;
        string baseRelDir = Path.Combine(item.ModelName, "versions", item.TargetVersion.ToRawFolderName(), "files");

        if (!payload.IsZip)
        {
            installTargets.Add((downloadedFilePath, Path.Combine(baseRelDir, payload.FileName)));
            RegisterConfigUpdate(configUpdates, item.ModelName, item.AppId, item.TargetVersion);
            return 0;
        }

        Directory.CreateDirectory(extractDir);
        ZipFile.ExtractToDirectory(downloadedFilePath, extractDir, overwriteFiles: true);

        string[] extractedFiles = Directory.GetFiles(extractDir, "*", SearchOption.AllDirectories);
        string? packageConfigFile = extractedFiles.FirstOrDefault(f =>
            string.Equals(Path.GetFileName(f), "nvngx_package_config.txt", StringComparison.OrdinalIgnoreCase));

        string arch = payload.ArchPrefix ?? options.DefaultFallbackArchPrefix;
        string appId = item.AppId ?? payload.AppId ?? options.DefaultGenericAppId;
        string packageFolderName = $"{arch}_{appId}";

        if (packageConfigFile is not null)
        {
            IReadOnlyList<NgxPackageRule> rules = NgxPackageConfigParser.Parse(File.ReadAllText(packageConfigFile));
            var distributedSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int childCount = 0;

            foreach (NgxPackageRule rule in rules)
            {
                string? matchingSource = extractedFiles.FirstOrDefault(f =>
                    string.Equals(Path.GetFileName(f), rule.SourceFileName, StringComparison.OrdinalIgnoreCase));
                if (matchingSource is null)
                {
                    continue;
                }

                distributedSources.Add(matchingSource);
                string childTargetRel = Path.Combine(
                    rule.TargetModel,
                    "versions",
                    rule.Version.ToRawFolderName(),
                    "files",
                    $"{arch}_{appId}{rule.Extension}");

                installTargets.Add((matchingSource, childTargetRel));
                RegisterConfigUpdate(configUpdates, rule.TargetModel, appId, rule.Version);
                childCount++;
            }

            foreach (string file in extractedFiles)
            {
                if (distributedSources.Contains(file))
                {
                    continue;
                }

                string relInsideZip = Path.GetRelativePath(extractDir, file);
                installTargets.Add((file, Path.Combine(baseRelDir, packageFolderName, relInsideZip)));
            }

            RegisterConfigUpdate(configUpdates, item.ModelName, appId, item.TargetVersion);
            return childCount;
        }

        if (extractedFiles.Length == 1)
        {
            string innerFile = extractedFiles[0];
            string innerExt = Path.GetExtension(innerFile);
            string targetFileName = string.IsNullOrEmpty(innerExt)
                ? $"{arch}_{appId}.bin"
                : $"{arch}_{appId}{innerExt}";

            installTargets.Add((innerFile, Path.Combine(baseRelDir, targetFileName)));
            RegisterConfigUpdate(configUpdates, item.ModelName, appId, item.TargetVersion);
            return 0;
        }

        foreach (string file in extractedFiles)
        {
            string relInsideZip = Path.GetRelativePath(extractDir, file);
            installTargets.Add((file, Path.Combine(baseRelDir, packageFolderName, relInsideZip)));
        }

        RegisterConfigUpdate(configUpdates, item.ModelName, appId, item.TargetVersion);
        return 0;
    }

    private static void RegisterConfigUpdate(
        Dictionary<string, Dictionary<string, string>> configUpdates,
        string modelName,
        string? appId,
        NgxVersion version)
    {
        if (string.Equals(modelName, "config", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(appId))
        {
            return;
        }

        if (!configUpdates.TryGetValue(modelName, out Dictionary<string, string>? section))
        {
            section = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            configUpdates[modelName] = section;
        }

        section[$"app_{appId.ToUpperInvariant()}"] = version.ToDisplayString();
    }
}

