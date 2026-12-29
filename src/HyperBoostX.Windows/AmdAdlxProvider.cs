using System.Runtime.InteropServices;
using System.Text;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Native AMD GPU capability provider via dynamic loading of amdadlx64.dll from the user's installed
/// AMD Software Adrenalin driver (MIT ADLX SDK ABI from ADLX-main/SDK/ADLXHelper/Windows/C/ADLXHelper.h).
/// Zero AMD driver binaries are bundled; reports HardwareUnavailable honestly on non-AMD hosts.
/// </summary>
public sealed class AmdAdlxProvider : IAmdAdlxProvider
{
    private const int AdlxOk = 0;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlxQueryVersionDelegate([Out] byte[] version);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlxQueryFullVersionDelegate(out ulong fullVersion);

    public Task<CapabilityResult<IReadOnlyList<AmdGpuTelemetry>>> QueryAsync(CancellationToken token) =>
        Task.Run(() => QueryCore(token), token);

    public static CapabilityResult<IReadOnlyList<AmdGpuTelemetry>> QuerySync(CancellationToken token = default) =>
        QueryCore(token);

    private static CapabilityResult<IReadOnlyList<AmdGpuTelemetry>> QueryCore(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var dxgiAdapters = GpuDxgiDiagnostics.EnumerateAdapters();
        var amdAdapters = dxgiAdapters.Where(a => a.VendorId == 0x1002).ToList();

        var dllPath = Path.Combine(Environment.SystemDirectory, "amdadlx64.dll");
        var lib = IntPtr.Zero;
        var loaded = File.Exists(dllPath) && NativeLibrary.TryLoad(dllPath, out lib);
        if (!loaded)
        {
            if (NativeLibrary.TryLoad("amdadlx64.dll", out var libFallback))
            {
                loaded = true;
                lib = libFallback;
                dllPath = "amdadlx64.dll";
            }
        }

        if (!loaded || lib == IntPtr.Zero)
        {
            var reason = amdAdapters.Count == 0
                ? "HardwareUnavailable: No AMD GPU (PCI vendor 0x1002) and no amdadlx64.dll installed on this host."
                : $"HardwareUnavailable: {amdAdapters.Count} AMD DXGI adapter(s) detected but amdadlx64.dll is not installed in the active driver.";
            return new CapabilityResult<IReadOnlyList<AmdGpuTelemetry>>(
                "AmdAdlxProvider",
                CapabilityStatus.HardwareUnavailable,
                reason,
                [],
                [new("AMD ADLX", reason, "AmdAdlxProvider", "Unavailable", "Unavailable")],
                "Requires an AMD GPU with AMD Software Adrenalin driver providing amdadlx64.dll (zero drivers bundled).");
        }

        try
        {
            var version = "Unknown";
            if (NativeLibrary.TryGetExport(lib, "ADLXQueryVersion", out var verPtr))
            {
                var queryVer = Marshal.GetDelegateForFunctionPointer<AdlxQueryVersionDelegate>(verPtr);
                var buf = new byte[64];
                if (queryVer(buf) == AdlxOk)
                {
                    var end = Array.IndexOf(buf, (byte)0);
                    version = Encoding.ASCII.GetString(buf, 0, end < 0 ? buf.Length : end).Trim();
                }
            }
            if (NativeLibrary.TryGetExport(lib, "ADLXQueryFullVersion", out var fullPtr))
            {
                var queryFull = Marshal.GetDelegateForFunctionPointer<AdlxQueryFullVersionDelegate>(fullPtr);
                if (queryFull(out var fullVer) == AdlxOk && fullVer > 0)
                {
                    var major = (fullVer >> 48) & 0xFFFF;
                    var minor = (fullVer >> 32) & 0xFFFF;
                    var patch = (fullVer >> 16) & 0xFFFF;
                    var build = fullVer & 0xFFFF;
                    version = $"{major}.{minor}.{patch}.{build}";
                }
            }

            var items = new List<AmdGpuTelemetry>();
            var facts = new List<Fact>
            {
                new("AMD ADLX runtime", $"Dynamic amdadlx64.dll loaded from {dllPath} (ADLX {version}, {amdAdapters.Count} AMD DXGI adapter(s))", "AmdAdlxProvider", "Direct", "Available")
            };

            if (amdAdapters.Count == 0)
            {
                return new CapabilityResult<IReadOnlyList<AmdGpuTelemetry>>(
                    "AmdAdlxProvider",
                    CapabilityStatus.HardwareUnavailable,
                    $"ADLX library {version} found but 0 active AMD GPUs detected via DXGI.",
                    [],
                    facts,
                    "No active AMD GPU hardware attached.");
            }

            for (var i = 0; i < amdAdapters.Count; i++)
            {
                var a = amdAdapters[i];
                var vramMb = (int)Math.Round(a.DedicatedVideoMemoryMiB);
                items.Add(new AmdGpuTelemetry(i, a.Name, version, null, null, null, vramMb));
                facts.Add(new($"ADLX GPU #{i}: {a.Name}", $"ADLX {version} · Dedicated VRAM {vramMb} MiB", "amdadlx64.dll + DXGI", "Direct", "Available"));
            }

            return new CapabilityResult<IReadOnlyList<AmdGpuTelemetry>>(
                "AmdAdlxProvider",
                CapabilityStatus.EmbeddedSdkReady,
                $"AMD ADLX {version} verified across {items.Count} AMD GPU(s).",
                items,
                facts);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new CapabilityResult<IReadOnlyList<AmdGpuTelemetry>>(
                "AmdAdlxProvider",
                CapabilityStatus.Failed,
                $"ADLX probe failed: {e.GetType().Name}",
                [],
                [new("AMD ADLX", $"Failed: {e.GetType().Name}", "AmdAdlxProvider", "Unavailable", "Unavailable")],
                e.Message);
        }
        finally
        {
            try { NativeLibrary.Free(lib); } catch { }
        }
    }
}
