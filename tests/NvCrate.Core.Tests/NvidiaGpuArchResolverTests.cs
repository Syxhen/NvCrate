using NvCrate.Core.Services;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class NvidiaGpuArchResolverTests
{
    [Theory]
    [InlineData("NVIDIA GeForce RTX 5070 Ti", "1B0")]
    [InlineData("NVIDIA GeForce RTX 4090", "190")]
    [InlineData("NVIDIA GeForce RTX 3080", "170")]
    [InlineData("NVIDIA GeForce RTX 2080 Ti", "160")]
    [InlineData("NVIDIA RTX PRO 6000 Blackwell", "1B0")]
    [InlineData("NVIDIA L40S Ada", "190")]
    [InlineData("NVIDIA H100 Hopper", "180")]
    [InlineData(null, "160")]
    public void InferArchPrefixFromGpuName_MapsExpectedArchitecture(string? gpuName, string expectedPrefix)
    {
        Assert.Equal(expectedPrefix, NvidiaGpuArchResolver.InferArchPrefixFromGpuName(gpuName));
    }

    [Theory]
    [InlineData("32.0.16.2147", 621, 47)]
    [InlineData("32.0.15.6636", 566, 36)]
    [InlineData("555.85", 555, 85)]
    public void ParseNvidiaDriverVersion_ConvertsRegistryAndDirectFormats(string raw, int expectedMajor, int expectedMinor)
    {
        Version? parsed = NvidiaGpuArchResolver.ParseNvidiaDriverVersion(raw);
        Assert.NotNull(parsed);
        Assert.Equal(expectedMajor, parsed.Major);
        Assert.Equal(expectedMinor, parsed.Minor);
    }

    [Theory]
    [InlineData("310,9,16,0", "310.9.16.0")]
    [InlineData("310, 9, 16, 0", "310.9.16.0")]
    [InlineData("3.7.20.0", "3.7.20.0")]
    public void NormalizeVersionString_ReplacesCommasWithDots(string raw, string expected)
    {
        Assert.Equal(expected, NvidiaGpuArchResolver.NormalizeVersionString(raw));
    }
}

