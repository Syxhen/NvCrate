using System.Globalization;
using System.Text.RegularExpressions;

namespace NvCrate.Core.Services;

public static partial class NvidiaGpuArchResolver
{
    [GeneratedRegex(@"RTX\s*(\d{2})\d{2}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RtxSeriesRegex();

    [GeneratedRegex(@"^([0-9A-Fa-f]{3})_[0-9A-Fa-f]+\.(?:dll|bin)$", RegexOptions.CultureInvariant)]
    private static partial Regex LocalArchFileRegex();

    public static string InferArchPrefixFromGpuName(string? gpuName, string fallbackArchPrefix = "160")
    {
        if (string.IsNullOrWhiteSpace(gpuName))
        {
            return fallbackArchPrefix;
        }

        if (gpuName.Contains("Blackwell", StringComparison.OrdinalIgnoreCase) ||
            gpuName.Contains("PRO 6000", StringComparison.OrdinalIgnoreCase) ||
            gpuName.Contains("B100", StringComparison.OrdinalIgnoreCase) ||
            gpuName.Contains("B200", StringComparison.OrdinalIgnoreCase))
        {
            return "1B0";
        }

        if (gpuName.Contains("Ada", StringComparison.OrdinalIgnoreCase) ||
            gpuName.Contains("L40", StringComparison.OrdinalIgnoreCase))
        {
            return "190";
        }

        if (gpuName.Contains("Hopper", StringComparison.OrdinalIgnoreCase) ||
            gpuName.Contains("H100", StringComparison.OrdinalIgnoreCase) ||
            gpuName.Contains("H200", StringComparison.OrdinalIgnoreCase))
        {
            return "180";
        }

        Match match = RtxSeriesRegex().Match(gpuName);
        if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int series))
        {
            return series switch
            {
                >= 50 => "1B0",
                >= 40 => "190",
                >= 30 => "170",
                _ => fallbackArchPrefix
            };
        }

        return fallbackArchPrefix;
    }

    public static Version? ParseNvidiaDriverVersion(string? rawVersion)
    {
        if (string.IsNullOrWhiteSpace(rawVersion))
        {
            return null;
        }

        string trimmed = rawVersion.Trim();
        // Windows registry stores e.g. "32.0.16.2147" where the last 5 digits encode "621.47".
        string[] parts = trimmed.Split('.');
        if (parts.Length == 4 && parts[2].Length >= 1 && parts[3].Length == 4 &&
            int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out _) &&
            int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            string combined = parts[2][^1] + parts[3];
            string nvMajor = combined[..3];
            string nvMinor = combined[3..];
            if (Version.TryParse($"{nvMajor}.{nvMinor}", out Version? converted))
            {
                return converted;
            }
        }

        return Version.TryParse(trimmed, out Version? direct) ? direct : null;
    }

    public static string DetectArchPrefix(string? gpuName, string modelsPath, string fallbackArchPrefix = "160")
    {
        string slCommonPath = Path.Combine(modelsPath, "sl_common_0", "versions");
        if (Directory.Exists(slCommonPath))
        {
            try
            {
                foreach (string file in Directory.EnumerateFiles(slCommonPath, "*.dll", SearchOption.AllDirectories))
                {
                    Match m = LocalArchFileRegex().Match(Path.GetFileName(file));
                    if (m.Success)
                    {
                        return m.Groups[1].Value.ToUpperInvariant();
                    }
                }
            }
            catch
            {
                // Fall back to GPU name inference if local folder is inaccessible.
            }
        }

        return InferArchPrefixFromGpuName(gpuName, fallbackArchPrefix);
    }

    public static string? NormalizeVersionString(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string normalized = raw.Replace(", ", ".", StringComparison.Ordinal)
            .Replace(" , ", ".", StringComparison.Ordinal)
            .Replace(',', '.')
            .Trim();
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }
}

