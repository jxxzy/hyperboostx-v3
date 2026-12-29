using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Native NVIDIA GPU telemetry via dynamic loading of nvml.dll from the user's installed NVIDIA driver.
/// Zero NVIDIA driver binaries are bundled. ABI verified against gpu-monitoring-tools (nvml.h).
/// </summary>
public sealed class NvidiaNvmlProvider : INvidiaNvmlProvider
{
    private const int NvmlSuccess = 0;
    private const uint NvmlTemperatureGpu = 0;
    private const uint NvmlClockGraphics = 0;
    private const uint NvmlClockMem = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMemory
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlInitV2Delegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlShutdownDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlSystemGetDriverVersionDelegate([Out] byte[] version, uint length);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetCountV2Delegate(out uint deviceCount);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetHandleByIndexV2Delegate(uint index, out IntPtr device);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetNameDelegate(IntPtr device, [Out] byte[] name, uint length);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetTemperatureDelegate(IntPtr device, uint sensorType, out uint temp);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetUtilizationRatesDelegate(IntPtr device, out NvmlUtilization utilization);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetMemoryInfoDelegate(IntPtr device, out NvmlMemory memory);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetClockInfoDelegate(IntPtr device, uint clockType, out uint clock);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetPowerUsageDelegate(IntPtr device, out uint powerMw);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetFanSpeedDelegate(IntPtr device, out uint speedPercent);

    public Task<CapabilityResult<IReadOnlyList<NvidiaGpuTelemetry>>> QueryAsync(CancellationToken token) =>
        Task.Run(() => QueryCore(token), token);

    public static CapabilityResult<IReadOnlyList<NvidiaGpuTelemetry>> QuerySync(CancellationToken token = default) =>
        QueryCore(token);

    private static CapabilityResult<IReadOnlyList<NvidiaGpuTelemetry>> QueryCore(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var loadedPath = TryLoadNvml(out var lib);
        if (lib == IntPtr.Zero)
        {
            return new CapabilityResult<IReadOnlyList<NvidiaGpuTelemetry>>(
                "NvidiaNvmlProvider",
                CapabilityStatus.HardwareUnavailable,
                "NVIDIA NVML runtime (nvml.dll) is not installed on this host.",
                [],
                [new("NVIDIA NVML", "HardwareUnavailable: nvml.dll not found in installed driver paths (zero driver binaries bundled).", "NvidiaNvmlProvider", "Unavailable", "Unavailable")],
                "Requires an NVIDIA GPU with installed NVIDIA display driver.");
        }

        var initialized = false;
        NvmlShutdownDelegate? shutdown = null;
        try
        {
            var init = GetExport<NvmlInitV2Delegate>(lib, "nvmlInit_v2");
            shutdown = GetExport<NvmlShutdownDelegate>(lib, "nvmlShutdown");
            var getCount = GetExport<NvmlDeviceGetCountV2Delegate>(lib, "nvmlDeviceGetCount_v2");
            var getHandle = GetExport<NvmlDeviceGetHandleByIndexV2Delegate>(lib, "nvmlDeviceGetHandleByIndex_v2");
            var getName = GetExport<NvmlDeviceGetNameDelegate>(lib, "nvmlDeviceGetName");
            var getDriver = GetExport<NvmlSystemGetDriverVersionDelegate>(lib, "nvmlSystemGetDriverVersion");
            var getTemp = GetExport<NvmlDeviceGetTemperatureDelegate>(lib, "nvmlDeviceGetTemperature");
            var getUtil = GetExport<NvmlDeviceGetUtilizationRatesDelegate>(lib, "nvmlDeviceGetUtilizationRates");
            var getMem = GetExport<NvmlDeviceGetMemoryInfoDelegate>(lib, "nvmlDeviceGetMemoryInfo");
            var getClock = GetExport<NvmlDeviceGetClockInfoDelegate>(lib, "nvmlDeviceGetClockInfo");
            var getPower = GetExport<NvmlDeviceGetPowerUsageDelegate>(lib, "nvmlDeviceGetPowerUsage");
            var getFan = GetExport<NvmlDeviceGetFanSpeedDelegate>(lib, "nvmlDeviceGetFanSpeed");

            if (init is null || shutdown is null || getCount is null || getHandle is null || getName is null)
            {
                return new CapabilityResult<IReadOnlyList<NvidiaGpuTelemetry>>(
                    "NvidiaNvmlProvider",
                    CapabilityStatus.Failed,
                    "Loaded nvml.dll did not expose required NVML v2 entry points.",
                    [],
                    [new("NVIDIA NVML", "Required NVML v2 exports missing from " + loadedPath, "NvidiaNvmlProvider", "Unavailable", "Unavailable")],
                    "Incompatible NVML library exports.");
            }

            var rc = init();
            if (rc != NvmlSuccess)
            {
                return new CapabilityResult<IReadOnlyList<NvidiaGpuTelemetry>>(
                    "NvidiaNvmlProvider",
                    CapabilityStatus.HardwareUnavailable,
                    $"nvmlInit_v2 returned code {rc} (no active NVIDIA driver/GPU available).",
                    [],
                    [new("NVIDIA NVML", $"nvmlInit_v2 failed with code {rc}", "NvidiaNvmlProvider", "Unavailable", "Unavailable")],
                    "No active NVIDIA GPU detected by driver.");
            }
            initialized = true;

            var driverBuf = new byte[80];
            var driverVersion = getDriver is not null && getDriver(driverBuf, (uint)driverBuf.Length) == NvmlSuccess
                ? ReadNullTerminatedAscii(driverBuf)
                : "Unknown";

            if (getCount(out var count) != NvmlSuccess || count == 0)
            {
                return new CapabilityResult<IReadOnlyList<NvidiaGpuTelemetry>>(
                    "NvidiaNvmlProvider",
                    CapabilityStatus.HardwareUnavailable,
                    "NVML initialized but reported 0 NVIDIA GPUs.",
                    [],
                    [new("NVIDIA NVML", "0 NVIDIA GPUs detected", "NvidiaNvmlProvider", "Direct", "Unavailable")],
                    "No NVIDIA GPU present.");
            }

            var gpus = new List<NvidiaGpuTelemetry>((int)Math.Min(count, 16));
            var facts = new List<Fact>
            {
                new("NVIDIA NVML runtime", $"Dynamic nvml.dll loaded from {loadedPath} (driver {driverVersion}, {count} GPU(s))", "NvidiaNvmlProvider", "Direct", "Available")
            };

            for (uint i = 0; i < count && i < 16; i++)
            {
                token.ThrowIfCancellationRequested();
                if (getHandle(i, out var handle) != NvmlSuccess || handle == IntPtr.Zero) continue;

                var nameBuf = new byte[96];
                var name = getName(handle, nameBuf, (uint)nameBuf.Length) == NvmlSuccess
                    ? ReadNullTerminatedAscii(nameBuf)
                    : $"NVIDIA GPU #{i}";

                uint? temp = getTemp is not null && getTemp(handle, NvmlTemperatureGpu, out var tVal) == NvmlSuccess ? tVal : null;
                uint? gpuUtil = null, memUtil = null;
                if (getUtil is not null && getUtil(handle, out var uVal) == NvmlSuccess)
                {
                    gpuUtil = uVal.Gpu;
                    memUtil = uVal.Memory;
                }
                ulong? memUsed = null, memTotal = null;
                if (getMem is not null && getMem(handle, out var mVal) == NvmlSuccess)
                {
                    memUsed = mVal.Used;
                    memTotal = mVal.Total;
                }
                uint? gfxClock = getClock is not null && getClock(handle, NvmlClockGraphics, out var gc) == NvmlSuccess ? gc : null;
                uint? memClock = getClock is not null && getClock(handle, NvmlClockMem, out var mc) == NvmlSuccess ? mc : null;
                uint? powerMw = getPower is not null && getPower(handle, out var pw) == NvmlSuccess ? pw : null;
                uint? fanPct = getFan is not null && getFan(handle, out var fn) == NvmlSuccess ? fn : null;

                var gpu = new NvidiaGpuTelemetry((int)i, name, driverVersion, temp, gpuUtil, memUtil, memUsed, memTotal, gfxClock, memClock, powerMw, fanPct);
                gpus.Add(gpu);

                var parts = new List<string>();
                if (temp.HasValue) parts.Add(string.Create(CultureInfo.InvariantCulture, $"Temp {temp.Value} C"));
                if (gpuUtil.HasValue) parts.Add(string.Create(CultureInfo.InvariantCulture, $"GPU {gpuUtil.Value}%"));
                if (memUsed.HasValue && memTotal.HasValue)
                    parts.Add(string.Create(CultureInfo.InvariantCulture, $"VRAM {memUsed.Value / 1048576d:F0}/{memTotal.Value / 1048576d:F0} MiB"));
                if (gfxClock.HasValue) parts.Add(string.Create(CultureInfo.InvariantCulture, $"Core {gfxClock.Value} MHz"));
                if (memClock.HasValue) parts.Add(string.Create(CultureInfo.InvariantCulture, $"Mem {memClock.Value} MHz"));
                if (powerMw.HasValue) parts.Add(string.Create(CultureInfo.InvariantCulture, $"Power {powerMw.Value / 1000d:F1} W"));
                if (fanPct.HasValue) parts.Add(string.Create(CultureInfo.InvariantCulture, $"Fan {fanPct.Value}%"));

                facts.Add(new($"NVML GPU #{i}: {name}", parts.Count > 0 ? string.Join(" · ", parts) : "Telemetry counters unavailable", "nvml.dll (dynamic)", "Measured", "Available"));
            }

            return new CapabilityResult<IReadOnlyList<NvidiaGpuTelemetry>>(
                "NvidiaNvmlProvider",
                CapabilityStatus.EmbeddedSdkReady,
                $"Queried {gpus.Count} NVIDIA GPU(s) directly via installed nvml.dll (driver {driverVersion}).",
                gpus,
                facts);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new CapabilityResult<IReadOnlyList<NvidiaGpuTelemetry>>(
                "NvidiaNvmlProvider",
                CapabilityStatus.Failed,
                $"NVML query failed: {e.GetType().Name}",
                [],
                [new("NVIDIA NVML", $"Failed: {e.GetType().Name}", "NvidiaNvmlProvider", "Unavailable", "Unavailable")],
                e.Message);
        }
        finally
        {
            if (initialized && shutdown is not null)
            {
                try { shutdown(); } catch { }
            }
            if (lib != IntPtr.Zero)
            {
                try { NativeLibrary.Free(lib); } catch { }
            }
        }
    }

    private static string TryLoadNvml(out IntPtr handle)
    {
        handle = IntPtr.Zero;
        var candidates = new[]
        {
            Path.Combine(Environment.SystemDirectory, "nvml.dll"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll"),
            "nvml.dll"
        };
        foreach (var path in candidates)
        {
            if (path.Contains('\\') && !File.Exists(path)) continue;
            if (NativeLibrary.TryLoad(path, out handle)) return path;
        }
        return "";
    }

    private static TDelegate? GetExport<TDelegate>(IntPtr lib, string name) where TDelegate : Delegate =>
        NativeLibrary.TryGetExport(lib, name, out var ptr) ? Marshal.GetDelegateForFunctionPointer<TDelegate>(ptr) : null;

    private static string ReadNullTerminatedAscii(byte[] buffer)
    {
        var len = Array.IndexOf(buffer, (byte)0);
        if (len < 0) len = buffer.Length;
        return Encoding.ASCII.GetString(buffer, 0, len).Trim();
    }
}
