namespace NvCrate.Core.Models;

public sealed record DriverNgxFile(
    string FileName,
    string FullPath,
    long Size,
    DateTimeOffset LastWriteTimeUtc,
    string? PeFileVersion,
    string? PeDescription,
    AuthenticodeTrustState TrustState,
    string? SignerName);

public sealed record GpuHardwareDetails(
    long? VramBytes,
    long? Bar1Bytes,
    bool? ResizableBarEnabled,
    string? PcieLinkSummary,
    string? VbiosVersion,
    string? DriverDate,
    string? PciDeviceId,
    string? CudaDriverVersion,
    string? VulkanLoaderVersion);

public sealed record DriverNgxInfo(
    string? GpuName,
    string GpuArchPrefix,
    string? DriverVersionString,
    Version? DriverVersion,
    string? DriverStorePath,
    string? NgxUpdaterExePath,
    IReadOnlyList<DriverNgxFile> BuiltinFiles,
    string NgxRootPath,
    string NgxModelsPath,
    bool IsElevated,
    GpuHardwareDetails? HardwareDetails = null);
