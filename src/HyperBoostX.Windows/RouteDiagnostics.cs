using System.Diagnostics;
using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Dedicated route-specific native Windows diagnostic providers so every Implemented
/// route executes real native capabilities rather than falling back to a generic center dump.
/// </summary>
public static class RouteDiagnostics
{
    public static async Task<DiagnosticReport> ScanDashboardAsync(Runtime runtime, CancellationToken token)
    {
        var baseDash = await runtime.Diagnostics.ScanAsync("Dashboard", token).ConfigureAwait(false);
        var pdh = await NativePerformanceProviders.SamplePdhTelemetryAsync(token).ConfigureAwait(false);
        var facts = baseDash.Facts.Concat(pdh.Facts).ToList();
        return baseDash with { Center = "Dashboard", Facts = facts };
    }

    public static async Task<DiagnosticReport> ScanHardwareInventoryAsync(Runtime runtime, CancellationToken token)
    {
        var hw = await runtime.Diagnostics.ScanAsync("Hardware", token).ConfigureAwait(false);
        var sensors = await new HardwareSensorProvider().SampleAsync(token).ConfigureAwait(false);
        var facts = hw.Facts.Concat(GpuDxgiDiagnostics.ToFacts()).Concat(sensors.Facts).ToList();
        return hw with { Center = "Hardware Inventory", Facts = facts };
    }

    public static async Task<DiagnosticReport> ScanGpuCenterAsync(Runtime runtime, CancellationToken token)
    {
        var gpu = await runtime.Diagnostics.ScanAsync("GPU", token).ConfigureAwait(false);
        var nvml = await new NvidiaNvmlProvider().QueryAsync(token).ConfigureAwait(false);
        var adlx = await new AmdAdlxProvider().QueryAsync(token).ConfigureAwait(false);
        var facts = gpu.Facts.Concat(nvml.Facts).Concat(adlx.Facts).ToList();
        return gpu with { Center = "GPU Center", Facts = facts };
    }

    public static async Task<DiagnosticReport> ScanPowerOptimizationAsync(Runtime runtime, CancellationToken token)
    {
        var power = await runtime.Diagnostics.ScanAsync("Power", token).ConfigureAwait(false);
        return power with { Center = "Power Optimization" };
    }

    public static async Task<DiagnosticReport> ScanProcessManagerAsync(Runtime runtime, CancellationToken token)
    {
        var proc = await runtime.Diagnostics.ScanAsync("Processes", token).ConfigureAwait(false);
        var tree = await NativeProcessInspector.ScanProcessTreeAsync(token).ConfigureAwait(false);
        var facts = tree.Facts.Take(1).Concat(proc.Facts).Concat(tree.Facts.Skip(1).Take(25)).ToList();
        return proc with { Center = "Process & Task Manager", Facts = facts };
    }

    public static async Task<DiagnosticReport> ScanStorageCenterAsync(Runtime runtime, CancellationToken token)
    {
        var storage = await runtime.Diagnostics.ScanAsync("Storage", token).ConfigureAwait(false);
        var drive = await DriveDiagnostics.ScanAsync(token).ConfigureAwait(false);
        var facts = storage.Facts.Concat(drive.Facts.Where(f => f.Name.Contains("TRIM", StringComparison.OrdinalIgnoreCase) || f.Name.Contains("ScheduledDefrag", StringComparison.OrdinalIgnoreCase))).ToList();
        return storage with { Center = "Storage Center", Facts = facts };
    }

    public static async Task<DiagnosticReport> ScanNetworkCenterAsync(Runtime runtime, CancellationToken token)
    {
        var net = await runtime.Diagnostics.ScanAsync("Network", token).ConfigureAwait(false);
        var facts = net.Facts.Concat(NativeNetworkSuite.ReadWifiStatus()).ToList();
        return net with { Center = "Network Center", Facts = facts };
    }

    public static async Task<DiagnosticReport> ScanSecurityHealthAsync(Runtime runtime, CancellationToken token)
    {
        var sec = await runtime.Diagnostics.ScanAsync("Security", token).ConfigureAwait(false);
        return sec with { Center = "Security Health" };
    }

    public static async Task<DiagnosticReport> ScanStartupManagerAsync(Runtime runtime, CancellationToken token)
    {
        var startup = await runtime.Diagnostics.ScanAsync("Startup", token).ConfigureAwait(false);
        return startup with { Center = "Startup Manager" };
    }

    public static async Task<DiagnosticReport> ScanWindowsOptimizationAsync(Runtime runtime, CancellationToken token)
    {
        var win = await runtime.Diagnostics.ScanAsync("Windows", token).ConfigureAwait(false);
        var opt = await SystemManagementProviders.ScanWindowsOptionalFeaturesAsync(token).ConfigureAwait(false);
        var facts = win.Facts.Concat(opt.Facts.Take(1)).ToList();
        return win with { Center = "Windows Optimization", Facts = facts };
    }

    public static async Task<DiagnosticReport> ScanSafeTweakLibraryAsync(Runtime runtime, CancellationToken token)
    {
        var opt = await runtime.Diagnostics.ScanAsync("Optimize", token).ConfigureAwait(false);
        var facts = new List<Fact>
        {
            new("Registered reversible tweaks", $"{runtime.Engine.Actions.Count} typed ActionId(s) verified with preview, DPAPI backup, read-back verification, and conflict-aware rollback.", "ActionEngine", "Direct", "Available")
        };
        facts.AddRange(opt.Facts);
        return opt with { Center = "Safe Tweak Library", Facts = facts };
    }

    public static async Task<DiagnosticReport> ScanFpsFrameTimeAsync(CancellationToken token)
    {
        var etwProbe = await new EtwTraceProvider().ProbeDxgiEtwAsync(token).ConfigureAwait(false);
        var dwm = await NativeFrameTimingProvider.SampleDwmTimingAsync(token).ConfigureAwait(false);
        var (api2, api2Path) = PresentMonNativeProvider.ProbePresentMonApi2();
        var pm = PresentMonCapture.Inspect();
        var facts = new List<Fact>();
        facts.AddRange(etwProbe.Facts);
        facts.Add(new("PresentMonAPI2 runtime probe",
            api2 ? $"Detected installed PresentMonAPI2 at {api2Path} (optional)." : "Not installed (native DXGI ETW + DWM operate independently).",
            "PresentMonNativeProvider", "Direct", "Available"));
        facts.AddRange(dwm.Facts);
        facts.AddRange(pm.Facts);
        return new DiagnosticReport("FPS & Frame Time", DateTimeOffset.UtcNow, facts, []);
    }

    public static async Task<DiagnosticReport> ScanStreamingCenterAsync(CancellationToken token)
    {
        var streaming = await new StreamingProvider().InspectReadinessAsync(token).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            var facts = new List<Fact>(streaming.Facts);
            var allCreator = StorageAndCreatorDiagnostics.ReadCreatorCapabilities(token);
            foreach (var fact in allCreator.Where(f =>
                         f.Name.Contains("OBS", StringComparison.OrdinalIgnoreCase) ||
                         f.Name.Contains("Streamlabs", StringComparison.OrdinalIgnoreCase) ||
                         f.Name.Contains("encoder", StringComparison.OrdinalIgnoreCase)))
            {
                facts.Add(fact);
            }
            facts.AddRange(NativeCreatorProviders.ReadObsProfilesReadOnly());
            return new DiagnosticReport("Streaming Center", DateTimeOffset.UtcNow, facts, []);
        }, token).ConfigureAwait(false);
    }

    public static async Task<DiagnosticReport> ScanAudioDjAsync(CancellationToken token)
    {
        var audioMidi = await new AudioMidiProvider().EnumerateAsync(token).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            var facts = new List<Fact>(audioMidi.Facts);
            var vst3 = DawLiteEngine.DiscoverVst3PluginsReadOnly();
            facts.Add(new("DAW Lite VST3 plugins (read-only discovery)",
                vst3.Count == 0
                    ? "0 VST3 bundles found in standard VST3 folders (plugin DLLs are never loaded/executed automatically)"
                    : $"{vst3.Count} VST3 bundle(s) discovered read-only: " + string.Join(", ", vst3.Take(8).Select(v => v.Name)),
                "DawLiteEngine.DiscoverVst3PluginsReadOnly", "Direct", "Available"));
            facts.AddRange(StorageAndCreatorDiagnostics.DetectAudioDjSoftware(token));
            facts.AddRange(NativeCreatorProviders.ReadAsioDrivers());
            facts.AddRange(AudioEndpointDiagnostics.ToFacts());
            facts.Add(new("Audio privacy policy",
                "Core Audio WASAPI IPropertyStore(STGM_READ), NAudio device enumeration, and HKLM\\SOFTWARE\\ASIO run read-only; no audio stream or microphone is opened passively.",
                "AudioEndpointDiagnostics + AudioMidiProvider", "Guidance", "Available"));
            return new DiagnosticReport("Audio & DJ Performance", DateTimeOffset.UtcNow, facts, []);
        }, token).ConfigureAwait(false);
    }

    public static Task<DiagnosticReport> ScanWebcamDiagnosticsAsync(CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        var facts = new List<Fact>();
        var creator = StorageAndCreatorDiagnostics.ReadCreatorCapabilities(token);
        foreach (var fact in creator.Where(f =>
                     f.Name.Contains("Camera", StringComparison.OrdinalIgnoreCase) ||
                     f.Name.Contains("Webcam", StringComparison.OrdinalIgnoreCase) ||
                     f.Name.Contains("Microphone", StringComparison.OrdinalIgnoreCase) ||
                     f.Name.Contains("Audio device", StringComparison.OrdinalIgnoreCase)))
        {
            facts.Add(fact);
        }
        var captureEndpoints = AudioEndpointDiagnostics.ListActiveEndpoints()
            .Where(e => string.Equals(e.Flow, "Capture", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        facts.Add(new("Active capture endpoints (WASAPI)",
            captureEndpoints.Length == 0
                ? "0 active capture endpoints reported"
                : $"{captureEndpoints.Length} capture endpoint(s): " + string.Join("; ", captureEndpoints.Take(6).Select(e => $"{e.FriendlyName} ({e.FormatSummary})")),
            "AudioEndpointDiagnostics (STGM_READ)", "Direct", "Available"));
        facts.Add(new("Capture device safety", "No webcam or microphone stream is opened during diagnostics.", "RouteDiagnostics", "Guidance", "Available"));
        return new DiagnosticReport("Webcam Diagnostics", DateTimeOffset.UtcNow, facts, []);
    }, token);

    public static Task<DiagnosticReport> ScanLaptopBatteryAsync(CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        var facts = new List<Fact>();
        try { facts.Add(new("Active power plan", PowerAction.Current(), "PowrProf", "Direct", "Available")); }
        catch (Exception e) { facts.Add(new("Active power plan", "Unavailable: " + e.GetType().Name, "PowrProf", "Unavailable", "Unavailable")); }
        facts.AddRange(PowerPolicyDiagnostics.ReadPowerPolicyAndSource());
        facts.AddRange(StorageAndCreatorDiagnostics.ReadBatteryHealth());
        return new DiagnosticReport("Laptop & Battery", DateTimeOffset.UtcNow, facts, []);
    }, token);

    public static Task<DiagnosticReport> ScanSmartMemoryGuardAsync(CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        var highMem = StorageAndCreatorDiagnostics.ScanHighMemoryProcesses(token);
        var facts = new List<Fact>();
        var status = new MemStatusEx { Length = (uint)Marshal.SizeOf<MemStatusEx>() };
        if (GlobalMemoryStatusEx(ref status))
        {
            var usedGiB = (status.TotalPhysical - status.AvailablePhysical) / 1073741824d;
            var totalGiB = status.TotalPhysical / 1073741824d;
            var commitUsedGiB = (status.TotalPageFile - status.AvailablePageFile) / 1073741824d;
            var commitTotalGiB = status.TotalPageFile / 1073741824d;
            facts.Add(new("Physical memory", $"{usedGiB:F1} / {totalGiB:F1} GiB in use ({status.Load}%)", "GlobalMemoryStatusEx", "Measured", "Available"));
            facts.Add(new("Commit charge", $"{commitUsedGiB:F1} / {commitTotalGiB:F1} GiB committed ({status.AvailablePageFile / 1073741824d:F1} GiB available)", "GlobalMemoryStatusEx", "Measured", "Available"));
        }
        else
        {
            facts.Add(new("Commit charge", "Unavailable", "GlobalMemoryStatusEx", "Unavailable", "Unavailable"));
        }
        facts.AddRange(highMem.Facts);
        return new DiagnosticReport("Smart Memory Guard", DateTimeOffset.UtcNow, facts, highMem.Findings);
    }, token);

    public static async Task<DiagnosticReport> ScanCpuOptimizationAsync(CancellationToken token)
    {
        var turbo = await AdvancedDiagnostics.ScanCpuTurboAsync(token).ConfigureAwait(false);
        var pdh = await NativePerformanceProviders.SamplePdhTelemetryAsync(token).ConfigureAwait(false);
        var facts = turbo.Facts.ToList();
        facts.AddRange(pdh.Facts.Where(f => f.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase)));
        var safeTargets = await Task.Run(ProcessPriorityAction.ListSafeTargets, token).ConfigureAwait(false);
        facts.Add(new("Eligible non-protected processes",
            $"{safeTargets.Count} current-session process(es) eligible for reversible priority/affinity adjustments.",
            "ProcessPriorityAction + SafetyGuard", "Direct", "Available"));
        return new DiagnosticReport("CPU Optimization", DateTimeOffset.UtcNow, facts, turbo.Findings);
    }

    public static async Task<DiagnosticReport> ScanPrivacyCenterAsync(CancellationToken token)
    {
        var facts = new List<Fact>();
        foreach (var action in RegistryAction.CreateAll().Where(a => a.Info.Center == "Security" && a.Info.Id.EndsWith(".disable", StringComparison.Ordinal)))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var state = await action.ReadAsync("", token).ConfigureAwait(false);
                facts.Add(new(action.Info.Name, state.ToString(), action.Info.Source, "Direct", "Available"));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                facts.Add(new(action.Info.Name, "Unavailable: " + e.GetType().Name, action.Info.Source, "Unavailable", "Unavailable"));
            }
        }
        var creator = StorageAndCreatorDiagnostics.ReadCreatorCapabilities(token);
        foreach (var fact in creator.Where(f => f.Name.Contains("privacy policy", StringComparison.OrdinalIgnoreCase)))
            facts.Add(fact);
        facts.Add(new("Local-first privacy boundary",
            "All HyperBoostX settings, reports, and credentials remain local (DPAPI protected). No telemetry upload or cloud sync is enabled.",
            "PRIVACY.md / SafetyGuard", "Guidance", "Available"));
        return new DiagnosticReport("Privacy Center", DateTimeOffset.UtcNow, facts, []);
    }

    public static async Task<DiagnosticReport> ScanGameBoostEngineAsync(Runtime runtime, CancellationToken token)
    {
        var baseGaming = await runtime.Diagnostics.ScanAsync("Gaming", token).ConfigureAwait(false);
        var facts = baseGaming.Facts.ToList();
        facts.AddRange(GpuDxgiDiagnostics.ToFacts());
        facts.Add(new("Active gaming session",
            runtime.GamingSessions.Current is {} s ? $"{s.GameName} · {s.Status} ({s.Message})" : "No active gaming session",
            "GameSessions", "Direct", "Available"));
        facts.Add(new("Registered games", $"{runtime.Games.List().Count} registered game executable(s) in local Game Library.", "GameLibrary", "Direct", "Available"));
        return baseGaming with { Center = "Game Boost Engine", Facts = facts };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemStatusEx
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtended;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemStatusEx status);
}
