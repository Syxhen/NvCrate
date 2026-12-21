using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;

namespace NvCrate.Core.Services;

public sealed record SmiGpuTelemetry(
    string? GpuName,
    string? DriverVersion,
    string? CudaVersion,
    long? VramBytes,
    long? Bar1Bytes,
    string? VbiosVersion,
    string? PcieLinkSummary)
{
    public static SmiGpuTelemetry Empty { get; } = new(null, null, null, null, null, null, null);
}

public static class NvidiaSmiTelemetryReader
{
    public static SmiGpuTelemetry TryRead()
    {
        try
        {
            string sys32Smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            string exePath = File.Exists(sys32Smi) ? sys32Smi : "nvidia-smi";

            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = "-q -x",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            if (!proc.Start())
            {
                return SmiGpuTelemetry.Empty;
            }

            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(5000);

            return proc.ExitCode == 0 ? ParseXml(output) : SmiGpuTelemetry.Empty;
        }
        catch
        {
            return SmiGpuTelemetry.Empty;
        }
    }

    public static SmiGpuTelemetry ParseXml(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return SmiGpuTelemetry.Empty;
        }

        try
        {
            XDocument doc = XDocument.Parse(xml);
            XElement? root = doc.Root;
            XElement? gpu = root?.Element("gpu");
            if (root is null || gpu is null)
            {
                return SmiGpuTelemetry.Empty;
            }

            string? gpuName = CleanElementValue(gpu.Element("product_name"));
            string? driverVer = CleanElementValue(root.Element("driver_version"));
            string? cudaVer = CleanElementValue(root.Element("cuda_version"));
            string? vbios = CleanElementValue(gpu.Element("vbios_version"));

            long? vramBytes = ParseMiBToBytes(gpu.Element("fb_memory_usage")?.Element("total")?.Value);
            long? bar1Bytes = ParseMiBToBytes(gpu.Element("bar1_memory_usage")?.Element("total")?.Value);

            XElement? linkInfo = gpu.Element("pci")?.Element("pci_gpu_link_info");
            string? curGen = CleanElementValue(linkInfo?.Element("pcie_gen")?.Element("current_link_gen"));
            string? maxGen = CleanElementValue(linkInfo?.Element("pcie_gen")?.Element("max_link_gen"));
            string? curWidth = NormalizeLinkWidth(CleanElementValue(linkInfo?.Element("link_widths")?.Element("current_link_width")));
            string? maxWidth = NormalizeLinkWidth(CleanElementValue(linkInfo?.Element("link_widths")?.Element("max_link_width")));

            string? pcieSummary = null;
            if (!string.IsNullOrWhiteSpace(curGen) && !string.IsNullOrWhiteSpace(curWidth))
            {
                pcieSummary = !string.IsNullOrWhiteSpace(maxGen) && !string.IsNullOrWhiteSpace(maxWidth)
                    ? $"Gen {curGen} {curWidth} (max Gen {maxGen} {maxWidth})"
                    : $"Gen {curGen} {curWidth}";
            }

            return new SmiGpuTelemetry(gpuName, driverVer, cudaVer, vramBytes, bar1Bytes, vbios, pcieSummary);
        }
        catch
        {
            return SmiGpuTelemetry.Empty;
        }
    }

    public static bool? ComputeResizableBarState(long? vramBytes, long? bar1Bytes)
    {
        if (vramBytes is null or <= 0 || bar1Bytes is null or <= 0)
        {
            return null;
        }

        // Standard non-ReBAR BAR1 aperture is 256 MiB; ReBAR exposes >= half of total VRAM.
        return bar1Bytes.Value >= vramBytes.Value / 2;
    }

    private static string? CleanElementValue(XElement? element)
    {
        string? raw = element?.Value?.Trim();
        return IsNotSupported(raw) ? null : raw;
    }

    private static string? NormalizeLinkWidth(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string trimmed = raw.Trim().TrimStart('x', 'X').TrimEnd('x', 'X');
        return string.IsNullOrWhiteSpace(trimmed) ? null : $"x{trimmed}";
    }

    private static long? ParseMiBToBytes(string? raw)
    {
        if (IsNotSupported(raw))
        {
            return null;
        }

        string numeric = raw!.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        return long.TryParse(numeric, NumberStyles.Integer, CultureInfo.InvariantCulture, out long mib) && mib > 0
            ? mib * 1024L * 1024L
            : null;
    }

    private static bool IsNotSupported(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ||
        raw.Contains("N/A", StringComparison.OrdinalIgnoreCase) ||
        raw.Contains("Not Supported", StringComparison.OrdinalIgnoreCase);
}

