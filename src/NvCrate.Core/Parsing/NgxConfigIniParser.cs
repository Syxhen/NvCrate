using System.Text;
using NvCrate.Core.Models;

namespace NvCrate.Core.Parsing;

public static class NgxConfigIniParser
{
    public static Dictionary<string, Dictionary<string, string>> ParseRaw(string content)
    {
        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        string? currentSection = null;

        using var reader = new StringReader(content);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#') || trimmed.StartsWith(';'))
            {
                continue;
            }

            if (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.Length > 2)
            {
                currentSection = trimmed[1..^1].Trim();
                if (!sections.ContainsKey(currentSection))
                {
                    sections[currentSection] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }

                continue;
            }

            if (currentSection is null)
            {
                continue;
            }

            int eq = trimmed.IndexOf('=');
            if (eq <= 0)
            {
                continue;
            }

            string key = trimmed[..eq].Trim();
            string value = trimmed[(eq + 1)..].Trim();
            if (key.Length > 0)
            {
                sections[currentSection][key] = value;
            }
        }

        return sections;
    }

    public static (Dictionary<string, Dictionary<string, NgxVersion>> ModelVersions, Dictionary<string, Version> MinDrivers)
        ParseServerConfig(string content)
    {
        Dictionary<string, Dictionary<string, string>> raw = ParseRaw(content);
        var modelVersions = new Dictionary<string, Dictionary<string, NgxVersion>>(StringComparer.OrdinalIgnoreCase);
        var minDrivers = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase);

        foreach ((string section, Dictionary<string, string> entries) in raw)
        {
            if (string.Equals(section, "driver", StringComparison.OrdinalIgnoreCase))
            {
                foreach ((string model, string driverText) in entries)
                {
                    if (Version.TryParse(driverText, out Version? parsedDriver))
                    {
                        minDrivers[model] = parsedDriver;
                    }
                }

                continue;
            }

            if (string.Equals(section, "force_add_update", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var versions = new Dictionary<string, NgxVersion>(StringComparer.OrdinalIgnoreCase);
            foreach ((string key, string value) in entries)
            {
                if (NgxVersion.TryParseDisplay(value, out NgxVersion ver))
                {
                    versions[key] = ver;
                }
            }

            if (versions.Count > 0)
            {
                modelVersions[section] = versions;
            }
        }

        return (modelVersions, minDrivers);
    }

    /// <summary>
    /// Updates specific section/key entries in nvngx_config.txt while preserving all untouched sections,
    /// legacy app mappings, comments, and formatting.
    /// </summary>
    public static string MergeNonDestructive(
        string existingContent,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> updates)
    {
        var pending = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach ((string section, IReadOnlyDictionary<string, string> pairs) in updates)
        {
            if (pairs.Count > 0)
            {
                pending[section] = new Dictionary<string, string>(pairs, StringComparer.OrdinalIgnoreCase);
            }
        }

        if (pending.Count == 0)
        {
            return existingContent;
        }

        var lines = new List<string>();
        using (var reader = new StringReader(existingContent ?? string.Empty))
        {
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                lines.Add(line);
            }
        }

        var output = new List<string>(lines.Count + 16);
        string? currentSection = null;

        void FlushPendingForCurrentSection()
        {
            if (currentSection is null || !pending.TryGetValue(currentSection, out Dictionary<string, string>? remaining))
            {
                return;
            }

            if (remaining.Count > 0)
            {
                // Insert before trailing blank lines so new keys stay visually inside the section.
                int insertAt = output.Count;
                while (insertAt > 0 && string.IsNullOrWhiteSpace(output[insertAt - 1]))
                {
                    insertAt--;
                }

                foreach ((string k, string v) in remaining)
                {
                    output.Insert(insertAt++, $"{k} = {v}");
                }

                remaining.Clear();
            }

            pending.Remove(currentSection);
        }

        foreach (string line in lines)
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.Length > 2)
            {
                FlushPendingForCurrentSection();
                currentSection = trimmed[1..^1].Trim();
                output.Add(line);
                continue;
            }

            if (currentSection is not null &&
                pending.TryGetValue(currentSection, out Dictionary<string, string>? sectionUpdates) &&
                !trimmed.StartsWith('#') && !trimmed.StartsWith(';'))
            {
                int eq = trimmed.IndexOf('=');
                if (eq > 0)
                {
                    string key = trimmed[..eq].Trim();
                    if (sectionUpdates.Remove(key, out string? newValue))
                    {
                        output.Add($"{key} = {newValue}");
                        continue;
                    }
                }
            }

            output.Add(line);
        }

        FlushPendingForCurrentSection();

        foreach ((string section, Dictionary<string, string> remaining) in pending)
        {
            if (remaining.Count == 0)
            {
                continue;
            }

            if (output.Count > 0 && !string.IsNullOrWhiteSpace(output[^1]))
            {
                output.Add(string.Empty);
            }

            output.Add($"[{section}]");
            foreach ((string k, string v) in remaining)
            {
                output.Add($"{k} = {v}");
            }
        }

        var sb = new StringBuilder();
        for (int i = 0; i < output.Count; i++)
        {
            sb.Append(output[i]);
            sb.Append("\r\n");
        }

        return sb.ToString();
    }
}

