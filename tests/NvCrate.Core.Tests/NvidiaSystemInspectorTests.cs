using NvCrate.Core.Services;
using Xunit;

namespace NvCrate.Core.Tests;

public sealed class NvidiaSystemInspectorTests
{
    [Fact]
    public void ParseNvidiaSmiXml_ParsesVramBar1VbiosCudaAndPcie()
    {
        const string xml = """
            <?xml version="1.0" ?>
            <nvidia_smi_log>
              <driver_version>621.47</driver_version>
              <cuda_version>13.5</cuda_version>
              <gpu id="00000000:01:00.0">
                <product_name>NVIDIA GeForce RTX 5070 Ti</product_name>
                <vbios_version>98.03.58.00.c7</vbios_version>
                <pci>
                  <pci_gpu_link_info>
                    <pcie_gen>
                      <max_link_gen>5</max_link_gen>
                      <current_link_gen>5</current_link_gen>
                    </pcie_gen>
                    <link_widths>
                      <max_link_width>16x</max_link_width>
                      <current_link_width>16x</current_link_width>
                    </link_widths>
                  </pci_gpu_link_info>
                </pci>
                <fb_memory_usage>
                  <total>16303 MiB</total>
                </fb_memory_usage>
                <bar1_memory_usage>
                  <total>16384 MiB</total>
                </bar1_memory_usage>
              </gpu>
            </nvidia_smi_log>
            """;

        SmiGpuTelemetry result = NvidiaSystemInspector.ParseNvidiaSmiXml(xml);

        Assert.Equal("NVIDIA GeForce RTX 5070 Ti", result.GpuName);
        Assert.Equal("621.47", result.DriverVersion);
        Assert.Equal("13.5", result.CudaVersion);
        Assert.Equal(16303L * 1024 * 1024, result.VramBytes);
        Assert.Equal(16384L * 1024 * 1024, result.Bar1Bytes);
        Assert.Equal("98.03.58.00.c7", result.VbiosVersion);
        Assert.Equal("Gen 5 x16 (max Gen 5 x16)", result.PcieLinkSummary);
        Assert.True(NvidiaSystemInspector.ComputeResizableBarState(result.VramBytes, result.Bar1Bytes));
    }

    [Fact]
    public void ComputeResizableBarState_ReturnsFalseFor256MiBBar1()
    {
        long vram = 12288L * 1024 * 1024;
        long bar1 = 256L * 1024 * 1024;

        Assert.False(NvidiaSystemInspector.ComputeResizableBarState(vram, bar1));
    }
}
