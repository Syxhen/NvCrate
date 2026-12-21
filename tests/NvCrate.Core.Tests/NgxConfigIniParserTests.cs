using NvCrate.Core.Models;
using NvCrate.Core.Parsing;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class NgxConfigIniParserTests
{
    [Fact]
    public void ParseServerConfig_ExtractsModelsAndDriverMinimums()
    {
        const string sample = """
            [dlss]
            app_E658700 = 310.9.16
            app_B9D2F5C = 1.2.111

            [sl_sdk_0]
            app_E658703 = 2.14.16

            [driver]
            dlss = 455.58
            dlssg = 535.00
            """;

        (Dictionary<string, Dictionary<string, NgxVersion>> models, Dictionary<string, Version> drivers) =
            NgxConfigIniParser.ParseServerConfig(sample);

        Assert.Equal(NgxVersion.FromComponents(310, 9, 16), models["dlss"]["app_E658700"]);
        Assert.Equal(NgxVersion.FromComponents(1, 2, 111), models["dlss"]["app_B9D2F5C"]);
        Assert.Equal(NgxVersion.FromComponents(2, 14, 16), models["sl_sdk_0"]["app_E658703"]);
        Assert.Equal(new Version(535, 0), drivers["dlssg"]);
    }

    [Fact]
    public void MergeNonDestructive_PreservesUntouchedEntriesAndUpdatesTargets()
    {
        const string existing = """
            # User comment preserved
            [dlss]
            app_B9FEB50 = 1.0.108
            app_B9D2F5C = 1.2.110
            app_E658700 = 310.5.2

            [dlisp]
            app_E658703 = 310.0.0
            """;

        var updates = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["dlss"] = new Dictionary<string, string>
            {
                ["app_B9D2F5C"] = "1.2.111",
                ["app_E658700"] = "310.9.16"
            },
            ["vsr"] = new Dictionary<string, string>
            {
                ["app_E658703"] = "1.6.0"
            }
        };

        string merged = NgxConfigIniParser.MergeNonDestructive(existing, updates);
        Dictionary<string, Dictionary<string, string>> reparsed = NgxConfigIniParser.ParseRaw(merged);

        Assert.Contains("# User comment preserved", merged);
        Assert.Equal("1.0.108", reparsed["dlss"]["app_B9FEB50"]);
        Assert.Equal("1.2.111", reparsed["dlss"]["app_B9D2F5C"]);
        Assert.Equal("310.9.16", reparsed["dlss"]["app_E658700"]);
        Assert.Equal("310.0.0", reparsed["dlisp"]["app_E658703"]);
        Assert.Equal("1.6.0", reparsed["vsr"]["app_E658703"]);
    }
}

