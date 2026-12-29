using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record AudioEndpointInfo(
    string Flow,
    string Id,
    string FriendlyName,
    bool IsDefault,
    string FormatSummary = "Unavailable",
    bool IsUsb = false);

/// <summary>
/// Read-only Windows Core Audio (WASAPI) endpoint enumeration using MMDeviceEnumerator.
/// Strictly reads endpoint metadata via IPropertyStore(STGM_READ); NEVER opens capture/microphone streams.
/// </summary>
public static class AudioEndpointDiagnostics
{
    private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IidIMMDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    private static readonly PropertyKey PkeyDeviceFriendlyName = new(new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);
    private static readonly PropertyKey PkeyDeviceEnumeratorName = new(new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 24);
    private static readonly PropertyKey PkeyAudioEngineDeviceFormat = new(new("F19F064D-082C-4E27-BC73-6882A1BB8E4C"), 0);
    private const uint ClsctxAll = 0x17;
    private const int ERender = 0;
    private const int ECapture = 1;
    private const int EConsole = 0;
    private const uint DeviceStateActive = 0x00000001;
    private const uint StgmRead = 0x00000000;
    private const ushort VtLpwstr = 31;
    private const ushort VtBlob = 65;

    public static string ParseWaveFormatEx(byte[]? blob)
    {
        if (blob is null || blob.Length < 16) return "Unavailable";
        var formatTag = BinaryPrimitives.ReadUInt16LittleEndian(blob.AsSpan(0, 2));
        var channels = BinaryPrimitives.ReadUInt16LittleEndian(blob.AsSpan(2, 2));
        var sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(blob.AsSpan(4, 4));
        var bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(blob.AsSpan(14, 2));
        if (channels == 0 || sampleRate == 0) return "Unavailable";
        var bitLabel = bitsPerSample > 0 ? $" · {bitsPerSample}-bit" : "";
        var floatTag = formatTag == 3 ? " float" : "";
        return $"{sampleRate} Hz · {channels} ch{bitLabel}{floatTag}";
    }

    public static IReadOnlyList<AudioEndpointInfo> ListActiveEndpoints()
    {
        if (!OperatingSystem.IsWindows()) return [];
        var results = new List<AudioEndpointInfo>();
        IntPtr enumeratorPtr = IntPtr.Zero;
        try
        {
            var clsid = ClsidMMDeviceEnumerator;
            var iid = IidIMMDeviceEnumerator;
            var hr = CoCreateInstance(ref clsid, IntPtr.Zero, ClsctxAll, ref iid, out enumeratorPtr);
            if (hr != 0 || enumeratorPtr == IntPtr.Zero) return results;

            EnumerateFlow(enumeratorPtr, ERender, "Playback", results);
            EnumerateFlow(enumeratorPtr, ECapture, "Capture", results);
        }
        catch (Exception ex) when (ex is COMException or SEHException or InvalidCastException)
        {
            return results;
        }
        finally
        {
            if (enumeratorPtr != IntPtr.Zero) Marshal.Release(enumeratorPtr);
        }
        return results;
    }

    public static IReadOnlyList<Fact> ToFacts()
    {
        var endpoints = ListActiveEndpoints();
        if (endpoints.Count == 0)
            return [new("Core Audio (WASAPI) endpoints", "Unavailable or no active audio endpoints exposed", "MMDeviceEnumerator", "Unavailable", "Unavailable")];

        var usbCount = endpoints.Count(ep => ep.IsUsb);
        var facts = new List<Fact>
        {
            new("Core Audio privacy boundary", "Enumerated via read-only IMMDeviceEnumerator / IPropertyStore. No microphone or audio stream was opened.", "Windows Core Audio (WASAPI)", "Guidance", "Available"),
            new("USB audio endpoints", $"{usbCount} active USB audio device(s) detected across {endpoints.Count} endpoint(s)", "WASAPI MMDeviceEnumerator", "Calculated", "Available")
        };
        foreach (var ep in endpoints.Take(40))
        {
            var def = ep.IsDefault ? " · Default" : "";
            var usb = ep.IsUsb ? " · USB" : "";
            var fmt = ep.FormatSummary != "Unavailable" ? $" · {ep.FormatSummary}" : "";
            facts.Add(new($"Audio endpoint ({ep.Flow}) · {ep.FriendlyName}", $"Active{def}{usb}{fmt}", "WASAPI MMDeviceEnumerator", "Direct", "Available"));
        }
        return facts;
    }

    private static void EnumerateFlow(IntPtr enumeratorPtr, int flow, string label, List<AudioEndpointInfo> results)
    {
        var enumVtbl = Marshal.ReadIntPtr(enumeratorPtr);
        var enumEndpoints = Marshal.GetDelegateForFunctionPointer<EnumAudioEndpointsDelegate>(
            Marshal.ReadIntPtr(enumVtbl, 3 * IntPtr.Size));
        var getDefault = Marshal.GetDelegateForFunctionPointer<GetDefaultAudioEndpointDelegate>(
            Marshal.ReadIntPtr(enumVtbl, 4 * IntPtr.Size));

        string? defaultId = null;
        if (getDefault(enumeratorPtr, flow, EConsole, out var defDevicePtr) == 0 && defDevicePtr != IntPtr.Zero)
        {
            try { defaultId = ReadDeviceId(defDevicePtr); }
            finally { Marshal.Release(defDevicePtr); }
        }

        if (enumEndpoints(enumeratorPtr, flow, DeviceStateActive, out var collectionPtr) != 0 || collectionPtr == IntPtr.Zero)
            return;

        try
        {
            var colVtbl = Marshal.ReadIntPtr(collectionPtr);
            var getCount = Marshal.GetDelegateForFunctionPointer<GetCountDelegate>(
                Marshal.ReadIntPtr(colVtbl, 3 * IntPtr.Size));
            var getItem = Marshal.GetDelegateForFunctionPointer<ItemDelegate>(
                Marshal.ReadIntPtr(colVtbl, 4 * IntPtr.Size));

            if (getCount(collectionPtr, out var count) != 0) return;
            for (uint i = 0; i < Math.Min(count, 64); i++)
            {
                if (getItem(collectionPtr, i, out var devPtr) != 0 || devPtr == IntPtr.Zero) continue;
                try
                {
                    var id = ReadDeviceId(devPtr) ?? $"device-{i}";
                    var (name, formatSummary, isUsb) = ReadDeviceProperties(devPtr, id);
                    results.Add(new AudioEndpointInfo(label, id, name, string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase), formatSummary, isUsb));
                }
                finally { Marshal.Release(devPtr); }
            }
        }
        finally
        {
            Marshal.Release(collectionPtr);
        }
    }

    private static string? ReadDeviceId(IntPtr devPtr)
    {
        var vtbl = Marshal.ReadIntPtr(devPtr);
        var getId = Marshal.GetDelegateForFunctionPointer<GetIdDelegate>(Marshal.ReadIntPtr(vtbl, 5 * IntPtr.Size));
        if (getId(devPtr, out var strPtr) != 0 || strPtr == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUni(strPtr); }
        finally { Marshal.FreeCoTaskMem(strPtr); }
    }

    private static (string Name, string FormatSummary, bool IsUsb) ReadDeviceProperties(IntPtr devPtr, string fallbackId)
    {
        var vtbl = Marshal.ReadIntPtr(devPtr);
        var openStore = Marshal.GetDelegateForFunctionPointer<OpenPropertyStoreDelegate>(Marshal.ReadIntPtr(vtbl, 4 * IntPtr.Size));
        if (openStore(devPtr, StgmRead, out var storePtr) != 0 || storePtr == IntPtr.Zero)
            return (fallbackId, "Unavailable", fallbackId.Contains("USB", StringComparison.OrdinalIgnoreCase));

        try
        {
            var sVtbl = Marshal.ReadIntPtr(storePtr);
            var getValue = Marshal.GetDelegateForFunctionPointer<GetValueDelegate>(Marshal.ReadIntPtr(sVtbl, 5 * IntPtr.Size));

            var name = ReadStringProperty(storePtr, getValue, PkeyDeviceFriendlyName) ?? fallbackId;
            var enumerator = ReadStringProperty(storePtr, getValue, PkeyDeviceEnumeratorName) ?? "";
            var isUsb = enumerator.Contains("USB", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("USB", StringComparison.OrdinalIgnoreCase) ||
                        fallbackId.Contains("USB", StringComparison.OrdinalIgnoreCase);

            string formatSummary = "Unavailable";
            try
            {
                var fmtKey = PkeyAudioEngineDeviceFormat;
                if (getValue(storePtr, ref fmtKey, out var pv) == 0)
                {
                    try
                    {
                        if (pv.vt == VtBlob && pv.blobSize >= 16 && pv.blobSize <= 4096 && pv.blobPtr != IntPtr.Zero)
                        {
                            var buffer = new byte[pv.blobSize];
                            Marshal.Copy(pv.blobPtr, buffer, 0, (int)pv.blobSize);
                            formatSummary = ParseWaveFormatEx(buffer);
                        }
                    }
                    finally { PropVariantClear(ref pv); }
                }
            }
            catch (Exception ex) when (ex is COMException or SEHException or AccessViolationException)
            {
                formatSummary = "Unavailable";
            }

            return (name, formatSummary, isUsb);
        }
        finally
        {
            Marshal.Release(storePtr);
        }
    }

    private static string? ReadStringProperty(IntPtr storePtr, GetValueDelegate getValue, PropertyKey key)
    {
        try
        {
            var k = key;
            if (getValue(storePtr, ref k, out var pv) != 0) return null;
            try
            {
                return pv.vt == VtLpwstr && pv.lpwstrVal != IntPtr.Zero ? Marshal.PtrToStringUni(pv.lpwstrVal) : null;
            }
            finally { PropVariantClear(ref pv); }
        }
        catch (Exception ex) when (ex is COMException or SEHException) { return null; }
    }

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, out IntPtr ppv);

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int PropVariantClear(ref PropVariant pvar);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAudioEndpointsDelegate(IntPtr self, int dataFlow, uint dwStateMask, out IntPtr ppDevices);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDefaultAudioEndpointDelegate(IntPtr self, int dataFlow, int role, out IntPtr ppEndpoint);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetCountDelegate(IntPtr self, out uint pcDevices);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ItemDelegate(IntPtr self, uint nDevice, out IntPtr ppDevice);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int OpenPropertyStoreDelegate(IntPtr self, uint stgmAccess, out IntPtr ppProperties);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetIdDelegate(IntPtr self, out IntPtr ppstrId);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetValueDelegate(IntPtr self, ref PropertyKey key, out PropVariant pv);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey(Guid fmtid, uint pid)
    {
        public Guid fmtid = fmtid;
        public uint pid = pid;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr lpwstrVal;
        [FieldOffset(8)] public uint blobSize;
        [FieldOffset(16)] public IntPtr blobPtr;
    }
}
