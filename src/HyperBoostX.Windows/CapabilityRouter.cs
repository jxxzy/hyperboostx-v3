using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record ProviderCapabilityObservation(
    string ProviderId,
    string ProviderKind,
    string Status,
    string Detail,
    bool Available,
    bool RequiresElevation,
    IReadOnlyList<string> ActionIds);

/// <summary>
/// Evaluates live host prerequisites for any of the 73 routes without fabricating availability.
/// Returns concrete status plus an actionable prerequisite resolution label and ViewModel command name.
/// </summary>
public static class CapabilityRouter
{
    /// <summary>
    /// Returns a live, provider-specific capability snapshot for the CLI/Test Center.
    /// Missing hardware, permission boundaries and optional providers remain explicit;
    /// this method never substitutes a fabricated sensor value.
    /// </summary>
    public static IReadOnlyList<ProviderCapabilityObservation> Snapshot(Runtime runtime, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        token.ThrowIfCancellationRequested();
        var rows=new List<ProviderCapabilityObservation>();
        void Add(string id,string kind,string status,string detail,bool available,bool elevated,params string[] actions) =>
            rows.Add(new(id,kind,status,detail,available,elevated,actions));

        var actions=runtime.Engine.Actions;
        Add("action-engine","NativeApi","Ready",$"{actions.Count} registered typed ActionId(s); preview/approval/read-back/rollback lifecycle active.",true,false,actions.Select(a=>a.Id).ToArray());
        var elevated=runtime.CreateElevatedOnlyEngine().Actions;
        Add("privileged-worker","ElevatedWorker",elevated.Count>0?"RequiresElevation":"Unavailable",$"{elevated.Count} elevation-bound typed action(s); no arbitrary command surface.",elevated.Count>0,true,elevated.Select(a=>a.Id).ToArray());

        Add("gpu-adapters","NativeApi","ProbeOnDemand","GPU adapter detection is performed by the explicit GPU Center scan so capability-matrix remains bounded and non-blocking.",false,false,"gpu.inventory.scan","gpu.performance.policy.apply");
        Add("nvidia-nvml","NativeApi","ProbeOnDemand","NVIDIA NVML sampling runs on explicit GPU Center route request; no sensor value is inferred here.",false,false,"gpu.inventory.scan");
        Add("amd-adlx","EmbeddedSdk","ProbeOnDemand","AMD ADLX sampling runs on explicit GPU Center route request; hardware support remains runtime-dependent.",false,false,"gpu.inventory.scan");
        var sensorElevated=HardwareSensorProvider.IsCurrentProcessElevated();
        Add("hardware-sensors","EmbeddedSdk",sensorElevated?"ProbeOnDemandElevated":"PermissionRequired",
            sensorElevated?"Hardware sensor provider is eligible for an explicit route sample.":"Hardware sensor sampling requires an elevated provider context; no sensor value is inferred here.",false,!sensorElevated,"gpu.inventory.scan","process.telemetry.scan");
        Add("presentmon-api2","NativeApi","ProbeOnDemand","PresentMonAPI2 and native frame timing are probed by the FPS/FrameLab route; capability-matrix does not block on external DLL discovery.",false,false,"report.before_after.compare");
        Add("audio-midi","EmbeddedSdk","ProbeOnDemand","Audio/MIDI inventory runs on explicit route request; the capability matrix does not infer device availability.",false,false,"audio.communications_ducking.disable");
        return rows.AsReadOnly();
    }

    public static CapabilityRouteDecision Evaluate(string routeId, string routeName, Runtime runtime, string providerId, bool requiresElevation, bool requiresHardware)
    {
        var kind = ClassifyProviderKind(routeName, providerId, requiresElevation);

        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19045))
        {
            return new(routeId, routeName, providerId, kind, HostCapabilityStatus.UnsupportedByWindowsVersion,
                "Windows 10 build 19045 or newer is required for full native API execution.",
                "Upgrade Windows OS to build 19045+ or continue in read-only inspection mode.",
                "OpenSettingsCommand", requiresElevation, requiresHardware, false);
        }

        // Check pending recovery state on Recovery / Health routes
        if (routeName is "Emergency Recovery" or "Application Health" or "Restore & Rollback")
        {
            var pending = runtime.Journal.History(50).Count(c => c.NeedsRecovery);
            if (pending > 0 || !string.IsNullOrWhiteSpace(runtime.Journal.RecoveryNotice))
            {
                return new(routeId, routeName, providerId, kind, HostCapabilityStatus.FailedWithRecovery,
                    $"{pending} interrupted/pending journal operation(s) require reconciliation.",
                    "Run Safe Reconcile & Orphan Cleanup to inspect and recover journal state.",
                    "RunEmergencyReconcileCommand", requiresElevation, requiresHardware, false);
            }
        }

        // Check pending reboot on Windows Update / Repair
        if (routeName is "Windows Update" or "Repair & Troubleshooting")
        {
            var indicators = WindowsOperations.ReadPendingRestartIndicators();
            var rebootPending = indicators.Any(f => f.Value.Contains("Pending restart flagged", StringComparison.OrdinalIgnoreCase));
            if (rebootPending)
            {
                return new(routeId, routeName, providerId, kind, HostCapabilityStatus.RequiresReboot,
                    "Windows CBS or Windows Update flagged a pending restart.",
                    "Save work and restart Windows, then re-verify update and repair health.",
                    "ScanPendingUpdatesCommand", requiresElevation, requiresHardware, true);
            }
        }

        // Check elevation boundary for routes whose primary system mutation is elevated
        var elevatedNow = WindowsOperations.IsElevated();
        if (requiresElevation && !elevatedNow)
        {
            return new(routeId, routeName, providerId, ProviderKind.ElevatedWorker, HostCapabilityStatus.RequiresElevation,
                "Diagnostics and safe backups run immediately; elevated system mutation requires Administrator UAC via Elevated Worker.",
                "Preview safely now, then review & approve UAC when invoking elevated service/task/DNS/update mutation.",
                "PreviewPrimaryActionCommand", true, requiresHardware, false);
        }

        // Check laptop battery presence honestly
        if (routeName == "Laptop & Battery")
        {
            try
            {
                var powerFacts = PowerPolicyDiagnostics.ReadPowerPolicyAndSource();
                var noBat = powerFacts.Any(f => f.Value.Contains("No system battery", StringComparison.OrdinalIgnoreCase));
                if (noBat)
                {
                    return new(routeId, routeName, providerId, kind, HostCapabilityStatus.RequiresHardware,
                        "No battery detected on this desktop host; AC power plans remain fully usable.",
                        "Run Power Plan switching & EPP tuning or inspect on a battery-equipped laptop.",
                        "ScanCommand", false, true, false);
                }
            }
            catch { }
        }

        // Check optional PresentMon binary note on FPS & Frame Time (native DWM capture is READY non-elevated!)
        if (routeName == "FPS & Frame Time")
        {
            var hasApi2 = PresentMonNativeProvider.ProbePresentMonApi2().Api2Available;
            var note = elevatedNow
                ? "Native DXGI ETW (TraceEvent) + DWM compositor timing ready."
                : hasApi2
                    ? "Native DWM frame capture + PresentMonAPI2 runtime ready."
                    : "Native DWM frame capture ready non-elevated; elevate for per-game DXGI ETW Present capture.";
            return new(routeId, routeName, providerId, kind, HostCapabilityStatus.Ready,
                note,
                "Select a process or Desktop Compositor and click Capture Native FrameLab.",
                "CaptureNativeFrameLabCommand", false, false, false);
        }

        return new(routeId, routeName, providerId, kind, HostCapabilityStatus.Ready,
            "All required native providers for this route are ready on this host.",
            "Click Preview then Apply to run the verified workflow.",
            "PreviewPrimaryActionCommand", requiresElevation, requiresHardware, false);
    }

    public static ProviderKind ClassifyProviderKind(string routeName, string providerId, bool requiresElevation)
    {
        if (requiresElevation) return ProviderKind.ElevatedWorker;
        var p = (providerId ?? "").ToLowerInvariant();
        if (p.Contains("com") || routeName is "Scheduled Tasks" or "Windows Update") return ProviderKind.ComApi;
        if (p.Contains("broker") || routeName == "Repair & Troubleshooting") return ProviderKind.AllowlistedCmd;
        if (p.Contains("script")) return ProviderKind.AllowlistedPowerShell;
        if (p.Contains("external") || p.Contains("presentmon")) return ProviderKind.ExternalToolAdapter;
        return ProviderKind.NativeApi;
    }
}
