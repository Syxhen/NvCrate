using System.Diagnostics;
using System.Runtime.InteropServices;
using NvCrate.Core.Models;

namespace NvCrate.Core.Services;

public static partial class AuthenticodeVerifier
{
    private const uint WtdUiNone = 2;
    private const uint WtdRevocationCheckNone = 0;
    private const uint WtdChoiceFile = 1;
    private const uint WtdStateActionVerify = 1;
    private const uint WtdStateActionClose = 2;
    private const uint WtdCacheOnlyUrlRetrieval = 0x00000004;

    private const int TrustENoSignature = unchecked((int)0x800B0100);

    private static readonly Guid ActionGenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        public uint StructSize;
        public IntPtr FilePath;
        public IntPtr FileHandle;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustData
    {
        public uint StructSize;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UIChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr FileInfoPtr;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProvFlags;
        public uint UIContext;
        public IntPtr SignatureSettings;
    }

    [LibraryImport("wintrust.dll", EntryPoint = "WinVerifyTrust")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int WinVerifyTrustNative(IntPtr hwnd, ref Guid pgActionID, ref WinTrustData pWVTData);

    public static (AuthenticodeTrustState State, string? SignerName) VerifyFile(string filePath)
    {
        if (!File.Exists(filePath))
        {
            return (AuthenticodeTrustState.Invalid, null);
        }

        string? companyName = null;
        try
        {
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(filePath);
            companyName = string.IsNullOrWhiteSpace(info.CompanyName) ? null : info.CompanyName.Trim();
        }
        catch
        {
            // Non-PE files may not expose version metadata.
        }

        IntPtr filePathPtr = IntPtr.Zero;
        IntPtr fileInfoPtr = IntPtr.Zero;

        try
        {
            filePathPtr = Marshal.StringToCoTaskMemUni(filePath);
            var fileInfo = new WinTrustFileInfo
            {
                StructSize = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
                FilePath = filePathPtr,
                FileHandle = IntPtr.Zero,
                KnownSubject = IntPtr.Zero
            };

            fileInfoPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<WinTrustFileInfo>());
            Marshal.StructureToPtr(fileInfo, fileInfoPtr, false);

            var trustData = new WinTrustData
            {
                StructSize = (uint)Marshal.SizeOf<WinTrustData>(),
                UIChoice = WtdUiNone,
                RevocationChecks = WtdRevocationCheckNone,
                UnionChoice = WtdChoiceFile,
                FileInfoPtr = fileInfoPtr,
                StateAction = WtdStateActionVerify,
                ProvFlags = WtdCacheOnlyUrlRetrieval
            };

            Guid action = ActionGenericVerifyV2;
            int result = WinVerifyTrustNative(IntPtr.Zero, ref action, ref trustData);

            // Release the OS trust state handle before returning.
            trustData.StateAction = WtdStateActionClose;
            _ = WinVerifyTrustNative(IntPtr.Zero, ref action, ref trustData);

            if (result == 0)
            {
                bool isNvidia = companyName is not null &&
                                companyName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase);
                return (isNvidia ? AuthenticodeTrustState.ValidNvidia : AuthenticodeTrustState.ValidOther, companyName);
            }

            return result == TrustENoSignature
                ? (AuthenticodeTrustState.NotSigned, companyName)
                : (AuthenticodeTrustState.Invalid, companyName);
        }
        catch
        {
            return (AuthenticodeTrustState.NotChecked, companyName);
        }
        finally
        {
            if (fileInfoPtr != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(fileInfoPtr);
            }

            if (filePathPtr != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(filePathPtr);
            }
        }
    }
}
