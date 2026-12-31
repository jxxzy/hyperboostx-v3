namespace HyperBoostX.Core;

public enum ScriptExitCode
{
    Success = 0,
    InvalidInput = 10,
    Unsupported = 20,
    PermissionRequired = 30,
    Timeout = 40,
    VerificationFailed = 50,
    RollbackFailed = 60,
    ProtectedTarget = 70,
    ScriptIntegrityFailed = 80,
    UnauthorizedAction = 90
}

public sealed record AllowlistedOperation(
    string OperationId,
    string ExecutablePath,
    IReadOnlyList<string> FixedArguments,
    bool RequiresElevation,
    TimeSpan Timeout,
    int[] AllowedExitCodes,
    string EvidenceParser,
    string RollbackOperationId);

public sealed record ScriptDefinition(
    string ActionId,
    string Domain,
    string RelativePath,
    string Description,
    bool MutatesSystem,
    bool RequiresElevation,
    bool SupportsRollback,
    int DefaultTimeoutSeconds,
    IReadOnlyList<string> AllowedParameterKeys);

public sealed record ScriptExecutionRequest(
    string ActionId,
    string Target,
    IReadOnlyDictionary<string, string>? Parameters = null,
    bool UserConsented = false,
    string? TransactionId = null,
    string? BackupToken = null,
    int? TimeoutSeconds = null,
    string? EvidenceDirectory = null);

public sealed record ScriptExecutionResult(
    bool Success,
    ScriptExitCode ExitCode,
    string ActionId,
    string TransactionId,
    string Target,
    string Before,
    string After,
    bool Verified,
    bool RollbackAvailable,
    string? RollbackToken,
    string EvidencePath,
    string Message,
    string StderrDiagnostic,
    string ScriptSha256,
    long DurationMs);

public sealed record ScriptManifestEntry(
    string ActionId,
    string RelativePath,
    string Sha256,
    bool RequiresElevation,
    bool MutatesSystem,
    bool SupportsRollback);

public sealed record ScriptBackendManifest(
    int SchemaVersion,
    string GeneratedAtUtc,
    string HelperRelativePath,
    string HelperSha256,
    IReadOnlyList<ScriptManifestEntry> Scripts);

public sealed record ScriptTrustPolicy(
    bool RequireManifestHash,
    bool RequireSignedScripts,
    bool EnforceProtectedLocationForElevated,
    string? ExpectedPublisher = null)
{
    public static ScriptTrustPolicy Production(string? expectedPublisher = null) => new(true, true, true, expectedPublisher);
    public static ScriptTrustPolicy SameElevationDevelopment() => new(true, false, true, null);
    public static ScriptTrustPolicy ForIsolatedTests(bool requireSigned = false, bool requireHash = true, bool enforceProtected = false, string? expectedPublisher = null) =>
        new(requireHash, requireSigned, enforceProtected, expectedPublisher);
}

public sealed record ScriptFeatureBinding(
    string ActionId,
    string Domain,
    string RelativePath,
    string RouteName,
    string CommandName,
    string UiButtonId,
    string ProviderName,
    string TestId,
    string EvidencePattern,
    bool MutatesSystem,
    bool RequiresElevation,
    bool SupportsRollback,
    string? RollbackActionId,
    string Classification,
    string Limitation);

/// <summary>
/// Canonical closed allowlist for all HyperBoostX PowerShell 5.1 backend adapter scripts under scripts/backend/.
/// Arbitrary commands (-Command, cmd /c), arbitrary script paths, and unlisted parameters are structurally rejected.
/// </summary>
public static class ScriptAllowlistCatalog
{
    public const string HelperRelativePath = "_common.ps1";

    private static readonly IReadOnlyList<ScriptDefinition> Definitions =
    [
        // 1. Windows Services (6)
        new("script.service.list", "Services", "service.list.ps1", "List Windows services with state, StartMode, dependencies, and protection classification.", false, false, false, 30, ["FilterState", "Query"]),
        new("script.service.start", "Services", "service.start.ps1", "Start a validated non-protected Windows service after explicit consent and UAC.", true, true, true, 30, ["ServiceName"]),
        new("script.service.stop", "Services", "service.stop.ps1", "Stop a validated non-protected Windows service after explicit consent and UAC.", true, true, true, 30, ["ServiceName"]),
        new("script.service.restart", "Services", "service.restart.ps1", "Restart a validated non-protected Windows service with before/after read-back verification.", true, true, true, 45, ["ServiceName"]),
        new("script.service.set_startup", "Services", "service.set-startup.ps1", "Set StartMode (Automatic|Manual|Disabled) on a validated non-protected Windows service.", true, true, true, 30, ["ServiceName", "StartMode"]),
        new("script.service.restore", "Services", "service.restore.ps1", "Restore prior service state and StartMode from backed-up values.", true, true, true, 45, ["ServiceName", "PriorState", "PriorStartMode"]),

        // 2. Scheduled Tasks (6)
        new("script.task.list", "Tasks", "task.list.ps1", "List Windows Scheduled Tasks with author, triggers, last/next run, and protection status.", false, false, false, 30, ["FilterState", "Query"]),
        new("script.task.run", "Tasks", "task.run.ps1", "Trigger a validated non-protected scheduled task on demand.", true, true, false, 30, ["TaskPath"]),
        new("script.task.enable", "Tasks", "task.enable.ps1", "Enable a validated non-protected scheduled task with state backup.", true, true, true, 30, ["TaskPath"]),
        new("script.task.disable", "Tasks", "task.disable.ps1", "Disable a validated non-protected scheduled task with state backup.", true, true, true, 30, ["TaskPath"]),
        new("script.task.export", "Tasks", "task.export.ps1", "Export non-protected scheduled task XML definition to an approved local backup file.", false, false, false, 30, ["TaskPath", "OutputPath"]),
        new("script.task.restore", "Tasks", "task.restore.ps1", "Restore a validated non-protected scheduled task from an exported XML backup.", true, true, true, 45, ["TaskPath", "XmlPath"]),

        // 3. Repair & Troubleshooting (8)
        new("script.repair.sfc", "Repair", "repair.sfc.ps1", "Run sfc.exe in verifyonly (read-only) or scannow (elevated) mode with output capture.", false, false, false, 180, ["Mode"]),
        new("script.repair.dism_check", "Repair", "repair.dism-check.ps1", "Run read-only DISM /CheckHealth and capture component store status.", false, true, false, 60, []),
        new("script.repair.dism_scan", "Repair", "repair.dism-scan.ps1", "Run read-only DISM /ScanHealth and capture component store status.", false, true, false, 180, []),
        new("script.repair.dism_restore", "Repair", "repair.dism-restore.ps1", "Run elevated DISM /RestoreHealth with explicit consent and reboot advisory.", true, true, false, 300, ["RebootAck"]),
        new("script.repair.chkdsk_readonly", "Repair", "repair.chkdsk-readonly.ps1", "Run non-mutating chkdsk.exe read-only volume verification on an existing local drive.", false, true, false, 120, ["DriveLetter"]),
        new("script.repair.network_reset", "Repair", "repair.network-reset.ps1", "Inspect network stack or perform explicit-consent Winsock/TCP/IP/DNS reset.", true, true, true, 60, ["Mode"]),
        new("script.repair.cbs_report", "Repair", "repair.cbs-report.ps1", "Read and parse bounded Windows CBS.log servicing entries without mutating system files.", false, false, false, 30, ["MaxLines"]),
        new("script.repair.event_report", "Repair", "repair.event-report.ps1", "Inspect bounded recent System/Application error events for repair correlation.", false, false, false, 30, ["Hours"]),

        // 4. CPU & Power (4)
        new("script.cpu.power_plan", "Power", "cpu.power-plan.ps1", "Inspect Windows power plans or switch to a valid existing power scheme GUID.", true, false, true, 30, ["Mode", "PlanGuid"]),
        new("script.cpu.processor_state", "Power", "cpu.processor-state.ps1", "Inspect or update AC/DC minimum and maximum processor state percentages via powercfg.", true, false, true, 30, ["Mode", "MinPercent", "MaxPercent"]),
        new("script.cpu.boost_mode", "Power", "cpu.boost-mode.ps1", "Inspect or update processor performance boost mode policy (0..4) via powercfg.", true, false, true, 30, ["Mode", "BoostMode"]),
        new("script.cpu.restore_policy", "Power", "cpu.restore-policy.ps1", "Restore previously backed-up power plan, processor state, and boost policy.", true, false, true, 30, ["PlanGuid", "MinPercent", "MaxPercent", "BoostMode"]),

        // 5. Network (7)
        new("script.network.flush_dns", "Network", "network.flush-dns.ps1", "Flush the local Windows DNS client resolver cache cleanly.", true, false, false, 30, []),
        new("script.network.reset_adapter", "Network", "network.reset-adapter.ps1", "Reset a validated active non-virtual network adapter (requires elevation & consent).", true, true, true, 45, ["AdapterName"]),
        new("script.network.set_dns", "Network", "network.set-dns.ps1", "Configure compiled DNS preset (Cloudflare|Google|Quad9|Automatic) on a selected adapter.", true, true, true, 30, ["AdapterName", "Preset"]),
        new("script.network.restore_dns", "Network", "network.restore-dns.ps1", "Restore prior DNS server assignment on a selected adapter.", true, true, true, 30, ["AdapterName", "PriorServers"]),
        new("script.network.traceroute", "Network", "network.traceroute.ps1", "Run bounded ICMP traceroute on an explicit validated hostname/IP.", false, false, false, 45, ["TargetHost", "MaxHops"]),
        new("script.network.tcp_probe", "Network", "network.tcp-probe.ps1", "Measure bounded TCP connect reachability and RTT to an allowed host/port.", false, false, false, 20, ["TargetHost", "Port"]),
        new("script.network.mtu_check", "Network", "network.mtu-check.ps1", "Inspect active IPv4/IPv6 interface MTU values and default routes read-only.", false, false, false, 20, []),

        // 6. Device & Driver (4)
        new("script.device.scan", "Devices", "device.scan.ps1", "Enumerate Windows PnP devices with error codes and problem status read-only.", false, false, false, 30, ["OnlyProblems"]),
        new("script.device.rescan", "Devices", "device.rescan.ps1", "Trigger PnP device tree rescan (pnputil /scan-devices) with elevation when permitted.", true, true, false, 45, []),
        new("script.device.driver_health", "Devices", "device.driver-health.ps1", "Inspect Win32_PnPSignedDriver signing, dates, and versions read-only.", false, false, false, 30, ["Query"]),
        new("script.device.official_update_handoff", "Devices", "device.official-update-handoff.ps1", "Return official HTTPS vendor driver portals and Windows Update guidance without auto-installing.", false, false, false, 15, ["Vendor"]),

        // 7. Debloat Center (6)
        new("script.debloat.scan_appx", "Debloat", "debloat.scan-appx.ps1", "Enumerate current-user Appx/MSIX packages with Store/Defender/Shell protection classification.", false, false, false, 30, ["Query"]),
        new("script.debloat.scan_win32", "Debloat", "debloat.scan-win32.ps1", "Enumerate installed Win32/MSI applications from Uninstall registry read-only.", false, false, false, 30, ["Query"]),
        new("script.debloat.preview", "Debloat", "debloat.preview.ps1", "Build non-destructive uninstall preview checking essential/running-process/Store guards.", false, false, false, 20, ["PackageName", "IsAppx"]),
        new("script.debloat.uninstall_allowlisted", "Debloat", "debloat.uninstall-allowlisted.ps1", "Safely uninstall an explicitly allowlisted non-essential optional package after confirmation.", true, false, false, 90, ["PackageFullName"]),
        new("script.debloat.restore_point", "Debloat", "debloat.restore-point.ps1", "Inspect Windows System Restore status or request a System Restore point when elevated.", true, true, false, 90, ["Description", "Mode"]),
        new("script.debloat.leftover_scan", "Debloat", "debloat.leftover-scan.ps1", "Scan user LocalAppData/AppData leftover folders safely without deleting protected files.", false, false, false, 30, ["AppName"]),

        // 8. Storage (5)
        new("script.storage.scan_folder", "Storage", "storage.scan-folder.ps1", "Analyze a safe non-system folder read-only for file counts and sizes.", false, false, false, 45, ["FolderPath"]),
        new("script.storage.duplicate_hash", "Storage", "storage.duplicate-hash.ps1", "Detect equal-size duplicate file groups via SHA-256 in a safe user folder.", false, false, false, 60, ["FolderPath"]),
        new("script.storage.quarantine", "Storage", "storage.quarantine.ps1", "Move a validated non-executable user file into reversible SHA-256 quarantine.", true, false, true, 30, ["FilePath", "QuarantineRoot"]),
        new("script.storage.restore_quarantine", "Storage", "storage.restore-quarantine.ps1", "Restore a quarantined file to its exact original path after SHA-256 verification.", true, false, true, 30, ["QuarantinedPath", "OriginalPath", "ExpectedSha256"]),
        new("script.storage.cleanup_safe_cache", "Storage", "storage.cleanup-safe-cache.ps1", "Inspect or quarantine expired .tmp/.cache files safely without touching executables or OS folders.", true, false, true, 45, ["TargetFolder", "QuarantineRoot", "Apply"]),

        // 9. Trust Center (6)
        new("script.trust.verify_signature", "Trust", "trust.verify-signature.ps1", "Verify Authenticode signature status of HyperBoostX executables via Get-AuthenticodeSignature.", false, false, false, 30, ["TargetPath"]),
        new("script.trust.verify_hash", "Trust", "trust.verify-hash.ps1", "Compute SHA-256 hash of a specified local file and compare against expected digest.", false, false, false, 20, ["TargetPath", "ExpectedSha256"]),
        new("script.trust.verify_acl", "Trust", "trust.verify-acl.ps1", "Audit NTFS ACL ownership and write permissions on an application or script directory.", false, false, false, 20, ["TargetPath"]),
        new("script.trust.verify_worker_manifest", "Trust", "trust.verify-worker-manifest.ps1", "Validate worker-manifest.json SHA-256 against packaged HyperBoostX.Worker.exe.", false, false, false, 20, ["InstallDir"]),
        new("script.trust.repair_from_trusted_package", "Trust", "trust.repair-from-trusted-package.ps1", "Verify trusted staging package SHA-256 & restore missing/changed file with backup.", true, true, true, 45, ["TargetFile", "TrustedSourceFile", "ExpectedSha256"]),
        new("script.trust.sqlite_integrity", "Trust", "trust.sqlite-integrity.ps1", "Inspect local HyperBoostX SQLite database presence, ACL, and backup metadata.", false, false, false, 20, ["DataDir"]),

        // 10. Recovery (6)
        new("script.recovery.create_snapshot", "Recovery", "recovery.create-snapshot.ps1", "Export HKCU managed preference snapshot and active power plan metadata cleanly.", false, false, false, 25, ["OutputPath"]),
        new("script.recovery.restore_snapshot", "Recovery", "recovery.restore-snapshot.ps1", "Validate an exported JSON configuration snapshot against current HKCU policy bounds.", true, false, true, 30, ["SnapshotPath"]),
        new("script.recovery.backup_database", "Recovery", "recovery.backup-database.ps1", "Create a timestamped local copy of hyperboostx.db cleanly inside the data directory.", true, false, true, 25, ["DataDir"]),
        new("script.recovery.restore_database", "Recovery", "recovery.restore-database.ps1", "Restore a previously backed-up SQLite file after validating header & backup of current file.", true, false, true, 25, ["DataDir", "BackupPath"]),
        new("script.recovery.cleanup_orphans", "Recovery", "recovery.cleanup-orphans.ps1", "Inspect stale lock or zero-byte temp files in the HyperBoostX data directory.", true, false, true, 25, ["DataDir"]),
        new("script.recovery.verify_audit_chain", "Recovery", "recovery.verify-audit-chain.ps1", "Verify transaction evidence JSON files and checksum structure inside the evidence root.", false, false, false, 25, ["DataDir"]),

        // 11. Windows Update (3)
        new("script.update.scan", "WindowsUpdate", "update.scan.ps1", "Query Windows Update Agent (Microsoft.Update.Session) pending updates and reboot state.", false, false, false, 45, ["IncludeInstalled"]),
        new("script.update.history", "WindowsUpdate", "update.history.ps1", "Query Windows Update Agent history entries and failure HRESULT codes read-only.", false, false, false, 30, ["MaxEntries"]),
        new("script.update.recovery_report", "WindowsUpdate", "update.recovery-report.ps1", "Collect wuauserv status, CBS reboot flags, and Windows Update error guidance.", false, false, false, 30, [])
    ];

    public static IReadOnlyList<ScriptDefinition> All => Definitions;

    public static ScriptDefinition? FindByActionId(string? actionId) =>
        string.IsNullOrWhiteSpace(actionId)
            ? null
            : Definitions.FirstOrDefault(d => string.Equals(d.ActionId, actionId, StringComparison.Ordinal));
}
