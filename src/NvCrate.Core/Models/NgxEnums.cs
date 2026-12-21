namespace NvCrate.Core.Models;

public enum NgxModelCategory
{
    CoreDlss,
    Streamline,
    StreamlineOverride,
    RtxVideo,
    Configuration,
    Broadcast,
    ProjectRise,
    Other
}

public enum NgxModelStatus
{
    UpToDate,
    UpdateAvailable,
    MissingLocally,
    CorruptOrEmpty,
    Incomplete,
    LocalOnly,
    DriverIncompatible
}

public enum AuthenticodeTrustState
{
    NotChecked,
    ValidNvidia,
    ValidOther,
    NotSigned,
    Invalid
}
