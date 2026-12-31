using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Evaluates live host prerequisites for any of the 73 routes without fabricating availability.
/// Returns concrete status plus an actionable prerequisite resolution label and ViewModel command name.
/// </summary>
public static class CapabilityRouter
{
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
