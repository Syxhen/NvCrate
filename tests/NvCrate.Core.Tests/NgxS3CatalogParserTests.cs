using NvCrate.Core.Models;
using NvCrate.Core.Parsing;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class NgxS3CatalogParserTests
{
    private const string SampleXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <ListBucketResult xmlns="http://s3.amazonaws.com/doc/2006-03-01/">
          <Name>ngx-ota-nvidia-com</Name>
          <Contents>
            <Key>d6e9b45e-old/org/nvidia/team/ngx/models/config/versions/2/files/nvngx_server_config.txt</Key>
            <LastModified>2026-03-19T18:11:54.000Z</LastModified>
            <ETag>"11111111111111111111111111111111"</ETag>
            <Size>4000</Size>
          </Contents>
          <Contents>
            <Key>d6e9b45e-old/org/nvidia/team/ngx/models/dlss/versions/20317696/files/160_E658700.bin</Key>
            <LastModified>2026-03-19T18:05:20.000Z</LastModified>
            <ETag>"22222222222222222222222222222222"</ETag>
            <Size>70000000</Size>
          </Contents>
          <Contents>
            <Key>257a0e72-new/org/nvidia/team/ngx/models/config/versions/2/files/nvngx_server_config.txt</Key>
            <LastModified>2026-10-05T20:31:34.000Z</LastModified>
            <ETag>"45dce88aa0ab595502a86d783516136a"</ETag>
            <Size>5302</Size>
          </Contents>
          <Contents>
            <Key>257a0e72-new/org/nvidia/team/ngx/models/dlss/versions/20318480/files/160_E658700.bin</Key>
            <LastModified>2026-10-05T20:31:31.000Z</LastModified>
            <ETag>"8b8fd443c51ffd9cd547c651c94b67ec-10"</ETag>
            <Size>74187376</Size>
          </Contents>
          <Contents>
            <Key>257a0e72-new/org/nvidia/team/ngx/models/dlss/versions/20318480/files/160_E658700.bin.sha256</Key>
            <LastModified>2026-10-05T20:31:31.000Z</LastModified>
            <ETag>"989c0bea09bce0cb0fe0ac7606c7e756"</ETag>
            <Size>64</Size>
          </Contents>
          <Contents>
            <Key>257a0e72-new/org/nvidia/team/ngx/models/config/versions/1/files/Linux_amd64_nvngx_mapping.json</Key>
            <LastModified>2026-10-05T19:07:12.000Z</LastModified>
            <ETag>"d751713988987e9331980363e24189ce"</ETag>
            <Size>2</Size>
          </Contents>
        </ListBucketResult>
        """;

    [Fact]
    public void Parse_AutoSelectsNewestNamespaceAndLinksSha256Sidecar()
    {
        NgxS3CatalogParser.ParsedBucketResult result = NgxS3CatalogParser.Parse(SampleXml);

        Assert.Equal("257a0e72-new", result.SelectedNamespaceId);
        Assert.Equal(2, result.Namespaces.Count);
        Assert.NotNull(result.ServerConfigKey);

        NgxPayloadEntry dlss = Assert.Single(result.PayloadsByModel["dlss"]);
        Assert.Equal("160", dlss.ArchPrefix);
        Assert.Equal("E658700", dlss.AppId);
        Assert.Equal(NgxVersion.FromComponents(310, 9, 16), dlss.Version);
        Assert.EndsWith(".bin.sha256", dlss.Sha256SidecarKey);
        Assert.False(dlss.HasSinglePartMd5ETag);

        // Linux files must be excluded from Windows payloads.
        Assert.DoesNotContain(result.PayloadsByModel["config"], p => p.IsLinux);
    }
}

