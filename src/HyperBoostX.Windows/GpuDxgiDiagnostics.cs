using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record GpuDxgiAdapterInfo(
    string Name,
    uint VendorId,
    uint DeviceId,
    double DedicatedVideoMemoryMiB,
    double SharedSystemMemoryMiB,
    bool IsSoftware,
    double? ProcessLocalBudgetMiB,
    double? ProcessLocalCurrentUsageMiB,
    double? ProcessLocalAvailableReservationMiB,
    string Source,
    string Availability,
    string Note);

/// <summary>
/// Read-only DXGI 1.4 adapter enumeration and per-process video memory budget inspection.
/// Explicitly separates IDXGIAdapter3::QueryVideoMemoryInfo (per-process budget) from total system VRAM.
/// Works across NVIDIA, AMD, and Intel adapters without third-party packages.
/// </summary>
public static class GpuDxgiDiagnostics
{
    private static readonly Guid IidDxgiFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
    private static readonly Guid IidDxgiAdapter3 = new("645967a4-1392-4310-a798-8053ce3e93fd");
    private const uint DxgiAdapterFlagSoftware = 2;
    private const int DxgiErrorNotFound = unchecked((int)0x887A0002);
    private const int DxgiMemorySegmentGroupLocal = 0;

    public static IReadOnlyList<GpuDxgiAdapterInfo> EnumerateAdapters()
    {
        if (!OperatingSystem.IsWindows()) return [];
        var results = new List<GpuDxgiAdapterInfo>();
        IntPtr factoryPtr = IntPtr.Zero;
        try
        {
            var iid = IidDxgiFactory1;
            var hr = CreateDXGIFactory1(ref iid, out factoryPtr);
            if (hr != 0 || factoryPtr == IntPtr.Zero) return results;

            var factoryVtbl = Marshal.ReadIntPtr(factoryPtr);
            // IDXGIFactory1::EnumAdapters1 is vtable slot 12
            var enumAdapters1 = Marshal.GetDelegateForFunctionPointer<EnumAdapters1Delegate>(
                Marshal.ReadIntPtr(factoryVtbl, 12 * IntPtr.Size));

            for (uint index = 0; index < 16; index++)
            {
                var enumHr = enumAdapters1(factoryPtr, index, out var adapter1Ptr);
                if (enumHr == DxgiErrorNotFound) break;
                if (enumHr != 0 || adapter1Ptr == IntPtr.Zero) continue;

                try
                {
                    var adapterVtbl = Marshal.ReadIntPtr(adapter1Ptr);
                    // IDXGIAdapter1::GetDesc1 is vtable slot 10
                    var getDesc1 = Marshal.GetDelegateForFunctionPointer<GetDesc1Delegate>(
                        Marshal.ReadIntPtr(adapterVtbl, 10 * IntPtr.Size));
                    if (getDesc1(adapter1Ptr, out var desc) != 0) continue;

                    var isSoftware = (desc.Flags & DxgiAdapterFlagSoftware) != 0;
                    var dedMiB = desc.DedicatedVideoMemory / 1048576d;
                    var sharedMiB = desc.SharedSystemMemory / 1048576d;

                    double? budgetMiB = null;
                    double? usedMiB = null;
                    double? availResMiB = null;
                    var availability = "Unavailable";
                    var note = "IDXGIAdapter3::QueryVideoMemoryInfo not supported by adapter driver.";

                    var adapter3Iid = IidDxgiAdapter3;
                    var qiHr = Marshal.QueryInterface(adapter1Ptr, in adapter3Iid, out var adapter3Ptr);
                    if (qiHr == 0 && adapter3Ptr != IntPtr.Zero)
                    {
                        try
                        {
                            var a3Vtbl = Marshal.ReadIntPtr(adapter3Ptr);
                            // IDXGIAdapter3::QueryVideoMemoryInfo is vtable slot 14
                            var queryMem = Marshal.GetDelegateForFunctionPointer<QueryVideoMemoryInfoDelegate>(
                                Marshal.ReadIntPtr(a3Vtbl, 14 * IntPtr.Size));
                            if (queryMem(adapter3Ptr, 0, DxgiMemorySegmentGroupLocal, out var memInfo) == 0)
                            {
                                budgetMiB = memInfo.Budget / 1048576d;
                                usedMiB = memInfo.CurrentUsage / 1048576d;
                                availResMiB = memInfo.AvailableForReservation / 1048576d;
                                availability = "Available";
                                note = "DXGI budget/usage reflects this process's local memory segment budget, NOT total system VRAM usage.";
                            }
                        }
                        finally
                        {
                            Marshal.Release(adapter3Ptr);
                        }
                    }

                    results.Add(new GpuDxgiAdapterInfo(
                        desc.Description?.Trim() ?? $"Adapter {index}",
                        desc.VendorId,
                        desc.DeviceId,
                        dedMiB,
                        sharedMiB,
                        isSoftware,
                        budgetMiB,
                        usedMiB,
                        availResMiB,
                        "DXGI 1.4 (IDXGIFactory1 / IDXGIAdapter3)",
                        availability,
                        note));
                }
                finally
                {
                    Marshal.Release(adapter1Ptr);
                }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException or COMException)
        {
            return results;
        }
        finally
        {
            if (factoryPtr != IntPtr.Zero) Marshal.Release(factoryPtr);
        }
        return results;
    }

    public static IReadOnlyList<Fact> ToFacts()
    {
        var adapters = EnumerateAdapters();
        if (adapters.Count == 0)
            return [new("DXGI adapters", "Unavailable (DXGI factory returned no adapters)", "DXGI 1.4", "Unavailable", "Unavailable")];

        var facts = new List<Fact>();
        foreach (var a in adapters)
        {
            var kind = a.IsSoftware ? "Software" : "Hardware";
            facts.Add(new($"DXGI adapter · {a.Name}",
                $"{kind} · VEN_{a.VendorId:X4}&DEV_{a.DeviceId:X4} · Dedicated {a.DedicatedVideoMemoryMiB:F0} MiB · Shared {a.SharedSystemMemoryMiB:F0} MiB",
                a.Source, "Direct", "Available"));
            if (a.ProcessLocalBudgetMiB is {} b && a.ProcessLocalCurrentUsageMiB is {} u)
            {
                facts.Add(new($"{a.Name} · DXGI process budget (NOT total VRAM)",
                    $"Budget {b:F0} MiB · Current process usage {u:F1} MiB · Available for reservation {a.ProcessLocalAvailableReservationMiB ?? 0:F0} MiB",
                    "IDXGIAdapter3::QueryVideoMemoryInfo (per-process)", "Measured", "Available"));
            }
            else
            {
                facts.Add(new($"{a.Name} · DXGI process budget", a.Note, a.Source, "Unavailable", "Unavailable"));
            }
        }
        return facts;
    }

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapters1Delegate(IntPtr self, uint adapter, out IntPtr ppAdapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDesc1Delegate(IntPtr self, out DxgiAdapterDesc1 pDesc);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QueryVideoMemoryInfoDelegate(IntPtr self, uint nodeIndex, int memorySegmentGroup, out DxgiQueryVideoMemoryInfo pVideoMemoryInfo);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DxgiAdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public long AdapterLuid;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DxgiQueryVideoMemoryInfo
    {
        public ulong Budget;
        public ulong CurrentUsage;
        public ulong AvailableForReservation;
        public ulong CurrentReservation;
    }
}
