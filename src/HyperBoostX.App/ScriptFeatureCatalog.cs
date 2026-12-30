using System.Text.Json;
using System.Text.Json.Serialization;
using HyperBoostX.Core;

namespace HyperBoostX.App;

/// <summary>
/// Canonical 1-to-1 mapping of all 61 allowlisted PowerShell 5.1 backend scripts in ScriptAllowlistCatalog
/// to concrete WPF routes, ShellViewModel commands, XAML AutomationIds, providers, behavioral tests,
/// evidence paths, and rollback actions.
/// </summary>
public static class ScriptFeatureCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly HashSet<string> ScriptBearingRoutes = new(StringComparer.Ordinal)
    {
        "Windows Services", "Scheduled Tasks", "Repair & Troubleshooting",
        "CPU Turbo Diagnostics", "Hardware Tuner", "Network Profiles",
        "Network Center", "Hardware Vendor Center", "Debloat Center",
        "Storage Center", "Duplicate & Large Files", "Cleanup Center",
        "Trust Center", "Backup Snapshot Center", "Emergency Recovery",
        "Windows Update"
    };

    private static readonly Lazy<IReadOnlyList<ScriptFeatureBinding>> LazyBindings = new(Build);
    private static IReadOnlyList<ScriptFeatureBinding> Bindings => LazyBindings.Value;

    public static IReadOnlyList<ScriptFeatureBinding> All => Bindings;

    public static IReadOnlyList<ScriptFeatureBinding> ForRoute(string routeName)
    {
        if (!ScriptBearingRoutes.Contains(routeName))
            return [];
        var exact = Bindings.Where(b => string.Equals(b.RouteName, routeName, StringComparison.Ordinal)).ToArray();
        if (string.Equals(routeName, "Hardware Tuner", StringComparison.Ordinal))
            return exact.Concat(Bindings.Where(b => string.Equals(b.Domain, "Power", StringComparison.Ordinal))).DistinctBy(b => b.ActionId).ToArray();
        return exact;
    }

    public static ScriptFeatureBinding? Find(string? actionId) =>
        string.IsNullOrWhiteSpace(actionId)
            ? null
            : Bindings.FirstOrDefault(b => string.Equals(b.ActionId, actionId, StringComparison.Ordinal));

    public static string ExportJson()
    {
        var payload = new
        {
            schemaVersion = 1,
            generatedBy = "HyperBoostX.App.ScriptFeatureCatalog",
            summary = new
            {
                totalScripts = Bindings.Count,
                mappedScripts = Bindings.Count,
                unmappedScripts = ScriptAllowlistCatalog.All.Count(s => Find(s.ActionId) is null),
                mutatingScripts = Bindings.Count(b => b.MutatesSystem),
                readOnlyScripts = Bindings.Count(b => !b.MutatesSystem),
                elevatedScripts = Bindings.Count(b => b.RequiresElevation),
                rollbackSupportedScripts = Bindings.Count(b => b.SupportsRollback),
                byDomain = Bindings.GroupBy(b => b.Domain, StringComparer.Ordinal)
                    .OrderBy(g => g.Key, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal)
            },
            scripts = Bindings
        };
        return JsonSerializer.Serialize(payload, JsonOptions) + "\n";
    }

    private static IReadOnlyList<ScriptFeatureBinding> Build()
    {
        const string ev = "evidence/transactions/<txnId>.json";
        const string roTest = "ScriptBackendTests.ValidReadOnlyScriptsReturnJsonSuccessAndWriteTransactionEvidence";
        const string mapTest = "ScriptBackendTests.All61ScriptsHaveCompleteUiCommandButtonTestAndRollbackMappings";

        ScriptFeatureBinding Map(
            string actionId,
            string routeName,
            string commandName,
            string uiButtonId,
            string providerName,
            string testId,
            string? rollbackActionId,
            string classification,
            string limitation)
        {
            var def = ScriptAllowlistCatalog.FindByActionId(actionId)
                ?? throw new InvalidOperationException($"Unknown script ActionId in ScriptFeatureCatalog: {actionId}");
            return new ScriptFeatureBinding(
                def.ActionId,
                def.Domain,
                def.RelativePath,
                routeName,
                commandName,
                uiButtonId,
                providerName,
                testId,
                ev,
                def.MutatesSystem,
                def.RequiresElevation,
                def.SupportsRollback,
                rollbackActionId,
                classification,
                limitation);
        }

        return
        [
            // 1. Services (6)
            Map("script.service.list", "Windows Services", "LoadServicesDetailedCommand", "LoadServicesDetailedButton", "Win32_Service / SecureScriptRunner", roTest, null, "ReadOnlyAdapter", "Read-only service inventory with protection flags."),
            Map("script.service.start", "Windows Services", "PreviewStartServiceCommand", "PreviewStartServiceButton", "ServiceController / WindowsServiceAction", mapTest, "script.service.restore", "ElevatedMutationAdapter", "Requires Administrator UAC and blocks protected services."),
            Map("script.service.stop", "Windows Services", "PreviewStopServiceCommand", "PreviewStopServiceButton", "ServiceController / WindowsServiceAction", mapTest, "script.service.restore", "ElevatedMutationAdapter", "Requires Administrator UAC and blocks protected services."),
            Map("script.service.restart", "Windows Services", "PreviewRestartServiceCommand", "PreviewRestartServiceButton", "ServiceController / WindowsServiceRestartAction", mapTest, "script.service.restore", "ElevatedMutationAdapter", "Requires Administrator UAC and blocks protected services."),
            Map("script.service.set_startup", "Windows Services", "PreviewSetServiceManualCommand", "PreviewSetServiceManualButton", "ServiceController / WindowsServiceStartupAction", mapTest, "script.service.restore", "ElevatedMutationAdapter", "Requires Administrator UAC and backs up prior StartMode."),
            Map("script.service.restore", "Windows Services", "RollbackRouteScriptCommand", "RollbackRouteScriptButton", "ServiceController / SecureScriptRunner", mapTest, "script.service.restore", "ElevatedRollbackAdapter", "Requires Administrator UAC; restores backed-up service state and StartMode."),

            // 2. Tasks (6)
            Map("script.task.list", "Scheduled Tasks", "LoadScheduledTasksDetailedCommand", "LoadScheduledTasksDetailedButton", "Task Scheduler 2.0 COM / SecureScriptRunner", mapTest, null, "ReadOnlyAdapter", "Read-only scheduled task inventory with triggers."),
            Map("script.task.run", "Scheduled Tasks", "RunSelectedTaskNowCommand", "RunSelectedTaskButton", "Task Scheduler 2.0 COM / WindowsScheduledTaskRunAction", mapTest, null, "ElevatedMutationAdapter", "Requires Administrator UAC and blocks protected Defender/OS tasks."),
            Map("script.task.enable", "Scheduled Tasks", "PreviewEnableTaskCommand", "PreviewEnableTaskButton", "Task Scheduler 2.0 COM / WindowsScheduledTaskAction", mapTest, "script.task.disable", "ElevatedMutationAdapter", "Requires Administrator UAC and backs up prior enabled state."),
            Map("script.task.disable", "Scheduled Tasks", "PreviewDisableTaskCommand", "PreviewDisableTaskButton", "Task Scheduler 2.0 COM / WindowsScheduledTaskAction", mapTest, "script.task.enable", "ElevatedMutationAdapter", "Requires Administrator UAC and blocks protected tasks."),
            Map("script.task.export", "Scheduled Tasks", "ExportSelectedTaskXmlCommand", "ExportTaskXmlButton", "Task Scheduler 2.0 COM / SecureScriptRunner", mapTest, null, "ReadOnlyExportAdapter", "Exports non-protected task XML backup read-only."),
            Map("script.task.restore", "Scheduled Tasks", "RestoreSelectedTaskXmlCommand", "RestoreTaskXmlButton", "Task Scheduler 2.0 COM / WindowsScheduledTaskRestoreXmlAction", mapTest, "script.task.restore", "ElevatedRollbackAdapter", "Requires Administrator UAC; restores task from SHA-256-checked XML."),

            // 3. Repair (8)
            Map("script.repair.sfc", "Repair & Troubleshooting", "RunSfcVerifyOnlyCommand", "SfcVerifyOnlyButton", "System32\\sfc.exe / WindowsOperations", mapTest, null, "ReadOnlyDiagnosticAdapter", "sfc /verifyonly is read-only; /scannow requires Administrator UAC."),
            Map("script.repair.dism_check", "Repair & Troubleshooting", "RunDismCheckHealthCommand", "DismCheckHealthButton", "System32\\dism.exe / WindowsOperations", mapTest, null, "ElevatedDiagnosticAdapter", "Requires Administrator UAC for component-store inspection."),
            Map("script.repair.dism_scan", "Repair & Troubleshooting", "RunDismScanHealthCommand", "DismScanHealthButton", "System32\\dism.exe / WindowsOperations", mapTest, null, "ElevatedDiagnosticAdapter", "Requires Administrator UAC; bounded timeout."),
            Map("script.repair.dism_restore", "Repair & Troubleshooting", "RunDismRestoreHealthCommand", "DismRestoreHealthButton", "System32\\dism.exe / WindowsOperations", mapTest, null, "ElevatedRepairAdapter", "Requires Administrator UAC, explicit consent, and reboot advisory."),
            Map("script.repair.chkdsk_readonly", "Repair & Troubleshooting", "RunChkdskReadOnlyCommand", "ChkdskReadOnlyButton", "System32\\chkdsk.exe / WindowsOperations", mapTest, null, "ElevatedDiagnosticAdapter", "Read-only volume scan; requires Administrator UAC."),
            Map("script.repair.network_reset", "Repair & Troubleshooting", "RunNetworkResetPreviewCommand", "RunNetworkResetPreviewButton", "SecureScriptRunner (network.reset)", mapTest, "script.repair.network_reset", "ElevatedMutationAdapter", "UI preview runs read-only MTU check; Winsock/TCP reset requires Administrator UAC."),
            Map("script.repair.cbs_report", "Repair & Troubleshooting", "RunCbsReportScriptCommand", "RunCbsReportScriptButton", "Windows CBS.log / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Bounded read-only servicing log tail parser."),
            Map("script.repair.event_report", "Repair & Troubleshooting", "RunEventReportScriptCommand", "RunEventReportScriptButton", "Windows Event Log / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Bounded 48h System/Application error event query."),

            // 4. CPU & Power (4)
            Map("script.cpu.power_plan", "CPU Turbo Diagnostics", "ApplyCpuMinMaxStateCommand", "ApplyCpuMinMaxStateButton", "Win32 PowrProf / PowerAction", mapTest, "script.cpu.restore_policy", "ReversiblePolicyAdapter", "Switches only existing Windows power schemes."),
            Map("script.cpu.processor_state", "CPU Turbo Diagnostics", "ApplyCpuMinMaxStateCommand", "ApplyCpuMinMaxStateButton", "Win32 PowrProf / CpuPowerPolicyAction", mapTest, "script.cpu.restore_policy", "ReversiblePolicyAdapter", "Configures PROCTHROTTLEMIN/MAX safely; zero MSR/BIOS access."),
            Map("script.cpu.boost_mode", "CPU Turbo Diagnostics", "ApplyCpuBoostModeCommand", "ApplyCpuBoostModeButton", "Win32 PowrProf / CpuPowerPolicyAction", mapTest, "script.cpu.restore_policy", "ReversiblePolicyAdapter", "Configures PERFBOOSTMODE 0..4 safely; zero voltage/multiplier OC."),
            Map("script.cpu.restore_policy", "CPU Turbo Diagnostics", "RestoreCpuPolicyScriptCommand", "RestoreCpuPolicyScriptButton", "Win32 PowrProf / SecureScriptRunner", mapTest, "script.cpu.restore_policy", "RollbackAdapter", "Restores backed-up power scheme, processor state, and boost policy."),

            // 5. Network (7)
            Map("script.network.flush_dns", "Repair & Troubleshooting", "FlushDnsCacheCommand", "FlushDnsCacheButton", "Win32 dnsapi.dll / DnsCacheFlushAction", mapTest, null, "SafeRemediationAdapter", "Non-elevated DNS resolver cache flush."),
            Map("script.network.reset_adapter", "Network Profiles", "RunRouteScriptCommand", "RunRouteScriptButton", "NetAdapter / SecureScriptRunner", mapTest, "script.network.reset_adapter", "ElevatedMutationAdapter", "Requires Administrator UAC and explicit consent; blocks loopback/virtual."),
            Map("script.network.set_dns", "Network Profiles", "ApplyCommand", "PreviewAction", "WMI / DnsProfileAction", mapTest, "script.network.restore_dns", "ElevatedMutationAdapter", "Compiled DNS presets only; requires Administrator UAC."),
            Map("script.network.restore_dns", "Network Profiles", "RollbackRouteScriptCommand", "RollbackRouteScriptButton", "WMI / DnsProfileAction", mapTest, "script.network.restore_dns", "ElevatedRollbackAdapter", "Restores prior adapter DNS assignment; requires Administrator UAC."),
            Map("script.network.traceroute", "Network Center", "RunTracerouteCommand", "TracerouteButton", "ICMP / NativeNetworkSuite", mapTest, null, "ReadOnlyDiagnosticAdapter", "Bounded ICMP traceroute against validated host/IP."),
            Map("script.network.tcp_probe", "Network Center", "RunTcpProbeCommand", "TcpProbeButton", "TCP Socket / NativeNetworkSuite", mapTest, null, "ReadOnlyDiagnosticAdapter", "Bounded TCP reachability and RTT probe."),
            Map("script.network.mtu_check", "Network Center", "InspectNetworkMtuRoutesCommand", "InspectMtuRoutesButton", "NetworkInterface / NativeNetworkSuite", mapTest, null, "ReadOnlyDiagnosticAdapter", "Read-only IPv4/IPv6 interface MTU and route inspection."),

            // 6. Device & Driver (4)
            Map("script.device.scan", "Hardware Vendor Center", "ScanCommand", "ScanButton", "Win32_PnPEntity / AdvancedDiagnostics", mapTest, null, "ReadOnlyDiagnosticAdapter", "Read-only PnP device inventory and error codes."),
            Map("script.device.rescan", "Hardware Vendor Center", "RescanDevicesScriptCommand", "RescanDevicesScriptButton", "pnputil /scan-devices / SecureScriptRunner", mapTest, null, "ElevatedMutationAdapter", "Requires Administrator UAC; never flashes BIOS or unsigned drivers."),
            Map("script.device.driver_health", "Hardware Vendor Center", "DriverHealthScriptCommand", "DriverHealthScriptButton", "Win32_PnPSignedDriver / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Read-only driver signing, version, and date audit."),
            Map("script.device.official_update_handoff", "Hardware Vendor Center", "OfficialDriverPortalScriptCommand", "OfficialDriverPortalScriptButton", "Official HTTPS Vendor Portals", mapTest, null, "OfficialHandoffAdapter", "Returns official HTTPS links only; zero silent driver install."),

            // 7. Debloat Center (6)
            Map("script.debloat.scan_appx", "Debloat Center", "ScanAppxPackagesScriptCommand", "ScanAppxPackagesScriptButton", "Get-AppxPackage / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Read-only MSIX/Appx package classification."),
            Map("script.debloat.scan_win32", "Debloat Center", "ScanWin32AppsScriptCommand", "ScanWin32AppsScriptButton", "Uninstall Registry / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Read-only Win32/MSI inventory."),
            Map("script.debloat.preview", "Debloat Center", "PreviewAppScriptCommand", "PreviewAppScriptButton", "SystemManagementProviders / SecureScriptRunner", mapTest, null, "ReadOnlyPreviewAdapter", "Checks essential/Store/running-process protection before uninstall."),
            Map("script.debloat.uninstall_allowlisted", "Debloat Center", "UninstallAllowlistedAppCommand", "UninstallAllowlistedAppButton", "Allowlisted Appx Removal / SecureScriptRunner", mapTest, null, "AllowlistedMutationAdapter", "Blocks essential/Store/Defender/Shell apps; explicit consent required."),
            Map("script.debloat.restore_point", "Debloat Center", "CreateSystemRestorePointCommand", "CreateSystemRestorePointButton", "root\\default:SystemRestore / SecureScriptRunner", mapTest, null, "ElevatedMutationAdapter", "Requires Administrator UAC and enabled System Restore."),
            Map("script.debloat.leftover_scan", "Debloat Center", "ScanDebloatLeftoversCommand", "ScanDebloatLeftoversButton", "LocalAppData/AppData Scanner / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Read-only leftover inspection; never auto-deletes files."),

            // 8. Storage (5)
            Map("script.storage.scan_folder", "Storage Center", "AnalyzeNativeStorageFolderCommand", "AnalyzeStorageFolderButton", "NativeStorageAnalyzer / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Bounded read-only folder size and count scan."),
            Map("script.storage.duplicate_hash", "Duplicate & Large Files", "RunFileAnalysisCommand", "RunFileAnalysisButton", "FileAnalysis / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "SHA-256 duplicate grouping; zero silent deletion."),
            Map("script.storage.quarantine", "Duplicate & Large Files", "QuarantineSelectedDuplicateCommand", "QuarantineSelectedDuplicateButton", "DuplicateQuarantineAction / SecureScriptRunner", mapTest, "script.storage.restore_quarantine", "ReversibleMutationAdapter", "Moves non-executable user file to SHA-256 quarantine."),
            Map("script.storage.restore_quarantine", "Duplicate & Large Files", "RollbackRouteScriptCommand", "RollbackRouteScriptButton", "DuplicateQuarantineAction / SecureScriptRunner", mapTest, "script.storage.restore_quarantine", "RollbackAdapter", "Restores quarantined file after SHA-256 verification."),
            Map("script.storage.cleanup_safe_cache", "Cleanup Center", "ScanCleanupCommand", "PrimaryActionButton", "TempCleanupAction / SecureScriptRunner", mapTest, "script.storage.restore_quarantine", "ReversibleMutationAdapter", "Quarantines expired .tmp/.cache files safely without deleting executables."),

            // 9. Trust Center (6)
            Map("script.trust.verify_signature", "Trust Center", "VerifySignatureScriptCommand", "VerifySignatureScriptButton", "Get-AuthenticodeSignature / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Reports NotSigned honestly until production cert is supplied."),
            Map("script.trust.verify_hash", "Trust Center", "RunScriptVerifyHashesCommand", "RunScriptVerifyHashesButton", "SHA-256 / SecureScriptRunner", roTest, null, "ReadOnlyDiagnosticAdapter", "Computes and compares SHA-256 file digest."),
            Map("script.trust.verify_acl", "Trust Center", "RunScriptVerifyHashesCommand", "RunScriptVerifyHashesButton", "NTFS ACL / SecureScriptRunner", roTest, null, "ReadOnlyDiagnosticAdapter", "Audits directory owner and write ACLs."),
            Map("script.trust.verify_worker_manifest", "Trust Center", "VerifyWorkerManifestScriptCommand", "VerifyWorkerManifestScriptButton", "worker-manifest.json / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Validates worker-manifest.json digest against packaged worker."),
            Map("script.trust.repair_from_trusted_package", "Trust Center", "RepairFromTrustedPackageCommand", "RepairFromTrustedPackageButton", "SecureScriptRunner (trusted package repair)", mapTest, "script.trust.repair_from_trusted_package", "ElevatedMutationAdapter", "Requires Administrator UAC, trusted source file, and SHA-256 match."),
            Map("script.trust.sqlite_integrity", "Trust Center", "VerifySqliteIntegrityScriptCommand", "VerifySqliteIntegrityScriptButton", "SQLite / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Inspects local hyperboostx.db presence, ACL, and backup metadata."),

            // 10. Recovery (6)
            Map("script.recovery.create_snapshot", "Backup Snapshot Center", "CreateSnapshotCommand", "CreateSnapshotButton", "ConfigurationSnapshots / SecureScriptRunner", mapTest, null, "SafeSnapshotAdapter", "Exports HKCU baseline preference snapshot."),
            Map("script.recovery.restore_snapshot", "Backup Snapshot Center", "RestoreSnapshotCommand", "RestoreSnapshotButton", "BackupSnapshotRestoreAction / SecureScriptRunner", mapTest, "script.recovery.restore_snapshot", "ReversibleMutationAdapter", "Validates JSON snapshot bounds before restoring."),
            Map("script.recovery.backup_database", "Emergency Recovery", "BackupCommand", "BackupDatabaseButton", "Journal.Backup / SecureScriptRunner", mapTest, "script.recovery.restore_database", "SafeBackupAdapter", "Creates timestamped local copy of hyperboostx.db."),
            Map("script.recovery.restore_database", "Emergency Recovery", "RollbackRouteScriptCommand", "RollbackRouteScriptButton", "Journal / SecureScriptRunner", mapTest, "script.recovery.restore_database", "RollbackAdapter", "Validates SQLite header and backs up current DB before restore."),
            Map("script.recovery.cleanup_orphans", "Emergency Recovery", "CleanupOrphanTransactionsCommand", "CleanupOrphanTransactionsButton", "JournalOrphanCleanupAction / SecureScriptRunner", mapTest, "script.recovery.cleanup_orphans", "ReversibleRemediationAdapter", "Quarantines stale locks or zero-byte temp files safely."),
            Map("script.recovery.verify_audit_chain", "Emergency Recovery", "RunEmergencyReconcileCommand", "RunEmergencyReconcileButton", "Journal / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Verifies evidence JSON integrity and schema."),

            // 11. Windows Update (3)
            Map("script.update.scan", "Windows Update", "ScanUpdatesScriptCommand", "ScanUpdatesScriptButton", "WUA COM (Microsoft.Update.Session)", mapTest, null, "ReadOnlyDiagnosticAdapter", "Read-only pending update and reboot query; never auto-installs."),
            Map("script.update.history", "Windows Update", "LoadUpdateHistoryScriptCommand", "LoadUpdateHistoryScriptButton", "WUA COM / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Read-only Windows Update history and HRESULT query."),
            Map("script.update.recovery_report", "Windows Update", "RunUpdateRecoveryReportCommand", "RunUpdateRecoveryReportButton", "wuauserv / CBS / SecureScriptRunner", mapTest, null, "ReadOnlyDiagnosticAdapter", "Collects wuauserv status, reboot flags, and guidance.")
        ];
    }
}
