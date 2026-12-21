using NvCrate.Core.Models;

namespace NvCrate.Core.Parsing;

public static class NgxPackageConfigParser
{
    public static IReadOnlyList<NgxPackageRule> Parse(string content)
    {
        var rules = new List<NgxPackageRule>();
        using var reader = new StringReader(content);
        string? line;

        while ((line = reader.ReadLine()) is not null)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#') || trimmed.StartsWith(';'))
            {
                continue;
            }

            string[] parts = trimmed.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length < 4)
            {
                continue;
            }

            string targetModel = parts[0];
            if (!NgxVersion.TryParseDisplay(parts[1], out NgxVersion version))
            {
                continue;
            }

            string ext = parts[2].StartsWith('.') ? parts[2] : "." + parts[2];
            string sourceFile = parts[3];

            if (targetModel.Length > 0 && sourceFile.Length > 0)
            {
                rules.Add(new NgxPackageRule(targetModel, version, ext, sourceFile));
            }
        }

        return rules;
    }
}

