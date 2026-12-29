using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record AudioEndpointInfo(string Flow, string Id, string FriendlyName, bool IsDefault);

/// <summary>
/// Read-only Windows Core Audio (WASAPI) endpoint enumeration using MMDeviceEnumerator.
/// Strictly reads endpoint metadata via IPropertyStore(STGM_READ); NEVER opens capture/microphone streams.
/// </summary>
public static class AudioEndpointDiagnostics
{
    private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IidIMMDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    private static readonly PropertyKey PkeyDeviceFriendlyName = new(new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);
    private const uint ClsctxAll = 0x17;
    private const int ERender = 0;
    private const int ECapture = 1;
    private const int EConsole = 0;
    private const uint DeviceStateActive = 0x00000001;
    private const uint StgmRead = 0x00000000;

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

        var facts = new List<Fact>
        {
            new("Core Audio privacy boundary", "Enumerated via read-only IMMDeviceEnumerator / IPropertyStore. No microphone or audio stream was opened.", "Windows Core Audio (WASAPI)", "Guidance", "Available")
        };
        foreach (var ep in endpoints.Take(40))
        {
            var def = ep.IsDefault ? " · Default" : "";
            facts.Add(new($"Audio endpoint ({ep.Flow}) · {ep.FriendlyName}", $"Active{def}", "WASAPI MMDeviceEnumerator", "Direct", "Available"));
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
                    var name = ReadFriendlyName(devPtr) ?? id;
                    results.Add(new AudioEndpointInfo(label, id, name, string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase)));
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

    private static string? ReadFriendlyName(IntPtr devPtr)
    {
        var vtbl = Marshal.ReadIntPtr(devPtr);
        var openStore = Marshal.GetDelegateForFunctionPointer<OpenPropertyStoreDelegate>(Marshal.ReadIntPtr(vtbl, 4 * IntPtr.Size));
        if (openStore(devPtr, StgmRead, out var storePtr) != 0 || storePtr == IntPtr.Zero) return null;
        try
        {
            var sVtbl = Marshal.ReadIntPtr(storePtr);
            var getValue = Marshal.GetDelegateForFunctionPointer<GetValueDelegate>(Marshal.ReadIntPtr(sVtbl, 5 * IntPtr.Size));
            var key = PkeyDeviceFriendlyName;
            if (getValue(storePtr, ref key, out var pv) != 0) return null;
            try
            {
                // VT_LPWSTR == 31
                return pv.vt == 31 && pv.ptrVal != IntPtr.Zero ? Marshal.PtrToStringUni(pv.ptrVal) : null;
            }
            finally
            {
                PropVariantClear(ref pv);
            }
        }
        finally
        {
            Marshal.Release(storePtr);
        }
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
        [FieldOffset(8)] public IntPtr ptrVal;
    }
}
