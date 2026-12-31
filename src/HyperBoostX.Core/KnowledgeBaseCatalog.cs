namespace HyperBoostX.Core;

public sealed record KbArticle(
    string Id,
    string ErrorCode,
    string Title,
    string Category,
    string Summary,
    string Solution,
    string LinkedProvider,
    string? RecommendedActionId,
    string? RecommendedTarget);

/// <summary>
/// Offline Knowledge Base catalog mapping real HyperBoostX error codes and diagnostic conditions
/// to actionable remediation guidance and registered typed ActionIds.
/// </summary>
public static class KnowledgeBaseCatalog
{
    public static IReadOnlyList<KbArticle> All { get; } = Array.AsReadOnly<KbArticle>(
    [
        new("kb-cap-0001", "HBX-CAP-0001", "Registry capability absent on this OS build", "Compatibility",
            "A Windows preference value is not exposed by the active Windows edition or build.",
            "HyperBoostX automatically falls back to an available reversible preference or leaves the host untouched. Inspect host capability badges before applying.",
            "CapabilityRouter", "application.config.repair", "normalize"),
        new("kb-ipc-lp", "HBX-IPC-LEAST-PRIVILEGE", "Elevated worker rejected non-elevated action", "Security",
            "HyperBoostX.Worker.exe strictly accepts only Actions marked RequiresElevation=true.",
            "Route current-user actions through the standard non-elevated ActionEngine. Only Windows Services, Scheduled Tasks, DNS, Optional Features, Active Hours, PnP Device Toggle, and Drive Optimization use the elevated Worker.",
            "PrivilegedActionDispatcher", "trust.integrity.audit_repair", ""),
        new("kb-script-0081", "HBX-SCRIPT-0081", "Reparse point or tampered backend script blocked", "Security",
            "SecureScriptRunner refused to execute a PowerShell script under a symlink/junction or whose SHA-256 hash no longer matches the manifest.",
            "Reinstall HyperBoostX into C:\\Program Files\\HyperBoostX-v3 using the official Per-Machine installer and verify integrity with 'hbx script verify'.",
            "SecureScriptRunner", "trust.integrity.audit_repair", ""),
        new("kb-defrag-0001", "HBX-DEFRAG-0001", "Invalid Drive Optimization target rejected", "Storage",
            "Only fixed ready local drive letters (e.g. 'C:') are accepted by AllowlistedCommandBroker for defrag.exe.",
            "Select a fixed local SSD or HDD volume in Drive Optimization. UNC paths, removable media, and path traversal strings are always blocked.",
            "AllowlistedCommandBroker", null, null),
        new("kb-plugin-unsigned", "HBX-PLUGIN-UNSIGNED", "Unsigned or untrusted plugin DLL rejected", "Plugins",
            "PluginLifecycleManager operates fail-closed and blocks any DLL missing valid Windows Authenticode trust or matching manifest SHA-256.",
            "Only stage plugin packages accompanied by a strict schema-1 plugin.json, allowlisted permissions, matching SHA-256, and trusted publisher signature.",
            "PluginLifecycleManager", "trust.integrity.audit_repair", ""),
        new("kb-ai-key-blocked", "HBX-AI-KEY-BLOCKED", "Plaintext API key blocked in AI endpoint", "AI",
            "AiProviderConfigAction refuses raw nvapi- or sk- keys inside endpoint URLs or source configuration.",
            "Use BuiltInOffline, LocalLoopback (Ollama/LM Studio), ManagedProxy (server-side key), or ByokHttps with DPAPI local encrypted storage.",
            "AiProviderConfigAction", "ai.provider.config.apply", "BuiltInOffline||False"),
        new("kb-sign-001", "BLK-SIGN-001", "Development build is NotSigned", "Release",
            "No production OV/EV Authenticode code-signing certificate is present on this build host.",
            "Before public distribution or running elevated Worker from Program Files, sign all binaries using scripts\\package.ps1 -CertificateThumbprint <THUMBPRINT> -RequireSigned.",
            "ReleasePackageInspection", "trust.integrity.audit_repair", ""),
        new("kb-perm-req", "PermissionRequired", "Administrator elevation required for operation", "Permissions",
            "Elevated operations (SFC, DISM, CHKDSK, defrag.exe, Services, Tasks, DNS, PnP toggle, Ring-0 CPU die temp) cannot mutate Windows from a standard user token.",
            "Approve the UAC prompt or launch HyperBoostX as Administrator for read-only Ring-0 CPU die temperatures and elevated maintenance workflows.",
            "AllowlistedCommandBroker", null, null),
        new("kb-hw-unavail", "HardwareUnavailable", "Hardware sensor or vendor runtime not present", "Hardware",
            "A vendor DLL or physical device (e.g. AMD amdadlx64.dll on NVIDIA host, laptop battery on desktop) is absent.",
            "HyperBoostX never fabricates sensor values. Use native OS providers (NVML for NVIDIA, DXGI/WMI GPU fallback, ACPI Thermal Zone) when vendor APIs are unavailable.",
            "CapabilityRouter", "hardware.inventory.snapshot", "KB Baseline"),
        new("kb-conflict", "ConflictDetected", "External drift blocked automatic rollback", "Recovery",
            "Live Windows state changed after HyperBoostX recorded its backup snapshot.",
            "Inspect the current state in Restore & Rollback before deciding whether to apply a fresh reversible action or restore from a baseline snapshot.",
            "ActionEngine", "application.journal.cleanup_orphans", ""),
        new("kb-db-integrity", "DatabaseCorruption", "SQLite settings or journal integrity warning", "Recovery",
            "Out-of-range settings or interrupted recovery transactions were detected inside the local SQLite database.",
            "Run configuration normalization and SQLite backup/orphan reconciliation to restore clean local application state.",
            "Journal", "application.journal.cleanup_orphans", ""),
        new("kb-dns-spike", "DnsLatencySpike", "DNS resolution or network latency degradation", "Network",
            "Stale local DNS resolver cache or slow DHCP resolver can cause name-resolution delays.",
            "Flush the local Windows DNS resolver cache using native Win32 dnsapi.dll (reversible, non-destructive) and re-run DNS & Latency benchmarks.",
            "DnsCacheFlushAction", "network.dns.flush_cache", "")
    ]);

    public static IReadOnlyList<KbArticle> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return All;
        var q = query.Trim();
        return All.Where(a =>
            a.ErrorCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            a.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            a.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            a.Summary.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            a.Solution.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            a.LinkedProvider.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            (a.RecommendedActionId?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)).ToArray();
    }

    public static IReadOnlyList<KbArticle> MatchFromDiagnostics(IEnumerable<string> texts)
    {
        var combined = string.Join("\n", texts.Where(t => !string.IsNullOrWhiteSpace(t)));
        if (string.IsNullOrWhiteSpace(combined)) return [];
        return All.Where(a =>
            combined.Contains(a.ErrorCode, StringComparison.OrdinalIgnoreCase) ||
            (a.ErrorCode == "PermissionRequired" && combined.Contains("Administrator", StringComparison.OrdinalIgnoreCase)) ||
            (a.ErrorCode == "DnsLatencySpike" && combined.Contains("DNS", StringComparison.OrdinalIgnoreCase))).ToArray();
    }
}
