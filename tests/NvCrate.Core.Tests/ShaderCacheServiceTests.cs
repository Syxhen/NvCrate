using NvCrate.Core.Models;
using NvCrate.Core.Services;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class ShaderCacheServiceTests : IDisposable
{
    private readonly string _tempRoot;

    public ShaderCacheServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "NvCrate_ShaderCacheTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public async Task ScanAsync_ComputesFileCountsAndSizes_AndMarksMissingFolders()
    {
        string dxDir = Path.Combine(_tempRoot, "DXCache");
        string nestedDir = Path.Combine(dxDir, "nested");
        string missingDir = Path.Combine(_tempRoot, "GLCache");
        Directory.CreateDirectory(nestedDir);

        await File.WriteAllBytesAsync(Path.Combine(dxDir, "a.bin"), new byte[120]);
        await File.WriteAllBytesAsync(Path.Combine(nestedDir, "b.toc"), new byte[80]);

        var service = new ShaderCacheService(
        [
            new ShaderCacheDescriptor(ShaderCacheKind.NvidiaDxCache, "dx", dxDir, false),
            new ShaderCacheDescriptor(ShaderCacheKind.NvidiaGlCache, "gl", missingDir, false)
        ]);

        IReadOnlyList<ShaderCacheLocation> locations = await service.ScanAsync();

        Assert.Equal(2, locations.Count);
        ShaderCacheLocation dx = Assert.Single(locations, l => l.Id == "dx");
        Assert.True(dx.Exists);
        Assert.Equal(2, dx.FileCount);
        Assert.Equal(200, dx.TotalBytes);
        Assert.NotNull(dx.LastModifiedUtc);

        ShaderCacheLocation gl = Assert.Single(locations, l => l.Id == "gl");
        Assert.False(gl.Exists);
        Assert.Equal(0, gl.FileCount);
        Assert.Equal(0, gl.TotalBytes);
    }

    [Fact]
    public async Task ClearAsync_RemovesUnlockedFiles_PreservesRoot_AndSkipsLockedFiles()
    {
        string dxDir = Path.Combine(_tempRoot, "DXCache");
        string nestedDir = Path.Combine(dxDir, "sub");
        Directory.CreateDirectory(nestedDir);

        string removablePath = Path.Combine(nestedDir, "removable.bin");
        string lockedPath = Path.Combine(dxDir, "in_use.bin");
        await File.WriteAllBytesAsync(removablePath, new byte[256]);
        await File.WriteAllBytesAsync(lockedPath, new byte[64]);

        var service = new ShaderCacheService(
        [
            new ShaderCacheDescriptor(ShaderCacheKind.NvidiaDxCache, "dx", dxDir, false)
        ]);

        IReadOnlyList<ShaderCacheLocation> scanned = await service.ScanAsync();

        ShaderCacheCleanupResult result;
        await using (new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            result = await service.ClearAsync(scanned);
        }

        Assert.Equal(1, result.DeletedFiles);
        Assert.Equal(1, result.SkippedLockedFiles);
        Assert.Equal(256, result.FreedBytes);
        Assert.True(Directory.Exists(dxDir));
        Assert.False(File.Exists(removablePath));
        Assert.False(Directory.Exists(nestedDir));
        Assert.True(File.Exists(lockedPath));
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

