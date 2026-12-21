using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace NvCrate.Core.Services;

public interface INvApiDrsClient
{
    bool TryReadGlobalDwordSettings(
        IReadOnlyList<uint> settingIds,
        out Dictionary<uint, uint> values,
        out string? errorMessage);

    bool TryWriteGlobalDwordSettings(
        IReadOnlyDictionary<uint, uint?> values,
        out string? errorMessage);
}

public sealed class NvApiDrsClient : INvApiDrsClient
{
    private const uint IdInitialize = 0x0150E828;
    private const uint IdUnload = 0xD22BDD7E;
    private const uint IdDrsCreateSession = 0x0694D52E;
    private const uint IdDrsLoadSettings = 0x375DBD6B;
    private const uint IdDrsSaveSettings = 0xFCBC7E14;
    private const uint IdDrsDestroySession = 0xDAD9CFF8;
    private const uint IdDrsGetBaseProfile = 0xDA8466A0;
    private const uint IdDrsGetSetting = 0x73BF8338;
    private const uint IdDrsSetSetting = 0x577DD202;
    private const uint IdDrsRestoreProfileDefaultSetting = 0x53F0381E;

    // NVDRS_SETTING_V1 exact byte layout (nvapi.h):
    // 0: version (4), 4: settingName (4096), 4100: settingId (4), 4104: settingType (4),
    // 4108: settingLocation (4), 4112: isCurrentPredefined (4), 4116: isPredefinedValid (4),
    // 4120: predefined union (4100), 8220: current union (4100) => total 12320 bytes.
    private const int NvDrsSettingSize = 12320;
    private const uint NvDrsSettingVer1 = NvDrsSettingSize | (1u << 16);
    private const int OffsetVersion = 0;
    private const int OffsetSettingId = 4100;
    private const int OffsetSettingType = 4104;
    private const int OffsetCurrentValue = 8220;
    private const uint SettingTypeDword = 0;

    private const int NvApiOk = 0;
    private const int NvApiSettingNotFound = -160;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint QueryInterfaceDelegate(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvApiSimpleDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsCreateSessionDelegate(out nint hSession);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsSessionDelegate(nint hSession);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsGetBaseProfileDelegate(nint hSession, out nint hProfile);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsGetSettingDelegate(nint hSession, nint hProfile, uint settingId, nint pSetting);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsSetSettingDelegate(nint hSession, nint hProfile, nint pSetting);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsRestoreDefaultSettingDelegate(nint hSession, nint hProfile, uint settingId);

    public bool TryReadGlobalDwordSettings(
        IReadOnlyList<uint> settingIds,
        out Dictionary<uint, uint> values,
        out string? errorMessage)
    {
        values = [];
        errorMessage = null;

        if (!TryOpenSession(out NvApiSession? session, out errorMessage) || session is null)
        {
            return false;
        }

        using (session)
        {
            byte[] buffer = new byte[NvDrsSettingSize];
            unsafe
            {
                fixed (byte* ptr = buffer)
                {
                    foreach (uint settingId in settingIds)
                    {
                        Array.Clear(buffer);
                        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(OffsetVersion, 4), NvDrsSettingVer1);
                        int status = session.GetSetting(session.SessionHandle, session.BaseProfileHandle, settingId, (nint)ptr);
                        if (status == NvApiOk)
                        {
                            uint currentVal = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(OffsetCurrentValue, 4));
                            values[settingId] = currentVal;
                        }
                        else if (status != NvApiSettingNotFound)
                        {
                            errorMessage = $"NVAPI DRS read error ({status}) for 0x{settingId:X8}.";
                            return false;
                        }
                    }
                }
            }
        }

        return true;
    }

    public bool TryWriteGlobalDwordSettings(
        IReadOnlyDictionary<uint, uint?> values,
        out string? errorMessage)
    {
        errorMessage = null;

        if (!TryOpenSession(out NvApiSession? session, out errorMessage) || session is null)
        {
            return false;
        }

        using (session)
        {
            byte[] buffer = new byte[NvDrsSettingSize];
            unsafe
            {
                fixed (byte* ptr = buffer)
                {
                    foreach (KeyValuePair<uint, uint?> kvp in values)
                    {
                        if (kvp.Value is null)
                        {
                            int restoreStatus = session.RestoreDefault(session.SessionHandle, session.BaseProfileHandle, kvp.Key);
                            if (restoreStatus != NvApiOk && restoreStatus != NvApiSettingNotFound)
                            {
                                errorMessage = $"NVAPI DRS reset error ({restoreStatus}) for 0x{kvp.Key:X8}.";
                                return false;
                            }

                            continue;
                        }

                        Array.Clear(buffer);
                        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(OffsetVersion, 4), NvDrsSettingVer1);
                        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(OffsetSettingId, 4), kvp.Key);
                        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(OffsetSettingType, 4), SettingTypeDword);
                        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(OffsetCurrentValue, 4), kvp.Value.Value);

                        int setStatus = session.SetSetting(session.SessionHandle, session.BaseProfileHandle, (nint)ptr);
                        if (setStatus != NvApiOk)
                        {
                            errorMessage = $"NVAPI DRS write error ({setStatus}) for 0x{kvp.Key:X8}.";
                            return false;
                        }
                    }
                }
            }

            int saveStatus = session.SaveSettings(session.SessionHandle);
            if (saveStatus != NvApiOk)
            {
                errorMessage = $"NVAPI DRS save error ({saveStatus}).";
                return false;
            }
        }

        return true;
    }

    private static bool TryOpenSession(out NvApiSession? session, out string? error)
    {
        session = null;
        error = null;

        if (!OperatingSystem.IsWindows())
        {
            error = "NVAPI is only available on Windows.";
            return false;
        }

        if (!NativeLibrary.TryLoad("nvapi64.dll", out nint libHandle))
        {
            error = "nvapi64.dll was not found. Install an NVIDIA display driver to configure DRS overrides.";
            return false;
        }

        try
        {
            if (!NativeLibrary.TryGetExport(libHandle, "nvapi_QueryInterface", out nint queryPtr))
            {
                NativeLibrary.Free(libHandle);
                error = "nvapi64.dll does not export nvapi_QueryInterface.";
                return false;
            }

            var query = Marshal.GetDelegateForFunctionPointer<QueryInterfaceDelegate>(queryPtr);
            var init = Resolve<NvApiSimpleDelegate>(query, IdInitialize);
            var unload = Resolve<NvApiSimpleDelegate>(query, IdUnload);
            var createSession = Resolve<DrsCreateSessionDelegate>(query, IdDrsCreateSession);
            var loadSettings = Resolve<DrsSessionDelegate>(query, IdDrsLoadSettings);
            var saveSettings = Resolve<DrsSessionDelegate>(query, IdDrsSaveSettings);
            var destroySession = Resolve<DrsSessionDelegate>(query, IdDrsDestroySession);
            var getBaseProfile = Resolve<DrsGetBaseProfileDelegate>(query, IdDrsGetBaseProfile);
            var getSetting = Resolve<DrsGetSettingDelegate>(query, IdDrsGetSetting);
            var setSetting = Resolve<DrsSetSettingDelegate>(query, IdDrsSetSetting);
            var restoreDefault = Resolve<DrsRestoreDefaultSettingDelegate>(query, IdDrsRestoreProfileDefaultSetting);

            if (init is null || createSession is null || loadSettings is null || saveSettings is null ||
                destroySession is null || getBaseProfile is null || getSetting is null ||
                setSetting is null || restoreDefault is null)
            {
                NativeLibrary.Free(libHandle);
                error = "Installed NVIDIA driver does not expose all required DRS entry points.";
                return false;
            }

            int initStatus = init();
            if (initStatus != NvApiOk)
            {
                NativeLibrary.Free(libHandle);
                error = $"NVAPI initialization failed ({initStatus}).";
                return false;
            }

            int createStatus = createSession(out nint hSession);
            if (createStatus != NvApiOk || hSession == 0)
            {
                unload?.Invoke();
                NativeLibrary.Free(libHandle);
                error = $"NVAPI DRS session creation failed ({createStatus}).";
                return false;
            }

            int loadStatus = loadSettings(hSession);
            if (loadStatus != NvApiOk)
            {
                destroySession(hSession);
                unload?.Invoke();
                NativeLibrary.Free(libHandle);
                error = $"NVAPI DRS load failed ({loadStatus}).";
                return false;
            }

            int profileStatus = getBaseProfile(hSession, out nint hProfile);
            if (profileStatus != NvApiOk || hProfile == 0)
            {
                destroySession(hSession);
                unload?.Invoke();
                NativeLibrary.Free(libHandle);
                error = $"NVAPI DRS base profile query failed ({profileStatus}).";
                return false;
            }

            session = new NvApiSession(
                libHandle,
                hSession,
                hProfile,
                getSetting,
                setSetting,
                restoreDefault,
                saveSettings,
                destroySession,
                unload);
            return true;
        }
        catch (Exception ex)
        {
            NativeLibrary.Free(libHandle);
            error = ex.Message;
            return false;
        }
    }

    private static TDelegate? Resolve<TDelegate>(QueryInterfaceDelegate query, uint id)
        where TDelegate : Delegate
    {
        nint ptr = query(id);
        return ptr == 0 ? null : Marshal.GetDelegateForFunctionPointer<TDelegate>(ptr);
    }

    private sealed class NvApiSession : IDisposable
    {
        private readonly nint _libHandle;
        private readonly DrsSessionDelegate _destroySession;
        private readonly NvApiSimpleDelegate? _unload;
        private bool _disposed;

        public nint SessionHandle { get; }
        public nint BaseProfileHandle { get; }
        public DrsGetSettingDelegate GetSetting { get; }
        public DrsSetSettingDelegate SetSetting { get; }
        public DrsRestoreDefaultSettingDelegate RestoreDefault { get; }
        public DrsSessionDelegate SaveSettings { get; }

        public NvApiSession(
            nint libHandle,
            nint sessionHandle,
            nint baseProfileHandle,
            DrsGetSettingDelegate getSetting,
            DrsSetSettingDelegate setSetting,
            DrsRestoreDefaultSettingDelegate restoreDefault,
            DrsSessionDelegate saveSettings,
            DrsSessionDelegate destroySession,
            NvApiSimpleDelegate? unload)
        {
            _libHandle = libHandle;
            SessionHandle = sessionHandle;
            BaseProfileHandle = baseProfileHandle;
            GetSetting = getSetting;
            SetSetting = setSetting;
            RestoreDefault = restoreDefault;
            SaveSettings = saveSettings;
            _destroySession = destroySession;
            _unload = unload;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                _destroySession(SessionHandle);
                _unload?.Invoke();
            }
            finally
            {
                NativeLibrary.Free(_libHandle);
            }
        }
    }
}
