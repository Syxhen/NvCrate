using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public interface IShaderCacheService
{
    Task<IReadOnlyList<ShaderCacheLocation>> ScanAsync(CancellationToken cancellationToken = default);
    Task<ShaderCacheCleanupResult> ClearAsync(
        IEnumerable<ShaderCacheLocation> targets,
        CancellationToken cancellationToken = default);
}

public sealed class ShaderCacheService : IShaderCacheService
{
    private readonly IReadOnlyList<ShaderCacheDescriptor> _descriptors;

    public ShaderCacheService(IReadOnlyList<ShaderCacheDescriptor>? descriptors = null)
    {
        _descriptors = descriptors ?? CreateDefaultDescriptors();
    }

    public static IReadOnlyList<ShaderCacheDescriptor> CreateDefaultDescriptors()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        return
        [
            new ShaderCacheDescriptor(
                ShaderCacheKind.NvidiaDxCache,
                "nvidia-dxcache",
                Path.Combine(localAppData, "NVIDIA", "DXCache"),
                RequiresElevation: false),
            new ShaderCacheDescriptor(
                ShaderCacheKind.NvidiaGlCache,
                "nvidia-glcache",
                Path.Combine(localAppData, "NVIDIA", "GLCache"),
                RequiresElevation: false),
            new ShaderCacheDescriptor(
                ShaderCacheKind.NvidiaPerDriverDxCache,
                "nvidia-perdriver-dxcache",
                Path.Combine(userProfile, "AppData", "LocalLow", "NVIDIA", "PerDriverVersion", "DXCache"),
                RequiresElevation: false),
            new ShaderCacheDescriptor(
                ShaderCacheKind.NvidiaComputeCache,
                "nvidia-computecache",
                Path.Combine(roamingAppData, "NVIDIA", "ComputeCache"),
                RequiresElevation: false),
            new ShaderCacheDescriptor(
                ShaderCacheKind.WindowsDirectXCache,
                "windows-d3dscache",
                Path.Combine(localAppData, "D3DSCache"),
                RequiresElevation: false),
            new ShaderCacheDescriptor(
                ShaderCacheKind.NvidiaLegacyProgramDataCache,
                "nvidia-legacy-nvcache",
                Path.Combine(programData, "NVIDIA Corporation", "NV_Cache"),
                RequiresElevation: true)
        ];
    }

    public Task<IReadOnlyList<ShaderCacheLocation>> ScanAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<ShaderCacheLocation>>(() =>
        {
            var results = new List<ShaderCacheLocation>(_descriptors.Count);

            foreach (ShaderCacheDescriptor descriptor in _descriptors)
            {
                cancellationToken.ThrowIfCancellationRequested();
                results.Add(InspectDescriptor(descriptor, cancellationToken));
            }

            return results;
        }, cancellationToken);
    }

    public Task<ShaderCacheCleanupResult> ClearAsync(
        IEnumerable<ShaderCacheLocation> targets,
        CancellationToken cancellationToken = default)
    {
        List<ShaderCacheLocation> targetList = targets.ToList();
        return Task.Run(() =>
        {
            int deletedFiles = 0;
            int skippedLocked = 0;
            long freedBytes = 0;
            var clearedIds = new List<string>();
            var warnings = new List<string>();

            foreach (ShaderCacheLocation target in targetList)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Directory.Exists(target.FolderPath))
                {
                    continue;
                }

                bool touchedAny = false;
                foreach (string filePath in EnumerateFilesSafe(target.FolderPath))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        var info = new FileInfo(filePath);
                        long size = info.Exists ? info.Length : 0;
                        if (info.IsReadOnly)
                        {
                            info.IsReadOnly = false;
                        }

                        File.Delete(filePath);
                        deletedFiles++;
                        freedBytes += size;
                        touchedAny = true;
                    }
                    catch (IOException)
                    {
                        skippedLocked++;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        skippedLocked++;
                    }
                }

                DeleteEmptySubdirectories(target.FolderPath);

                if (touchedAny)
                {
                    clearedIds.Add(target.Id);
                }
            }

            return new ShaderCacheCleanupResult(
                deletedFiles,
                skippedLocked,
                freedBytes,
                clearedIds,
                warnings);
        }, cancellationToken);
    }

    private static ShaderCacheLocation InspectDescriptor(
        ShaderCacheDescriptor descriptor,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(descriptor.FolderPath))
        {
            return new ShaderCacheLocation(
                descriptor.Kind,
                descriptor.Id,
                descriptor.FolderPath,
                descriptor.RequiresElevation,
                Exists: false,
                FileCount: 0,
                TotalBytes: 0,
                LastModifiedUtc: null);
        }

        int fileCount = 0;
        long totalBytes = 0;
        DateTimeOffset? newestWrite = null;

        foreach (string filePath in EnumerateFilesSafe(descriptor.FolderPath))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var info = new FileInfo(filePath);
                if (!info.Exists)
                {
                    continue;
                }

                fileCount++;
                totalBytes += info.Length;
                DateTimeOffset writeUtc = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
                if (newestWrite is null || writeUtc > newestWrite)
                {
                    newestWrite = writeUtc;
                }
            }
            catch (IOException)
            {
                // Ignore transient file access errors during scan.
            }
            catch (UnauthorizedAccessException)
            {
                // Ignore protected entries during scan.
            }
        }

        return new ShaderCacheLocation(
            descriptor.Kind,
            descriptor.Id,
            descriptor.FolderPath,
            descriptor.RequiresElevation,
            Exists: true,
            FileCount: fileCount,
            TotalBytes: totalBytes,
            LastModifiedUtc: newestWrite);
    }

    private static IEnumerable<string> EnumerateFilesSafe(string rootDirectory)
    {
        var pending = new Stack<string>();
        pending.Push(rootDirectory);

        while (pending.Count > 0)
        {
            string current = pending.Pop();
            string[] files;
            try
            {
                files = Directory.GetFiles(current);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            foreach (string file in files)
            {
                yield return file;
            }

            string[] subDirs;
            try
            {
                subDirs = Directory.GetDirectories(current);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            foreach (string subDir in subDirs)
            {
                pending.Push(subDir);
            }
        }
    }

    private static void DeleteEmptySubdirectories(string rootDirectory)
    {
        try
        {
            foreach (string subDir in Directory.GetDirectories(rootDirectory))
            {
                DeleteEmptySubdirectories(subDir);
                try
                {
                    if (!Directory.EnumerateFileSystemEntries(subDir).Any())
                    {
                        Directory.Delete(subDir, recursive: false);
                    }
                }
                catch (IOException)
                {
                    // Subdirectory still in use.
                }
                catch (UnauthorizedAccessException)
                {
                    // Insufficient permissions on subdirectory.
                }
            }
        }
        catch (IOException)
        {
            // Root directory inaccessible.
        }
        catch (UnauthorizedAccessException)
        {
            // Root directory inaccessible.
        }
    }
}

