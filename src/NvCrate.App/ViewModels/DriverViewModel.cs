using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NvCrate.App.Services;
using NvCrate.Core.Configuration;
using NvCrate.Core.Formatting;
using NvCrate.Core.Models;

namespace NvCrate.App.ViewModels;

public sealed record DriverFileDisplayItem(
    string FileName,
    string FullPath,
    string SizeText,
    string MetadataSummary,
    string DescriptionText);

public sealed partial class DriverViewModel : ObservableObject
{
    public NgxWorkspaceStore Store { get; }
    private readonly IElevationService _elevationService;
    private readonly ILocalizationService _loc;
    private readonly NgxUpdaterOptions _options;

    [ObservableProperty]
    public partial List<DriverFileDisplayItem> BuiltinFiles { get; set; } = [];

    [ObservableProperty]
    public partial string GpuName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ArchAndDriverText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DriverStorePath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanOpenDriverStore { get; set; }

    [ObservableProperty]
    public partial string VramText { get; set; } = "-";

    [ObservableProperty]
    public partial string ResizableBarText { get; set; } = "-";

    [ObservableProperty]
    public partial string PcieLinkText { get; set; } = "-";

    [ObservableProperty]
    public partial string VbiosAndDateText { get; set; } = "-";

    [ObservableProperty]
    public partial string RuntimeApiPrimaryText { get; set; } = "-";

    [ObservableProperty]
    public partial string RuntimeApiSecondaryText { get; set; } = string.Empty;

    public string DriverStoreLabel => _loc.GetString("DriverStorePathLabel");
    public string DriverArchLabel => _loc.GetString("DriverArchLabel");
    public string VramMetricLabel => _loc.GetString("DriverVramLabel");
    public string PcieMetricLabel => _loc.GetString("DriverPcieLabel");
    public string FirmwareMetricLabel => _loc.GetString("DriverFirmwareLabel");
    public string RuntimeApisMetricLabel => _loc.GetString("DriverRuntimeApisLabel");

    public DriverViewModel(
        NgxWorkspaceStore store,
        IElevationService elevationService,
        ILocalizationService loc,
        NgxUpdaterOptions? options = null)
    {
        Store = store;
        _elevationService = elevationService;
        _loc = loc;
        _options = options ?? NgxUpdaterOptions.Default;

        Store.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NgxWorkspaceStore.DriverInfo))
            {
                RefreshProjection();
            }
        };

        RefreshProjection();
    }

    public void RefreshProjection()
    {
        DriverNgxInfo? info = Store.DriverInfo;
        GpuName = string.IsNullOrWhiteSpace(info?.GpuName) ? _loc.GetString("MetricGpuUnknown") : info.GpuName;
        string driverVer = info?.DriverVersionString ?? "-";
        string arch = DisplayFormatters.FriendlyArchitectureName(info?.GpuArchPrefix ?? _options.DefaultFallbackArchPrefix, _loc);
        ArchAndDriverText = _loc.Format("DriverArchPrimaryFormat", arch, driverVer);
        DriverStorePath = info?.DriverStorePath ?? "-";
        CanOpenDriverStore = !string.IsNullOrWhiteSpace(info?.DriverStorePath) && Directory.Exists(info.DriverStorePath);

        GpuHardwareDetails? hw = info?.HardwareDetails;
        VramText = hw?.VramBytes is { } vram ? ByteSizeFormatter.Format(vram) : "-";
        ResizableBarText = hw?.ResizableBarEnabled switch
        {
            true => _loc.GetString("DriverRebarEnabled"),
            false => _loc.GetString("DriverRebarDisabled"),
            null => _loc.GetString("DriverRebarUnknown")
        };

        PcieLinkText = string.IsNullOrWhiteSpace(hw?.PcieLinkSummary) ? "-" : hw.PcieLinkSummary;

        string vbios = string.IsNullOrWhiteSpace(hw?.VbiosVersion) ? "-" : hw.VbiosVersion;
        string date = string.IsNullOrWhiteSpace(hw?.DriverDate) ? "-" : hw.DriverDate;
        VbiosAndDateText = _loc.Format("DriverVbiosDateFormat", vbios, date);

        string cuda = string.IsNullOrWhiteSpace(hw?.CudaDriverVersion) ? "-" : hw.CudaDriverVersion;
        string vulkan = string.IsNullOrWhiteSpace(hw?.VulkanLoaderVersion) ? "-" : hw.VulkanLoaderVersion;
        RuntimeApiPrimaryText = _loc.Format("DriverCudaFormat", cuda);
        RuntimeApiSecondaryText = _loc.Format("DriverVulkanFormat", vulkan);

        if (info is null)
        {
            BuiltinFiles = [];
            return;
        }

        var files = new List<DriverFileDisplayItem>(info.BuiltinFiles.Count);
        foreach (DriverNgxFile file in info.BuiltinFiles)
        {
            string meta = _loc.Format(
                "DriverFileMetaFormat",
                file.PeFileVersion ?? "-",
                DisplayFormatters.TrustLabel(file.TrustState, _loc),
                file.LastWriteTimeUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));

            files.Add(new DriverFileDisplayItem(
                file.FileName,
                file.FullPath,
                ByteSizeFormatter.Format(file.Size),
                meta,
                file.PeDescription ?? string.Empty));
        }

        BuiltinFiles = files;
    }

    [RelayCommand]
    private void OpenDriverStore()
    {
        if (Store.DriverInfo?.DriverStorePath is { Length: > 0 } path)
        {
            _elevationService.OpenFolderInExplorer(path);
        }
    }

    [RelayCommand]
    private Task VerifySignaturesAsync() => Store.RefreshLocalAndSystemAsync(verifySignatures: true);
}
