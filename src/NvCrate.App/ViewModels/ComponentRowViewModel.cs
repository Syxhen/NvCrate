using CommunityToolkit.Mvvm.ComponentModel;
using NvCrate.App.Services;
using NvCrate.Core.Formatting;
using NvCrate.Core.Models;

namespace NvCrate.App.ViewModels;

public sealed record PendingPayloadDisplayItem(
    string FileName,
    string VersionTransitionText,
    string SizeText,
    string ReasonText,
    string HashBadgeText,
    bool HasSha256);

public sealed record LocalFileDisplayItem(
    string RelativePath,
    string FileName,
    string MetadataSummary,
    string SizeText,
    string DescriptionText,
    bool IsEmpty);

public sealed partial class ComponentRowViewModel : ObservableObject
{
    public NgxComponentAudit Audit { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string ModelName => Audit.ModelName;
    public string FriendlyName { get; }
    public bool HasFriendlyName { get; }
    public NgxModelCategory Category => Audit.Category;
    public NgxModelStatus Status => Audit.Status;
    public string CategoryLabel { get; }
    public string StatusLabel { get; }
    public string StatusGlyph { get; }
    public string LocalVersionText { get; }
    public string RemoteVersionText { get; }
    public string ChangeDetailText { get; }
    public string ActionDeltaFromText { get; }
    public string ActionDeltaToText { get; }
    public bool ShowDeltaArrow { get; }
    public string ActionSublabelText { get; }
    public string ActionButtonLabel { get; }
    public string ActionTooltipText { get; }
    public string MinDriverText { get; }
    public string LocalSizeText { get; }
    public string DownloadSizeText { get; }
    public bool CanSync => Audit.CanSync;
    public bool IsOptionalSuite => Audit.IsOptionalSuite;
    public string OptionalBadgeText { get; }
    public bool HasParentPackage => Audit.ParentPackageModel is not null;
    public string ParentPackageNote { get; }
    public bool HasPendingDownloads => PendingPayloads.Count > 0;
    public bool HasLocalFiles => LocalFiles.Count > 0;
    public bool CanOpenFolder => Audit.LocalModel is not null && Directory.Exists(Audit.LocalModel.DirectoryPath);
    public string? LocalFolderPath => Audit.LocalModel?.DirectoryPath;

    public IReadOnlyList<PendingPayloadDisplayItem> PendingPayloads { get; }
    public IReadOnlyList<LocalFileDisplayItem> LocalFiles { get; }

    public ComponentRowViewModel(NgxComponentAudit audit, ILocalizationService loc)
    {
        Audit = audit;
        IsSelected = audit.IsDefaultSyncTarget;

        string? friendly = DisplayFormatters.FriendlyModelName(audit.ModelName, loc);
        HasFriendlyName = !string.IsNullOrWhiteSpace(friendly);
        FriendlyName = friendly ?? string.Empty;

        CategoryLabel = DisplayFormatters.CategoryLabel(audit.Category, loc);
        StatusLabel = DisplayFormatters.StatusLabel(audit.Status, loc);
        StatusGlyph = DisplayFormatters.StatusGlyph(audit.Status);

        LocalVersionText = audit.LocalLatestVersion?.ToDisplayString() ?? loc.GetString("DetailNotInstalled");
        RemoteVersionText = audit.RemoteLatestVersion?.ToDisplayString() ?? "-";
        MinDriverText = audit.MinDriverVersion is not null
            ? $"{audit.MinDriverVersion.Major}.{audit.MinDriverVersion.Minor:D2}"
            : loc.GetString("DetailAnyDriver");

        LocalSizeText = ByteSizeFormatter.Format(audit.LocalTotalBytes);
        DownloadSizeText = audit.PendingDownloadBytes > 0
            ? ByteSizeFormatter.Format(audit.PendingDownloadBytes)
            : "-";

        ActionButtonLabel = audit.Status switch
        {
            NgxModelStatus.MissingLocally => loc.GetString("ActionInstall"),
            NgxModelStatus.CorruptOrEmpty or NgxModelStatus.Incomplete => loc.GetString("ActionRepair"),
            _ => loc.GetString("ActionUpdate")
        };
        ActionTooltipText = loc.GetString("ActionTooltipSync");

        (ChangeDetailText, ActionDeltaFromText, ActionDeltaToText, ShowDeltaArrow, ActionSublabelText) =
            BuildActionSummary(audit, loc, LocalVersionText, RemoteVersionText, DownloadSizeText);

        OptionalBadgeText = loc.GetString("OptionalBadge");
        ParentPackageNote = audit.ParentPackageModel is not null
            ? loc.Format("DetailParentPackageNote", audit.ParentPackageModel)
            : string.Empty;

        PendingPayloads = audit.PendingDownloads
            .Select(p => new PendingPayloadDisplayItem(
                p.Payload.FileName,
                FormatPayloadTransition(p, loc),
                ByteSizeFormatter.Format(p.Payload.Size),
                loc.GetString(p.ReasonCode),
                p.Payload.Sha256SidecarKey is not null
                    ? loc.GetString("Sha256Badge")
                    : p.Payload.HasSinglePartMd5ETag
                        ? loc.GetString("Md5Badge")
                        : string.Empty,
                p.Payload.Sha256SidecarKey is not null))
            .ToList();

        var localFileRows = new List<LocalFileDisplayItem>();
        if (audit.LocalModel is not null)
        {
            foreach (LocalNgxVersion ver in audit.LocalModel.Versions)
            {
                foreach (LocalNgxFile file in ver.Files)
                {
                    string meta = loc.Format(
                        "LocalFileMetaFormat",
                        ver.Version.ToDisplayString(),
                        file.PeFileVersion ?? "-",
                        DisplayFormatters.TrustLabel(file.TrustState, loc));

                    localFileRows.Add(new LocalFileDisplayItem(
                        file.RelativePath,
                        file.FileName,
                        meta,
                        file.Size == 0 ? loc.GetString("EmptyFileWarning") : ByteSizeFormatter.Format(file.Size),
                        file.PeDescription ?? file.OriginalFilename ?? string.Empty,
                        file.Size == 0));
                }
            }
        }

        LocalFiles = localFileRows;
    }

    private static (string Detail, string From, string To, bool ShowArrow, string Sublabel) BuildActionSummary(
        NgxComponentAudit audit,
        ILocalizationService loc,
        string localLatestText,
        string remoteLatestText,
        string downloadSizeText)
    {
        if (audit.PendingDownloads.Count == 0)
        {
            return (
                audit.ParentPackageModel is not null
                    ? loc.Format("DetailParentPackageNote", audit.ParentPackageModel)
                    : DisplayFormatters.StatusLabel(audit.Status, loc),
                localLatestText,
                remoteLatestText,
                true,
                downloadSizeText);
        }

        if (audit.PendingDownloads.Count > 1)
        {
            PlannedPayloadDownload first = audit.PendingDownloads[0];
            return (
                loc.Format("ChangeMultiPayloadSummary", audit.PendingDownloads.Count, first.Payload.FileName),
                string.Empty,
                loc.Format("DeltaMultiPayloads", audit.PendingDownloads.Count),
                false,
                downloadSizeText);
        }

        PlannedPayloadDownload single = audit.PendingDownloads[0];
        string remoteSize = ByteSizeFormatter.Format(single.Payload.Size);

        if (single.AppId is null)
        {
            if (single.LocalFileSize == 0)
            {
                return (
                    loc.Format("ChangeEmptyFileDetail", single.Payload.FileName, remoteSize),
                    ByteSizeFormatter.Format(0),
                    remoteSize,
                    true,
                    single.Payload.FileName);
            }

            if (single.LocalFileSize is long localBytes)
            {
                string localSizeStr = ByteSizeFormatter.Format(localBytes);
                return (
                    loc.Format("ChangeSizeMismatchDetail", single.Payload.FileName, localSizeStr, remoteSize),
                    localSizeStr,
                    remoteSize,
                    true,
                    single.Payload.FileName);
            }

            return (
                loc.Format("ChangeMissingFileDetail", single.Payload.FileName, remoteSize),
                loc.GetString("DetailNotInstalled"),
                single.TargetVersion.ToDisplayString(),
                true,
                loc.Format("DeltaFileSublabel", single.Payload.FileName, remoteSize));
        }

        string targetVer = single.TargetVersion.ToDisplayString();
        string profileLabel = DisplayFormatters.FriendlyAppProfileName(single.AppId, loc);
        if (single.CurrentLocalVersion is NgxVersion curVer)
        {
            string curText = curVer.ToDisplayString();
            bool folderHasHigherGlobal = audit.LocalLatestVersion is NgxVersion globalVer && globalVer > single.TargetVersion;

            string detail = folderHasHigherGlobal
                ? loc.Format("ChangeAppUpdateDetail", profileLabel, curText, targetVer, single.Payload.FileName, localLatestText)
                : loc.Format("ChangeAppSameLatestDetail", profileLabel, curText, targetVer, single.Payload.FileName);

            return (
                detail,
                curText,
                targetVer,
                true,
                loc.Format("DeltaAppSublabel", profileLabel, remoteSize));
        }

        return (
            loc.Format("ChangeMissingAppDetail", profileLabel, targetVer, single.Payload.FileName),
            loc.GetString("DetailNotInstalled"),
            targetVer,
            true,
            loc.Format("DeltaAppSublabel", profileLabel, remoteSize));
    }

    private static string FormatPayloadTransition(PlannedPayloadDownload item, ILocalizationService loc)
    {
        if (item.AppId is null)
        {
            return item.LocalFileSize is long localSize
                ? loc.Format("PayloadTransitionSizeFormat", ByteSizeFormatter.Format(localSize), ByteSizeFormatter.Format(item.Payload.Size))
                : loc.Format("PayloadTransitionVersionFormat", item.TargetVersion.ToDisplayString());
        }

        string fromText = item.CurrentLocalVersion?.ToDisplayString() ?? loc.GetString("DetailNotInstalled");
        return loc.Format("PayloadTransitionAppFormat", DisplayFormatters.FriendlyAppProfileName(item.AppId, loc), fromText, item.TargetVersion.ToDisplayString());
    }
}
