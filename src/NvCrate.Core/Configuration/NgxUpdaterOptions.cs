namespace NvCrate.Core.Configuration;

public sealed record StreamlinePackageDefinition(
    string ParentModelName,
    string DefaultAppId,
    IReadOnlyList<string> ChildModelNames);

public sealed class NgxUpdaterOptions
{
    public static NgxUpdaterOptions Default { get; } = new();

    public string AppDataFolderName { get; init; } = "NvCrate";

    public string RepositoryOwner { get; init; } = "Syxhen";

    public string RepositoryName { get; init; } = "NvCrate";

    public string RepositoryBaseUrl => $"https://github.com/{RepositoryOwner}/{RepositoryName}";

    public string OtaBaseEndpoint { get; init; } = "https://ngx.download.nvidia.com/";

    public string GitHubLatestReleaseApiUrl
    {
        get => _gitHubLatestReleaseApiUrl ?? $"https://api.github.com/repos/{RepositoryOwner}/{RepositoryName}/releases/latest";
        init => _gitHubLatestReleaseApiUrl = value;
    }

    private readonly string? _gitHubLatestReleaseApiUrl;

    public string LocalAppDataRootPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        AppDataFolderName);

    public string SettingsFilePath => Path.Combine(LocalAppDataRootPath, "settings.json");

    public string BackupsRootPath => Path.Combine(LocalAppDataRootPath, "Backups");

    public string UpdateStagingRootPath => Path.Combine(LocalAppDataRootPath, "Updates", "Staging");

    public Uri OtaBaseUri => new(
        OtaBaseEndpoint.EndsWith('/') ? OtaBaseEndpoint : OtaBaseEndpoint + "/",
        UriKind.Absolute);

    public string DefaultNgxRootPath { get; init; } = @"C:\ProgramData\NVIDIA\NGX";

    public string DefaultFallbackArchPrefix { get; init; } = "160";

    public string DefaultGenericAppId { get; init; } = "E658703";

    public string DefaultOverrideAppId { get; init; } = "E658700";

    public TimeSpan HttpTimeout { get; init; } = TimeSpan.FromMinutes(15);

    public string UserAgent { get; init; } = "NvCrate/1.0";

    public IReadOnlySet<string> UniversalAppIds { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "E658700",
        "E658703"
    };

    public IReadOnlyDictionary<string, string> ExpectedConfigFiles { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["nvngx_deny_list.txt"] = "1",
            ["nvngx_mapping.json"] = "1",
            ["nvngx_server_config.txt"] = "2"
        };

    public IReadOnlyList<StreamlinePackageDefinition> StreamlinePackages { get; init; } =
    [
        new StreamlinePackageDefinition(
            "sl_sdk_0",
            "E658703",
            [
                "sl_common_0", "sl_deepdvc_0", "sl_dlss_0", "sl_dlss_d_0", "sl_dlss_g_0",
                "sl_nis_0", "sl_nvperf_0", "sl_pcl_0", "sl_reflex_0"
            ]),
        new StreamlinePackageDefinition(
            "sl_sdk_override_0",
            "E658700",
            [
                "sl_common_override_0", "sl_deepdvc_override_0", "sl_dlss_override_0",
                "sl_dlss_d_override_0", "sl_dlss_g_override_0", "sl_nis_override_0",
                "sl_nvperf_override_0", "sl_pcl_override_0", "sl_reflex_override_0"
            ])
    ];

    public IReadOnlyList<string> DriverBuiltinFileNames { get; init; } =
    [
        "_nvngx.dll",
        "nvngx.dll",
        "nvngx_dlss.dll",
        "nvngx_dlssd.dll",
        "nvngx_dlssg.dll",
        "nvngx_update.exe"
    ];
}

