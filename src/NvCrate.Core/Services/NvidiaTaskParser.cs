using System.Text.RegularExpressions;
using System.Xml.Linq;
using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public static partial class NvidiaTaskParser
{
    private static readonly string[] KnownTaskPrefixes =
    [
        "NvTmRep",
        "NvTmMon",
        "NvProfileUpdater",
        "NvNodeLauncher",
        "NvDriverUpdateCheck",
        "NvBatteryBoostCheck",
        "NVIDIA"
    ];

    public static List<(string TaskName, string FullTaskPath, NvidiaTaskCategory Category)> ParseCsvTaskPaths(string? csvOutput)
    {
        var results = new List<(string TaskName, string FullTaskPath, NvidiaTaskCategory Category)>();
        if (string.IsNullOrWhiteSpace(csvOutput))
        {
            return results;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] lines = csvOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        foreach (string line in lines)
        {
            string? firstCol = ReadFirstCsvColumn(line);
            if (string.IsNullOrWhiteSpace(firstCol) || !firstCol.StartsWith('\\'))
            {
                continue;
            }

            string taskName = firstCol.TrimEnd('\\').Split('\\').LastOrDefault() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(taskName) || !IsNvidiaTask(firstCol, taskName))
            {
                continue;
            }

            if (seen.Add(firstCol))
            {
                results.Add((taskName, firstCol, ClassifyTaskCategory(taskName)));
            }
        }

        return results
            .OrderBy(t => t.Category)
            .ThenBy(t => t.TaskName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static bool ParseTaskXmlEnabled(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return true;
        }

        try
        {
            XDocument doc = XDocument.Parse(xml);
            XElement? enabledElement = doc.Descendants()
                .FirstOrDefault(e => e.Name.LocalName.Equals("Enabled", StringComparison.OrdinalIgnoreCase));

            if (enabledElement is null)
            {
                return true;
            }

            return !bool.TryParse(enabledElement.Value.Trim(), out bool parsed) || parsed;
        }
        catch
        {
            return true;
        }
    }

    public static string StripTaskGuidSuffix(string rawTaskName)
    {
        if (string.IsNullOrWhiteSpace(rawTaskName))
        {
            return string.Empty;
        }

        return TaskGuidSuffixRegex().Replace(rawTaskName.Trim(), string.Empty).Trim().TrimEnd('_');
    }

    public static NvidiaTaskCategory ClassifyTaskCategory(string taskName)
    {
        if (taskName.StartsWith("NvTmRep", StringComparison.OrdinalIgnoreCase) ||
            taskName.StartsWith("NvTmMon", StringComparison.OrdinalIgnoreCase) ||
            taskName.Contains("Telemetry", StringComparison.OrdinalIgnoreCase))
        {
            return NvidiaTaskCategory.Telemetry;
        }

        if (taskName.StartsWith("NvProfileUpdater", StringComparison.OrdinalIgnoreCase))
        {
            return NvidiaTaskCategory.ProfileUpdater;
        }

        if (taskName.StartsWith("NvDriverUpdateCheck", StringComparison.OrdinalIgnoreCase) ||
            taskName.Contains("SelfUpdate", StringComparison.OrdinalIgnoreCase) ||
            taskName.Contains("UpdateCheck", StringComparison.OrdinalIgnoreCase))
        {
            return NvidiaTaskCategory.Updater;
        }

        return NvidiaTaskCategory.BackgroundHelper;
    }

    private static bool IsNvidiaTask(string fullTaskPath, string taskName)
    {
        if (fullTaskPath.Contains(@"\NVIDIA\", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return KnownTaskPrefixes.Any(prefix => taskName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private static string? ReadFirstCsvColumn(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed[0] == '"')
        {
            int endQuote = trimmed.IndexOf('"', 1);
            return endQuote > 1 ? trimmed[1..endQuote] : null;
        }

        int comma = trimmed.IndexOf(',');
        return comma > 0 ? trimmed[..comma] : trimmed;
    }

    [GeneratedRegex(@"_?\{[0-9A-Fa-f-]{8,}\}\s*$")]
    private static partial Regex TaskGuidSuffixRegex();
}

