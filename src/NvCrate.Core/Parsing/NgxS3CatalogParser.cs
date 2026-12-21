using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NvCrate.Core.Models;

namespace NvCrate.Core.Parsing;

public static partial class NgxS3CatalogParser
{
    private const string ModelsMarker = "/org/nvidia/team/ngx/models/";

    // Matches filenames like "160_E658700.bin", "Windows_mixed_1B0_E658703.zip", "160_B9D2F5C.bin.sha256"
    [GeneratedRegex(@"^(?:(?<prefix>Windows_mixed|Linux_amd64)_)?(?<arch>[0-9A-Fa-f]{3})_(?<app>[0-9A-Fa-f]+)(?<ext>\.(?:bin|zip|dll|txt|json))(?<sha>\.sha256)?$", RegexOptions.CultureInvariant)]
    private static partial Regex PayloadFileRegex();

    public sealed record ParsedBucketResult(
        string SelectedNamespaceId,
        IReadOnlyList<NgxNamespaceSummary> Namespaces,
        IReadOnlyDictionary<string, IReadOnlyList<NgxPayloadEntry>> PayloadsByModel,
        string? ServerConfigKey,
        string? WindowsMixedServerConfigKey);

    public static ParsedBucketResult Parse(string xmlContent, string? preferredNamespaceId = null)
    {
        XDocument doc = XDocument.Parse(xmlContent);
        XNamespace ns = doc.Root?.Name.Namespace ?? XNamespace.None;

        var rawItems = new List<(string Key, long Size, string ETag, DateTimeOffset LastModified)>();
        foreach (XElement content in doc.Descendants(ns + "Contents"))
        {
            string? key = content.Element(ns + "Key")?.Value;
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            long.TryParse(content.Element(ns + "Size")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out long size);
            string etag = (content.Element(ns + "ETag")?.Value ?? string.Empty).Trim('"');
            DateTimeOffset.TryParse(
                content.Element(ns + "LastModified")?.Value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out DateTimeOffset lastModified);

            rawItems.Add((key, size, etag, lastModified));
        }

        // Index all keys per namespace under "<ns>/org/nvidia/team/ngx/models/<model>/versions/<ver>/files/<file>"
        var allKeysSet = new HashSet<string>(rawItems.Select(x => x.Key), StringComparer.Ordinal);
        var entriesByNamespace = new Dictionary<string, List<NgxPayloadEntry>>(StringComparer.OrdinalIgnoreCase);

        foreach ((string key, long size, string etag, DateTimeOffset lastModified) in rawItems)
        {
            int markerIdx = key.IndexOf(ModelsMarker, StringComparison.Ordinal);
            if (markerIdx <= 0)
            {
                continue;
            }

            string namespaceId = key[..markerIdx];
            string remainder = key[(markerIdx + ModelsMarker.Length)..];
            string[] segments = remainder.Split('/', StringSplitOptions.RemoveEmptyEntries);

            // Expected: <model>/versions/<version>/files/<filename>
            if (segments.Length < 5 ||
                !string.Equals(segments[1], "versions", StringComparison.Ordinal) ||
                !string.Equals(segments[3], "files", StringComparison.Ordinal))
            {
                continue;
            }

            string modelName = segments[0];
            string versionFolder = segments[2];
            string fileName = string.Join('/', segments.Skip(4));

            if (!NgxVersion.TryParseRaw(versionFolder, out NgxVersion version))
            {
                continue;
            }

            bool isSha256 = fileName.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase);
            bool isLinux = fileName.StartsWith("Linux_", StringComparison.OrdinalIgnoreCase);
            bool isWindowsMixed = fileName.StartsWith("Windows_mixed_", StringComparison.OrdinalIgnoreCase);
            bool isZip = fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                         fileName.EndsWith(".zip.sha256", StringComparison.OrdinalIgnoreCase);

            string? archPrefix = null;
            string? appId = null;
            Match match = PayloadFileRegex().Match(fileName);
            if (match.Success)
            {
                archPrefix = match.Groups["arch"].Value.ToUpperInvariant();
                appId = match.Groups["app"].Value.ToUpperInvariant();
            }

            string? sha256SidecarKey = !isSha256 && allKeysSet.Contains(key + ".sha256")
                ? key + ".sha256"
                : null;

            var entry = new NgxPayloadEntry(
                namespaceId,
                key,
                modelName,
                version,
                versionFolder,
                fileName,
                size,
                etag,
                lastModified,
                archPrefix,
                appId,
                isWindowsMixed,
                isLinux,
                isZip,
                isSha256,
                sha256SidecarKey);

            if (!entriesByNamespace.TryGetValue(namespaceId, out List<NgxPayloadEntry>? list))
            {
                list = [];
                entriesByNamespace[namespaceId] = list;
            }

            list.Add(entry);
        }

        var summaries = entriesByNamespace
            .Select(kvp =>
            {
                List<NgxPayloadEntry> entries = kvp.Value;
                DateTimeOffset latest = entries.Max(e => e.LastModified);
                int modelCount = entries.Select(e => e.ModelName).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                bool hasConfig = entries.Any(e =>
                    string.Equals(e.ModelName, "config", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(e.FileName, "nvngx_server_config.txt", StringComparison.OrdinalIgnoreCase));

                return new NgxNamespaceSummary(kvp.Key, latest, entries.Count, modelCount, hasConfig);
            })
            .OrderByDescending(s => s.HasServerConfig)
            .ThenByDescending(s => s.LatestTimestamp)
            .ToList();

        if (summaries.Count == 0)
        {
            return new ParsedBucketResult(
                string.Empty,
                [],
                new Dictionary<string, IReadOnlyList<NgxPayloadEntry>>(StringComparer.OrdinalIgnoreCase),
                null,
                null);
        }

        string selectedNs = !string.IsNullOrWhiteSpace(preferredNamespaceId) &&
                            entriesByNamespace.ContainsKey(preferredNamespaceId)
            ? preferredNamespaceId
            : summaries[0].NamespaceId;

        List<NgxPayloadEntry> selectedEntries = entriesByNamespace[selectedNs];

        var byModel = selectedEntries
            .Where(e => !e.IsSha256Sidecar && !e.IsLinux)
            .GroupBy(e => e.ModelName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<NgxPayloadEntry>)g
                    .OrderByDescending(e => e.Version)
                    .ThenBy(e => e.FileName, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

        string? serverConfigKey = selectedEntries
            .Where(e => string.Equals(e.ModelName, "config", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(e.FileName, "nvngx_server_config.txt", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => e.Version)
            .Select(e => e.Key)
            .FirstOrDefault();

        string? winMixedServerConfigKey = selectedEntries
            .Where(e => string.Equals(e.ModelName, "config", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(e.FileName, "Windows_mixed_nvngx_server_config.txt", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => e.Version)
            .Select(e => e.Key)
            .FirstOrDefault();

        return new ParsedBucketResult(selectedNs, summaries, byModel, serverConfigKey, winMixedServerConfigKey);
    }
}

