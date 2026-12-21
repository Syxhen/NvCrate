using NvCrate.Core.Models;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class NgxVersionTests
{
    [Theory]
    [InlineData(20318480u, 310, 9, 16, "310.9.16")]
    [InlineData(20316160u, 310, 0, 0, "310.0.0")]
    [InlineData(134672u, 2, 14, 16, "2.14.16")]
    [InlineData(65644u, 1, 0, 108, "1.0.108")]
    [InlineData(67072u, 1, 6, 0, "1.6.0")]
    public void PackedVersion_DecodesAndEncodes_RoundTrip(
        uint raw,
        int expectedMajor,
        int expectedMinor,
        int expectedPatch,
        string expectedDisplay)
    {
        var fromRaw = new NgxVersion(raw);
        Assert.Equal(expectedMajor, fromRaw.Major);
        Assert.Equal(expectedMinor, fromRaw.Minor);
        Assert.Equal(expectedPatch, fromRaw.Patch);
        Assert.Equal(expectedDisplay, fromRaw.ToDisplayString());

        Assert.True(NgxVersion.TryParseDisplay(expectedDisplay, out NgxVersion parsed));
        Assert.Equal(raw, parsed.RawValue);
    }

    [Fact]
    public void ConfigSimpleIntegerVersion_DisplaysAsRawNumber()
    {
        Assert.True(NgxVersion.TryParseRaw("2", out NgxVersion ver));
        Assert.True(ver.IsSimpleInteger);
        Assert.Equal("2", ver.ToDisplayString());
    }

    [Fact]
    public void InvalidVersionStrings_ReturnFalse()
    {
        Assert.False(NgxVersion.TryParseRaw("prod_park", out _));
        Assert.False(NgxVersion.TryParseDisplay("not.a.version", out _));
        Assert.False(NgxVersion.TryParseDisplay("", out _));
    }
}

