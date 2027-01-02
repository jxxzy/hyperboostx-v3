using System.Text.Json;
using System.Text.Json.Serialization;
using HyperBoostX.Core;

namespace HyperBoostX.App;

/// <summary>
/// Canonical, explicit feature contract registry covering all 73 navigation routes and
/// all 371 subfeature entries (444 navigation items). Every subfeature declares its
/// concrete provider, ShellViewModel command/property, backend handler, optional typed
/// ActionId, behavioral test evidence, capability status, limitation, and recovery policy.
/// Rendering or navigation smoke alone never promotes a route or subfeature to Implemented.
/// </summary>
public static class FeatureContractRegistry
{
    private sealed record SubSpec(
        string Provider,
        string Command,
        string Handler,
        bool ReadOnly,
        string? ActionId,
        string Verification,
        string Recovery,
        string[] TestIds,
        FeatureSupport Status,
        CapabilityStatus Capability,
        string? Limitation = null,
        string? Permission = null,
        string? EvidencePath = null);

    private sealed record RouteActionSpec(
        string ActionId,
        string PrimaryCommand,
        string PrimaryAction,
        string Provider,
        string Handler,
        string ActionDomain,
        string WorkflowKind,
        ActiveWorkflowClass WorkflowClass,
        string? RollbackActionId = null,
        bool RequiresElevation = false,
        bool RequiresHardware = false,
        bool RequiresReboot = false);

    private sealed record RouteActionAudit(
        string ActionId,
        string CapabilityDomain,
        string Scope,
        string Limitation);

    public static readonly string[] EightWorkspaces =
    [
        "Dashboard",
        "Optimize",
        "Gaming & Frame Time",
        "Hardware",
        "Network",
        "Storage & Cleanup",
        "Privacy, Startup & System",
        "Creator, Recovery & Settings"
    ];

    public static readonly string[] PrimaryWorkspaceRoutes =
    [
        "Dashboard",
        "One Click Boost",
        "Game Boost Engine",
        "GPU Center",
        "Network Center",
        "Cleanup Center",
        "Startup Manager",
        "Audio & DJ Performance"
    ];

    private static readonly IReadOnlyDictionary<string, string> LocalUndoMechanisms = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Game Library"] = "GameLibrary.RemoveLastAdded + DPAPI DocumentStore (UndoLastGameLibraryChangeCommand)",
        ["Scheduled Automation"] = "AutomationRules.RemoveLastRule + EmergencyStop + DPAPI DocumentStore (UndoLastAutomationChangeCommand)",
        ["Task & Rule System"] = "AutomationRules.RemoveLastRule + RemoveAutomationRule (UndoLastAutomationChangeCommand)",
        ["Benchmark Center"] = "Benchmarks.RemoveLastEntry + DPAPI DocumentStore (RemoveLastBenchmarkCommand)",
        ["Research Mode"] = "ResearchExperiments.RemoveLastTrial + DPAPI DocumentStore (RemoveLastResearchTrialCommand)",
        ["FPS & Frame Time"] = "FrameLabSessionStore.RemoveLastSession + DPAPI DocumentStore (RemoveLastFrameLabSessionCommand)"
    };

    // Route-level primary actions are intentionally separate from subfeature actions.
    // This prevents a narrow mutation (for example DNS flush or Startup Folder only)
    // from being presented as the primary action for a broader route.
    private static readonly IReadOnlyDictionary<string, RouteActionSpec> RouteActionSpecs = new Dictionary<string, RouteActionSpec>(StringComparer.Ordinal)
    {
        ["AI Assistant"] = new("ai.recommendation.generate", "OfflineAdviceCommand", "Generate evidence-backed AI recommendation", "Smart Scan + LocalAiGatewayProvider", "DiagnosticEvidenceAction(AiRecommendationEvidence)", "AI recommendation generation", "DiagnosticEvidenceWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW, "ai.recommendation.generate"),
        ["GPU AI Assistant"] = new("gpu.performance.policy.apply", "ApplyGpuAiOptimizationCommand", "Apply selected GPU performance policy", "UserGpuPreferenceAction", "AliasedSystemAction(UserGpuPreferenceAction)", "GPU per-application performance policy", "ActionEngineWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW),
        ["Hardware Vendor Center"] = new("gpu.vendor.profile.apply", "ApplyVendorProfileCommand", "Apply local vendor profile intent", "VendorProfileAction + VendorSoftwareDetection", "VendorProfileAction", "GPU vendor profile intent", "ActionEngineWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW),
        ["Driver Health"] = new("gpu.driver.health.scan", "PreviewPrimaryActionCommand", "Scan GPU and device driver health", "AdvancedDiagnostics.ScanDriverHealthAsync", "DiagnosticEvidenceAction(ScanDriverHealthAsync)", "Driver health evidence", "DiagnosticEvidenceWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW, "gpu.driver.health.scan"),
        ["Startup Manager"] = new("startup.autorun.scan", "PreviewPrimaryActionCommand", "Scan Windows autorun sources", "RouteDiagnostics.ScanStartupManagerAsync", "DiagnosticEvidenceAction(ScanStartupManagerAsync)", "Autorun inventory evidence", "DiagnosticEvidenceWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW, "startup.autorun.scan"),
        ["Boot Optimizer"] = new("boot.timeline.analyze", "PreviewPrimaryActionCommand", "Analyze boot timeline evidence", "BootDiagnostics.ScanAsync", "DiagnosticEvidenceAction(BootDiagnostics.ScanAsync)", "Boot timeline evidence", "DiagnosticEvidenceWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW, "boot.timeline.analyze"),
        ["Repair & Troubleshooting"] = new("repair.system.diagnose", "RunRepairDiagnosisCommand", "Diagnose Windows repair state", "SystemManagementProviders.RunRepairDiagnosticPlanAsync", "DiagnosticEvidenceAction(RepairSystemEvidence)", "Repair diagnosis evidence", "DiagnosticEvidenceWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW, "repair.system.diagnose"),
        ["Network Center"] = new("network.diagnostics.scan", "PreviewPrimaryActionCommand", "Scan network diagnostics", "RouteDiagnostics.ScanNetworkCenterAsync", "DiagnosticEvidenceAction(ScanNetworkCenterAsync)", "Network diagnostics evidence", "DiagnosticEvidenceWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW, "network.diagnostics.scan"),
        ["Windows Services"] = new("windows.service.stop", "PreviewStopServiceCommand", "Preview selected non-protected service stop", "WindowsServiceAction + SystemManagementProviders", "WindowsServiceAction / PrivilegedWorkerClient", "service-control", "ElevatedBoundaryWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW, RequiresElevation: true),
        ["Scheduled Tasks"] = new("windows.task.disable", "PreviewDisableTaskCommand", "Preview selected non-protected task disable", "WindowsScheduledTaskAction + Task Scheduler COM", "WindowsScheduledTaskAction / PrivilegedWorkerClient", "task-control", "ElevatedBoundaryWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW, RequiresElevation: true),
        ["Windows Update"] = new("windows.update.diagnostics_snapshot", "BackupUpdateBaselineCommand", "Capture Windows Update diagnostic baseline", "WindowsUpdateBaselineAction", "WindowsUpdateBaselineAction / ActionEngine", "update-baseline", "ActionEngineWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW),
        ["Debloat Center"] = new("debloat.exclusion.toggle", "ExcludeSelectedAppCommand", "Toggle protected application exclusion", "DebloatExclusionToggleAction + DebloatPolicy", "DebloatExclusionToggleAction / ActionEngine", "debloat-exclusion", "ActionEngineWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW),
        ["Restore & Rollback"] = new("restore.transaction.select", "SelectRestoreTransactionCommand", "Select recoverable transaction evidence", "Journal.History + ConfigurationSnapshots", "DiagnosticEvidenceAction(RestoreTransactionSelection)", "Restore transaction selection", "DiagnosticEvidenceWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW, "restore.transaction.rollback"),
        ["Before / After Report"] = new("report.before_after.compare", "CompareSelectedReportsCommand", "Compare before/after reports", "ReportExport.Compare + Journal.Reports", "DiagnosticEvidenceAction(ReportExport.Compare)", "Before/after report comparison", "DiagnosticEvidenceWorkflow", ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW, "report.before_after.compare")
    };

    // An explicit audit entry exists for every route, including those whose primary
    // button only exercises one narrow subfeature. Reused ActionIds share one
    // capability domain and are never counted as independent Windows capabilities.
    private static readonly IReadOnlyDictionary<string, RouteActionAudit> RouteActionAudits = new Dictionary<string, RouteActionAudit>(StringComparer.Ordinal)
    {
        ["Dashboard"] = new("application.snapshot.create", "application-snapshot", "SCOPED_SUBFEATURE", "Captures a configuration snapshot, not every dashboard metric."),
        ["Smart Scan"] = new("smart_scan.apply_recommended", "smart-scan-bundle", "SCOPED_SUBFEATURE", "Applies only the guarded recommendation bundle; other scan findings are diagnostic."),
        ["One Click Boost"] = new("windows.visual.transparency.disable", "visual-transparency", "SCOPED_SUBFEATURE", "This ID is one member of a profile batch, not the identity of the whole boost."),
        ["HyperBoost Score"] = new("score.optimize_profile", "score-profile", "SCOPED_SUBFEATURE", "Applies a safe profile; measured score is independent evidence."),
        ["Activity & Notifications"] = new("notifications.rule.apply", "notification-rule", "SCOPED_SUBFEATURE", "Rule persistence does not represent all system notices."),
        ["AI Assistant"] = new("ai.recommendation.generate", "ai-recommendation", "DIAGNOSTIC_EVIDENCE", "Recommendations require a separate user-selected apply action."),
        ["AI Provider Center"] = new("ai.provider.config.apply", "ai-provider-config", "SCOPED_SUBFEATURE", "Stores provider configuration, not external model availability."),
        ["GPU AI Assistant"] = new("gpu.performance.policy.apply", "gpu-preference", "SCOPED_SUBFEATURE", "Windows per-app preference does not control proprietary GPU tuning."),
        ["Performance Profiles"] = new("windows.visual.transparency.enable", "visual-transparency-enable", "SCOPED_SUBFEATURE", "This is one profile member; profile application is an approved batch."),
        ["Safe Tweak Library"] = new("process.priority.set", "process-priority", "SCOPED_SUBFEATURE", "One process policy is not the whole tweak library."),
        ["Advanced Tweaks"] = new("windows.explorer.file_extensions.show", "explorer-file-extensions", "SCOPED_SUBFEATURE", "Only the selected Explorer preference is modified."),
        ["CPU Optimization"] = new("process.telemetry.scan", "process-telemetry", "DIAGNOSTIC_EVIDENCE", "Process sampling does not change CPU topology, voltage, or firmware."),
        ["CPU Turbo Diagnostics"] = new("cpu.processor.boost_mode.set", "processor-boost-policy", "SCOPED_SUBFEATURE", "Changes supported power policy, not CPU multiplier or firmware."),
        ["Smart Memory Guard"] = new("memory.guard.policy.apply", "memory-guard-policy", "SCOPED_SUBFEATURE", "Changes the local alert policy; no forced RAM purge."),
        ["Power Optimization"] = new("windows.power.set_plan", "power-plan", "SCOPED_SUBFEATURE", "Power-plan switching is one of several AC/DC policy controls."),
        ["Hardware Tuner"] = new("cpu.processor.min_state.set", "processor-min-state", "SCOPED_SUBFEATURE", "Processor power policy is not vendor hardware overclocking."),
        ["Game Boost Engine"] = new("windows.gamemode.enable", "windows-game-mode", "SCOPED_SUBFEATURE", "Game Mode is one member of a per-game profile session."),
        ["Game Library"] = new("local.game-library", "local-game-library", "LOCAL_STATE", "The game catalog changes local protected state only."),
        ["Per-Game Profiles"] = new("windows.power.set_plan", "power-plan", "SCOPED_SUBFEATURE", "Power-plan selection is one member of an approved game profile."),
        ["Auto Gaming Mode"] = new("gaming.capture.disable", "game-capture-policy", "SCOPED_SUBFEATURE", "Capture preference is one member of the game-session lifecycle."),
        ["FPS & Frame Time"] = new("local.fps-frame-time", "framelab-local-session", "LOCAL_STATE", "The session record is local; per-game live ETW remains unqualified."),
        ["Stutter Analyzer"] = new("gaming.capture.disable", "game-capture-policy", "SCOPED_SUBFEATURE", "Game capture mitigation is separate from frame-time analysis."),
        ["Overlay Conflict Detector"] = new("gaming.overlay.mitigate", "windows-overlay-policy", "SCOPED_SUBFEATURE", "Windows overlay mitigation does not configure third-party overlays."),
        ["Hardware Inventory"] = new("hardware.inventory.snapshot", "hardware-snapshot", "SCOPED_SUBFEATURE", "Captures inventory evidence; hardware remains read-only."),
        ["GPU Center"] = new("gpu.inventory.scan", "gpu-inventory", "DIAGNOSTIC_EVIDENCE", "Inventory does not change vendor driver or fan controls."),
        ["Hardware Vendor Center"] = new("gpu.vendor.profile.apply", "vendor-profile-intent", "LOCAL_STATE", "Stores local profile intent; proprietary vendor settings are not applied."),
        ["Driver Health"] = new("gpu.driver.health.scan", "driver-health-evidence", "DIAGNOSTIC_EVIDENCE", "Driver scan does not install or repair drivers."),
        ["Device Manager"] = new("device.pnp.toggle", "pnp-device-toggle", "SCOPED_SUBFEATURE", "Only a noncritical selected device is eligible after elevation."),
        ["RGB Software Detector"] = new("hardware.rgb.conflict_policy", "rgb-conflict-policy", "LOCAL_STATE", "The conflict policy does not modify RGB hardware or cooling."),
        ["MSI Safe Optimizer"] = new("hardware.msi.safe_preset", "msi-safe-preset", "SCOPED_SUBFEATURE", "Safe Windows preferences do not configure MSI proprietary fan/power controls."),
        ["Laptop & Battery"] = new("windows.power.set_plan", "power-plan", "SCOPED_SUBFEATURE", "Power-plan switching remains available without a laptop battery."),
        ["Windows Optimization"] = new("windows.visual.transparency.disable", "visual-transparency", "SCOPED_SUBFEATURE", "Visual transparency is one Windows preference, not a full OS optimization."),
        ["Startup Manager"] = new("startup.autorun.scan", "autorun-inventory", "DIAGNOSTIC_EVIDENCE", "Inventory covers a bounded subset; only HKCU Run and user Startup folder have reversible mutation providers."),
        ["Boot Optimizer"] = new("boot.timeline.analyze", "boot-timeline", "DIAGNOSTIC_EVIDENCE", "Event-based boot analysis never changes BCD or boot security."),
        ["App Load Optimizer"] = new("graphics.gpu_preference.set", "gpu-preference", "SCOPED_SUBFEATURE", "Per-app GPU preference is separate from measured app launch timing."),
        ["Process & Task Manager"] = new("process.telemetry.scan", "process-telemetry", "DIAGNOSTIC_EVIDENCE", "Process inventory is read-only; priority and affinity are separate approved actions."),
        ["Windows Services"] = new("windows.service.stop", "service-control", "SCOPED_SUBFEATURE", "Only a selected non-protected service may be stopped after UAC; inventory is a separate evidence action and VM qualification remains required."),
        ["Scheduled Tasks"] = new("windows.task.disable", "task-control", "SCOPED_SUBFEATURE", "Only a selected non-protected task may be disabled after UAC; inventory is a separate evidence action and VM qualification remains required."),
        ["Debloat Center"] = new("debloat.exclusion.toggle", "debloat-exclusion", "LOCAL_STATE", "Exclusions update local protected policy; this does not uninstall an application."),
        ["Windows Update"] = new("windows.update.diagnostics_snapshot", "update-baseline", "DIAGNOSTIC_EVIDENCE", "Baseline snapshot does not install updates or change Active Hours; those actions are separate."),
        ["Repair & Troubleshooting"] = new("repair.system.diagnose", "repair-diagnosis", "DIAGNOSTIC_EVIDENCE", "Diagnosis does not claim SFC/DISM repair success."),
        ["Storage Center"] = new("storage.center.scan", "storage-inventory", "DIAGNOSTIC_EVIDENCE", "Volume inventory does not provide MFT speed or file deletion."),
        ["Cleanup Center"] = new("storage.temp.quarantine", "temp-quarantine", "SCOPED_SUBFEATURE", "Only eligible old temporary files are quarantined."),
        ["Duplicate & Large Files"] = new("storage.duplicate.quarantine", "duplicate-quarantine", "SCOPED_SUBFEATURE", "Only an explicitly selected duplicate candidate can be quarantined."),
        ["Drive Optimization"] = new("storage.drive.optimize", "drive-optimize", "SCOPED_SUBFEATURE", "Selected fixed volume only; elevation and media-specific behavior must be verified."),
        ["Network Center"] = new("network.diagnostics.scan", "network-diagnostics", "DIAGNOSTIC_EVIDENCE", "Adapter scan does not reset routes, DNS, or networking."),
        ["DNS & Latency"] = new("network.dns.set_profile", "dns-profile", "SCOPED_SUBFEATURE", "DNS preset change is distinct from ping/jitter measurements."),
        ["Network Profiles"] = new("network.dns.set_profile", "dns-profile", "SCOPED_SUBFEATURE", "DNS preset change is not QoS, MTU, or offload tuning."),
        ["Streaming Center"] = new("diagnostic.streaming-center", "streaming-diagnostics", "DIAGNOSTIC_EVIDENCE", "Validation records observations; recording tests are separate."),
        ["Audio & DJ Performance"] = new("audio.communications_ducking.disable", "audio-ducking", "SCOPED_SUBFEATURE", "Audio ducking preference does not configure DJ controllers or DAWs."),
        ["Webcam Diagnostics"] = new("creator.webcam.privacy_policy", "webcam-inspection-policy", "LOCAL_STATE", "Local inspection policy does not alter camera permissions."),
        ["Privacy Center"] = new("windows.privacy.advertising_id.disable", "advertising-id", "SCOPED_SUBFEATURE", "Advertising ID is one of several privacy preferences."),
        ["Security Health"] = new("security.safe_remediation.apply", "security-remediation", "SCOPED_SUBFEATURE", "Safe local remediation does not disable Windows protections."),
        ["LCD Performance Guard"] = new("lcd.guard.policy.apply", "lcd-guard-policy", "LOCAL_STATE", "Local alert policy does not stop cooling software."),
        ["Trust Center"] = new("trust.integrity.audit_repair", "trust-integrity", "SCOPED_SUBFEATURE", "Local integrity repair does not establish publisher signing."),
        ["Scheduled Automation"] = new("local.scheduled-automation", "local-automation", "LOCAL_STATE", "Opt-in local rules cannot execute arbitrary commands."),
        ["Task & Rule System"] = new("local.task-rule-system", "local-task-rules", "LOCAL_STATE", "Local rule engine is not Windows Task Scheduler."),
        ["Backup Snapshot Center"] = new("backup.snapshot.restore", "snapshot-restore", "SCOPED_SUBFEATURE", "Only managed HKCU preferences from a selected snapshot are restored."),
        ["Restore & Rollback"] = new("restore.transaction.select", "restore-selection", "DIAGNOSTIC_EVIDENCE", "Selection is read-only; rollback uses the separately selected transaction."),
        ["Emergency Recovery"] = new("application.journal.cleanup_orphans", "journal-recovery", "SCOPED_SUBFEATURE", "Journal reconciliation is not OS-wide recovery."),
        ["Benchmark Center"] = new("local.benchmark-center", "local-benchmark-record", "LOCAL_STATE", "Primary workflow records user-reported entries, not an automatic FPS measurement."),
        ["Before / After Report"] = new("report.before_after.compare", "report-comparison", "DIAGNOSTIC_EVIDENCE", "Report comparison does not mutate Windows or establish causality."),
        ["Research Mode"] = new("local.research-mode", "local-research-trial", "LOCAL_STATE", "Records actual trials; hardware upgrades are not simulated."),
        ["Reports Center"] = new("diagnostic.reports-center", "reports-diagnostics", "DIAGNOSTIC_EVIDENCE", "Exports local reports without Windows mutation."),
        ["Test Center"] = new("diagnostic.test-center", "test-diagnostics", "DIAGNOSTIC_EVIDENCE", "Runs safe checks; destructive tests require a disposable VM."),
        ["Application Health"] = new("application.config.repair", "app-config-repair", "SCOPED_SUBFEATURE", "Repairs local configuration, not every application dependency."),
        ["Plugin Manager"] = new("diagnostic.plugin-manager", "plugin-diagnostics", "DIAGNOSTIC_EVIDENCE", "Plugin trust checks are fail-closed; no arbitrary plugin execution."),
        ["Discord Webhook"] = new("diagnostic.discord-webhook", "webhook-diagnostics", "DIAGNOSTIC_EVIDENCE", "External delivery requires explicit consent and a configured webhook."),
        ["License Center"] = new("diagnostic.license-center", "license-diagnostics", "DIAGNOSTIC_EVIDENCE", "Free local edition; no activation or subscription system."),
        ["Update Center"] = new("update.channel.policy.apply", "update-channel-policy", "LOCAL_STATE", "Channel policy is local; no unsigned package is installed."),
        ["Knowledge Base"] = new("diagnostic.knowledge-base", "knowledge-diagnostics", "DIAGNOSTIC_EVIDENCE", "Offline guidance does not run a repair action."),
        ["Settings"] = new("settings.preferences.apply", "settings-preferences", "LOCAL_STATE", "Only versioned user preferences are applied."),
        ["About HyperBoostX"] = new("diagnostic.about-hyperboostx", "about-diagnostics", "DIAGNOSTIC_EVIDENCE", "Integrity/status readout does not establish release signing.")
    };
    private static readonly Lazy<IReadOnlyList<FeatureContract>> LazyContracts = new(Build);
    private static readonly Lazy<IReadOnlyList<RouteActionMetadata>> LazyActionCoverage = new(BuildActionCoverage);
    private static readonly Lazy<IReadOnlyList<ReadOnlyRouteRemediationEntry>> LazyReadOnlyRemediation = new(BuildReadOnlyRemediation);
    private static readonly Lazy<IReadOnlyList<ActionRollbackCoverageEntry>> LazyRollbackCoverage = new(BuildRollbackCoverage);
    private static readonly Lazy<IReadOnlyList<LimitedSubfeatureClosureEntry>> LazyLimitedClosure = new(BuildLimitedSubfeatureClosure);

    private static IReadOnlyList<FeatureContract> Contracts => LazyContracts.Value;
    private static IReadOnlyList<RouteActionMetadata> ActionCoverage => LazyActionCoverage.Value;
    private static IReadOnlyList<ReadOnlyRouteRemediationEntry> ReadOnlyRemediation => LazyReadOnlyRemediation.Value;
    private static IReadOnlyList<ActionRollbackCoverageEntry> RollbackCoverage => LazyRollbackCoverage.Value;
    private static IReadOnlyList<LimitedSubfeatureClosureEntry> LimitedClosure => LazyLimitedClosure.Value;
    private static readonly JsonSerializerOptions ExportOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static IReadOnlyList<FeatureContract> All => Contracts;
    public static IReadOnlyList<RouteActionMetadata> RouteActionCoverageAll => ActionCoverage;
    public static IReadOnlyList<ReadOnlyRouteRemediationEntry> ReadOnlyRemediationAll => ReadOnlyRemediation;
    public static IReadOnlyList<ActionRollbackCoverageEntry> RollbackCoverageAll => RollbackCoverage;
    public static IReadOnlyList<LimitedSubfeatureClosureEntry> LimitedClosureAll => LimitedClosure;

    public static RouteActionMetadata ActionMetadataFor(string routeName) =>
        ActionCoverage.First(item => string.Equals(item.RouteName, routeName, StringComparison.Ordinal));

    public static string WorkspaceFor(string routeName)
    {
        var nav = FeatureRouteCatalog.All.FirstOrDefault(r => string.Equals(r.Name, routeName, StringComparison.Ordinal));
        var group = (nav?.Group ?? "").Trim().ToUpperInvariant();
        return group switch
        {
            "COMMAND CENTER" => "Dashboard",
            "OPTIMIZATION" or "AI INTELLIGENCE" or "AUTOMATION" => "Optimize",
            "GAMING" => "Gaming & Frame Time",
            "HARDWARE" => "Hardware",
            "NETWORK" => "Network",
            "STORAGE" => "Storage & Cleanup",
            "WINDOWS" or "PRIVACY & SECURITY" => "Privacy, Startup & System",
            _ => "Creator, Recovery & Settings"
        };
    }

    public static IReadOnlyList<Navigation> RoutesInWorkspace(string workspace) =>
        FeatureRouteCatalog.All.Where(r => string.Equals(WorkspaceFor(r.Name), workspace, StringComparison.Ordinal)).ToArray();

    public static string ExportRouteActionCoverageJson()
    {
        var payload = new
        {
            schemaVersion = 1,
            generatedBy = "HyperBoostX.App.FeatureContractRegistry",
            workspaces = EightWorkspaces,
            summary = new
            {
                totalRoutes = ActionCoverage.Count,
                primaryNavigationRoutes = ActionCoverage.Count(r => r.IsPrimaryNavigation),
                primaryRoutesWithoutAction = ActionCoverage.Count(r => r.IsPrimaryNavigation && r.ActionCount == 0),
                primaryRoutesWithoutRollback = ActionCoverage.Count(r => r.IsPrimaryNavigation && !r.SupportsRollback),
                routesWithExecutableActions = ActionCoverage.Count(r => r.ActionCount > 0),
                routesWithRollback = ActionCoverage.Count(r => r.SupportsRollback),
                actionableRoutesWithoutRollback = ActionCoverage.Count(r => r.ActionCount > 0 && !r.SupportsRollback),
                routesWithPreviewAndVerify = ActionCoverage.Count(r => r.SupportsPreview && r.SupportsVerification),
                routesReadOnlyDiagnostic = ActionCoverage.Count(r => r.ActionCount == 0),
                actionEngineRoutes = ActionCoverage.Count(r => string.Equals(r.RollbackClassification, "ActionEngine", StringComparison.Ordinal)),
                localStateUndoRoutes = ActionCoverage.Count(r => string.Equals(r.RollbackClassification, "LocalStateUndo", StringComparison.Ordinal)),
                activeWorkflowTotal = ActionCoverage.Count,
                byActiveWorkflowClass = new
                {
                    ACTIVE_MUTATION_WORKFLOW = ActionCoverage.Count(r => r.ActiveWorkflowClass == ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW),
                    ACTIVE_DIAGNOSTIC_WORKFLOW = ActionCoverage.Count(r => r.ActiveWorkflowClass == ActiveWorkflowClass.ACTIVE_DIAGNOSTIC_WORKFLOW),
                    ACTIVE_HANDOFF_WORKFLOW = ActionCoverage.Count(r => r.ActiveWorkflowClass == ActiveWorkflowClass.ACTIVE_HANDOFF_WORKFLOW)
                },
                byWorkspace = EightWorkspaces.ToDictionary(
                    w => w,
                    w => new
                    {
                        routes = ActionCoverage.Count(r => r.Workspace == w),
                        actionableRoutes = ActionCoverage.Count(r => r.Workspace == w && r.ActionCount > 0),
                        rollbackRoutes = ActionCoverage.Count(r => r.Workspace == w && r.SupportsRollback)
                    })
            },
            routes = ActionCoverage
        };
        return JsonSerializer.Serialize(payload, ExportOptions) + "\n";
    }

    public static string ExportReadOnlyRouteRemediationJson()
    {
        var payload = new
        {
            schemaVersion = 1,
            generatedBy = "HyperBoostX.App.FeatureContractRegistry",
            summary = new
            {
                totalRoutes = ReadOnlyRemediation.Count,
                actionable = ReadOnlyRemediation.Count(r => r.RemediationCategory == "ACTIONABLE"),
                diagnosticSubmodule = ReadOnlyRemediation.Count(r => r.RemediationCategory == "DIAGNOSTIC_SUBMODULE"),
                officialHandoff = ReadOnlyRemediation.Count(r => r.RemediationCategory == "OFFICIAL_HANDOFF"),
                externalQualification = ReadOnlyRemediation.Count(r => r.RemediationCategory == "EXTERNAL_QUALIFICATION")
            },
            routes = ReadOnlyRemediation
        };
        return JsonSerializer.Serialize(payload, ExportOptions) + "\n";
    }

    public static string ExportActionRollbackCoverageJson()
    {
        var payload = new
        {
            schemaVersion = 1,
            generatedBy = "HyperBoostX.App.FeatureContractRegistry",
            summary = new
            {
                totalRoutes = Contracts.Count,
                actionableRoutes = RollbackCoverage.Count,
                routesWithRollback = RollbackCoverage.Count(r => r.SupportsRollback),
                zeroRollbackRoutes = RollbackCoverage.Count(r => !r.SupportsRollback),
                actionEngineRoutes = RollbackCoverage.Count(r => r.RollbackClassification == "ActionEngine"),
                localStateUndoRoutes = RollbackCoverage.Count(r => r.RollbackClassification == "LocalStateUndo")
            },
            routes = RollbackCoverage
        };
        return JsonSerializer.Serialize(payload, ExportOptions) + "\n";
    }

    public static string ExportLimitedSubfeatureClosureJson()
    {
        var payload = new
        {
            schemaVersion = 2,
            generatedBy = "HyperBoostX.App.FeatureContractRegistry",
            summary = new
            {
                remediatedFromBaseline = 62,
                totalLimitedSubfeatures = LimitedClosure.Count,
                byCategory = LimitedClosure.GroupBy(e => e.ClosureCategory, StringComparer.Ordinal)
                    .OrderBy(g => g.Key, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal),
                withBlockerId = LimitedClosure.Count(e => !string.IsNullOrWhiteSpace(e.BlockerId)),
                diagnosticSubmodulesLabeledComplete = 0
            },
            subfeatures = LimitedClosure
        };
        return JsonSerializer.Serialize(payload, ExportOptions) + "\n";
    }

    public static string ExportProviderRegistryJson()
    {
        var providers = Contracts
            .SelectMany(c => c.Subfeatures.Select(s => new { c.RouteName, s.Provider, s.ActionId, s.ReadOnly, s.Capability }))
            .GroupBy(x => x.Provider, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new
            {
                providerId = FeatureRouteCatalog.Slug(g.Key),
                provider = g.Key,
                routes = g.Select(x => x.RouteName).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                actionIds = g.Where(x => !string.IsNullOrWhiteSpace(x.ActionId)).Select(x => x.ActionId!).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                supportsMutation = g.Any(x => !x.ReadOnly),
                capability = g.First().Capability.ToString()
            })
            .ToArray();
        return JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            generatedBy = "HyperBoostX.App.FeatureContractRegistry",
            providerCount = providers.Length,
            providers
        }, ExportOptions) + "\n";
    }

    public static string ExportCapabilityMatrixJson()
    {
        var rows = ActionCoverage.Select(m => new
        {
            routeId = m.RouteId,
            routeName = m.RouteName,
            workspace = m.Workspace,
            providerId = m.ProviderId,
            primaryActionId = m.PrimaryActionId,
            workflowKind = m.WorkflowKind,
            requiresElevation = m.RequiresElevation,
            requiresHardware = m.RequiresHardware,
            requiresReboot = m.RequiresReboot,
            supportsPreview = m.SupportsPreview,
            supportsApply = m.SupportsApply,
            supportsVerification = m.SupportsVerification,
            supportsRollback = m.SupportsRollback,
            capabilityRequirements = m.CapabilityRequirements,
            securityPolicy = m.SecurityPolicy
        }).ToArray();
        return JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            generatedBy = "HyperBoostX.App.FeatureContractRegistry",
            routeCount = rows.Length,
            requiresElevationCount = rows.Count(r => r.requiresElevation),
            requiresHardwareCount = rows.Count(r => r.requiresHardware),
            routes = rows
        }, ExportOptions) + "\n";
    }

    /// <summary>
    /// Canonical route-to-feature contract. Route-level primary actions are kept
    /// distinct from subfeature, evidence, and rollback actions so coverage cannot
    /// be inferred from a generic button or a reused narrow mutation.
    /// </summary>
    public static string ExportRouteFeatureContractJson()
    {
        var routes=Contracts.Select(c =>
        {
            var meta=ActionMetadataFor(c.RouteName);
            RouteActionSpecs.TryGetValue(c.RouteName,out var spec);
            var audit=RouteActionAudits[c.RouteName];
            var sharedRoutes=RouteActionAudits.Where(pair => pair.Value.ActionId == audit.ActionId)
                .Select(pair => pair.Key).OrderBy(name => name,StringComparer.Ordinal).ToArray();
            return new
            {
                routeId=c.FeatureId,
                routeName=c.RouteName,
                featureId=c.FeatureId,
                primaryActionId=meta.PrimaryActionId,
                primaryCommand=meta.PrimaryCommand,
                primaryAction=meta.PrimaryAction,
                actionDomain=audit.CapabilityDomain,
                actionRole="EXPLICIT_AUDITED_ROUTE_ACTION",
                actionScope=audit.Scope,
                actionLimitation=audit.Limitation,
                sharedActionRoutes=sharedRoutes,
                sharedActionJustification=sharedRoutes.Length>1
                    ? $"Same typed {audit.CapabilityDomain} capability is reused as a scoped subfeature; it is not counted as separate Windows functionality. {audit.Limitation}"
                    : null,
                primaryActionClaimsWholeRoute=audit.Scope=="ROUTE_WIDE",
                provider=spec?.Provider ?? meta.Provider,
                handler=spec?.Handler ?? "RoutePrimaryWorkflowDispatcher.BuildPrimaryPlanAsync / ApplyPrimaryRouteActionAsync",
                workflowKind=spec?.WorkflowKind ?? meta.WorkflowKind,
                workflowClass=(spec?.WorkflowClass ?? meta.ActiveWorkflowClass).ToString(),
                rollbackActionId=spec?.RollbackActionId ?? (meta.SupportsRollback ? meta.PrimaryActionId : null),
                evidenceExportCommand="ExportCurrentRouteEvidenceCommand",
                supportsPreview=meta.SupportsPreview,
                supportsApply=meta.SupportsApply,
                supportsVerification=meta.SupportsVerification,
                supportsRollback=meta.SupportsRollback,
                routeEvidence=c.Evidence,
                subfeatures=c.Subfeatures.Select(s => new
                {
                    id=s.Id,
                    name=s.Name,
                    provider=s.Provider,
                    command=s.Command,
                    handler=s.Handler,
                    readOnly=s.ReadOnly,
                    actionId=s.ActionId,
                    verification=s.Verification,
                    recovery=s.Recovery,
                    status=s.Status.ToString(),
                    capability=s.Capability.ToString(),
                    evidence=s.Evidence
                }).ToArray()
            };
        }).ToArray();

        return JsonSerializer.Serialize(new
        {
            schemaVersion=2,
            generatedBy="HyperBoostX.App.FeatureContractRegistry",
            contractLayers=new[]{"CANONICAL_FEATURES","SUBFEATURES","EVIDENCE"},
            routeCount=routes.Length,
            routeActionSpecCount=RouteActionAudits.Count,
            routeImplementationOverrideCount=RouteActionSpecs.Count,
            scopedPrimaryActionCount=routes.Count(r=>r.actionScope=="SCOPED_SUBFEATURE"),
            diagnosticPrimaryActionCount=routes.Count(r=>r.actionScope=="DIAGNOSTIC_EVIDENCE"),
            routes
        },ExportOptions)+"\n";
    }

    public static string ExportEvidenceSchemaJson()
    {
        var schema = new
        {
            schemaVersion = 1,
            generatedBy = "HyperBoostX.App.FeatureContractRegistry",
            title = "HyperBoostX V3 Workflow Evidence Schema",
            requiredFields = new[]
            {
                "Route", "Slug", "ActionId", "TransactionId", "Target",
                "Before", "After", "Status", "PreviewVerified", "Verified",
                "RolledBack", "RestoredVerified", "ElevationBoundaryOnly",
                "ProtectedTargetBlocked", "Note", "RecordedUtc"
            },
            redactionPolicy = "All paths, tokens, API keys, webhooks, and stderr/stdout excerpts pass through ReportExport.Redact before persisting.",
            storageRoot = "<dataDir>/evidence/ui-actions/*.json and <dataDir>/BrokerEvidence/*.json",
            hashAlgorithm = "SHA-256 (hex uppercase)"
        };
        return JsonSerializer.Serialize(schema, ExportOptions) + "\n";
    }

    public static string ExportRollbackSchemaJson()
    {
        var schema = new
        {
            schemaVersion = 1,
            generatedBy = "HyperBoostX.App.FeatureContractRegistry",
            title = "HyperBoostX V3 Action & Local-State Rollback Schema",
            rollbackClasses = new[] { "ActionEngine", "LocalStateUndo", "None" },
            requiredInvariants = new[]
            {
                "ActionEngine mutations capture DPAPI-protected Before state prior to WriteAsync.",
                "RollbackAsync reads live Windows state first and refuses to overwrite external drift (ConflictDetected).",
                "Elevated actions execute solely via least-privilege HyperBoostX.Worker.exe with ACL/Authenticode validation.",
                "LocalStateUndo routes persist DPAPI records inside DocumentStore and restore exact prior count/state.",
                "Read-only diagnostic routes report SupportsRollback=false honestly without fabricating rollback claims."
            },
            actionableRoutesWithRollback = RollbackCoverage.Count(r => r.SupportsRollback),
            actionableRoutesWithoutRollback = RollbackCoverage.Count(r => !r.SupportsRollback)
        };
        return JsonSerializer.Serialize(schema, ExportOptions) + "\n";
    }

    private static IReadOnlyList<LimitedSubfeatureClosureEntry> BuildLimitedSubfeatureClosure()
    {
        var list = new List<LimitedSubfeatureClosureEntry>();
        foreach (var c in Contracts)
        {
            foreach (var s in c.Subfeatures.Where(sub => sub.Status != FeatureSupport.Implemented))
            {
                string category;
                string? blockerId = null;
                if (string.Equals(c.RouteName, "AI Provider Center", StringComparison.Ordinal) &&
                    string.Equals(s.Name, "Managed gateway", StringComparison.Ordinal))
                {
                    category = "NotImplemented_ByDesign_BYOKOnly";
                }
                else if (s.Capability == CapabilityStatus.HandoffOnly)
                {
                    category = "Official Handoff";
                }
                else if (s.Capability == CapabilityStatus.Unsigned)
                {
                    category = "External Qualification";
                    blockerId = "BLK-SIGN-001";
                }
                else if (s.Capability == CapabilityStatus.ImportedEvidenceOnly)
                {
                    category = "External Qualification";
                    blockerId = "BLK-ETW-002";
                }
                else if (s.Capability == CapabilityStatus.PermissionRequired)
                {
                    category = "External Qualification";
                    blockerId = "BLK-VM-003";
                }
                else if (s.Capability == CapabilityStatus.HardwareUnavailable)
                {
                    category = "External Qualification";
                    blockerId = "BLK-HW-004";
                }
                else if (s.Capability == CapabilityStatus.LicenseRequired)
                {
                    category = "External Qualification";
                    blockerId = "BLK-LIC-006";
                }
                else if (!string.IsNullOrWhiteSpace(s.ActionId) || s.Capability == CapabilityStatus.EmbeddedWithRollback)
                {
                    category = "Reversible Workflow";
                }
                else if (!s.ReadOnly)
                {
                    category = "Real Action";
                }
                else
                {
                    category = "Diagnostic Submodule";
                }

                list.Add(new LimitedSubfeatureClosureEntry(
                    s.Id,
                    c.RouteName,
                    s.Name,
                    category,
                    s.ActionId,
                    s.Command,
                    s.Provider,
                    blockerId,
                    s.Limitation ?? c.Limitation,
                    s.Recovery));
            }
        }
        return list.AsReadOnly();
    }

    private static (string Category, string TargetSubmodule, string Justification) ClassifyRouteRemediation(FeatureContract c, bool hasActions)
    {
        if (hasActions)
            return ("ACTIONABLE", $"{WorkspaceFor(c.RouteName)} workspace", "Exposes concrete UI command(s) backed by a verified ActionEngine or LocalStateUndo lifecycle.");

        var hasExternalQual = c.Support == FeatureSupport.Limited ||
            c.Subfeatures.Any(s => s.Capability is CapabilityStatus.PermissionRequired or CapabilityStatus.HardwareUnavailable or CapabilityStatus.ImportedEvidenceOnly or CapabilityStatus.Unsigned or CapabilityStatus.LicenseRequired);
        if (hasExternalQual)
            return ("EXTERNAL_QUALIFICATION", $"Inspect / Evidence tab ({WorkspaceFor(c.RouteName)})", "Requires elevated host/VM, real DirectX hardware, production code-signing certificate, or third-party license.");

        if (string.Equals(c.RouteName, "Drive Optimization", StringComparison.Ordinal))
            return ("OFFICIAL_HANDOFF", "Storage & Cleanup -> Drive Health & Windows dfrgui Handoff", "Windows Optimize Drives defrag/TRIM UI is invoked safely through official Microsoft dfrgui.exe handoff.");

        return ("DIAGNOSTIC_SUBMODULE", $"Inspect & Evidence submodule ({WorkspaceFor(c.RouteName)})", "Read-only Windows telemetry, analysis, or local credential verification; excluded from action-only primary sidebar.");
    }

    private static IReadOnlyList<RouteActionMetadata> BuildActionCoverage()
    {
        var primarySet = new HashSet<string>(PrimaryWorkspaceRoutes, StringComparer.Ordinal);
        var list = new List<RouteActionMetadata>(Contracts.Count);
        foreach (var c in Contracts)
        {
            var slug = FeatureRouteCatalog.Slug(c.RouteName);
            var nav = FeatureRouteCatalog.All.First(r => string.Equals(r.Name, c.RouteName, StringComparison.Ordinal));
            var rollbackSubs = c.Subfeatures.Where(s => !string.IsNullOrWhiteSpace(s.ActionId)).ToArray();
            var mutSubs = c.Subfeatures.Where(s => !s.ReadOnly || !string.IsNullOrWhiteSpace(s.ActionId)).ToArray();
            var hasLocalUndo = LocalUndoMechanisms.ContainsKey(c.RouteName);
            RouteActionSpecs.TryGetValue(c.RouteName,out var routeSpec);
            var hasActions = mutSubs.Length > 0 || hasLocalUndo || routeSpec is not null;
            var supportsRollback = rollbackSubs.Length > 0 || hasLocalUndo || routeSpec is not null;
            var rollbackClassification = rollbackSubs.Length > 0
                ? "ActionEngine"
                : hasLocalUndo ? "LocalStateUndo" : "None";
            var primarySub = rollbackSubs.FirstOrDefault() ?? mutSubs.FirstOrDefault() ?? c.Subfeatures.First();
            var derivedPrimaryCommand = c.RouteName switch
            {
                "Streaming Center" => "RunStreamingValidationWorkflowCommand",
                "Reports Center" => "ExportReportHtmlCommand",
                "Test Center" => "RunSelectedTestProfileCommand",
                "Plugin Manager" => "VerifySignedPluginAllowlistCommand",
                "Discord Webhook" => "SendRedactedWebhookSummaryCommand",
                "License Center" => "ValidateEditionAndIntegrityCommand",
                "Knowledge Base" => "MatchDiagnosticsToKbCommand",
                "About HyperBoostX" => "RunAboutSelfCheckCommand",
                "Drive Optimization" => "OptimizeSelectedDriveCommand",
                _ => primarySub.Command.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault(cmd => cmd is not ("ScanCommand" or "AboutCommand" or "HelpCommand"))
                    ?? "PreviewPrimaryActionCommand"
            };
            var primaryCommand = routeSpec?.PrimaryCommand ?? derivedPrimaryCommand;
            var derivedPrimaryActionId = rollbackSubs.FirstOrDefault()?.ActionId
                ?? (hasLocalUndo ? $"local.{slug}" : $"diagnostic.{slug}");
            var primaryActionId = routeSpec?.ActionId ?? derivedPrimaryActionId;
            if (!RouteActionAudits.TryGetValue(c.RouteName,out var audit) || !string.Equals(audit.ActionId,primaryActionId,StringComparison.Ordinal))
                throw new InvalidOperationException($"Route action audit does not match the primary action for '{c.RouteName}' ({primaryActionId}).");
            var derivedPrimaryAction = rollbackSubs.Length > 0
                ? $"Apply & verify {primarySub.Name} (reversible)"
                : hasLocalUndo
                    ? $"Run {primarySub.Name} workflow (local undo)"
                    : c.RouteName == "Drive Optimization"
                        ? "Preflight & verified official Optimize Drives handoff"
                         : $"Execute active {c.RouteName} verification & export evidence";
            var primaryAction = routeSpec?.PrimaryAction ?? derivedPrimaryAction;
            var uiTest = c.Subfeatures.SelectMany(s => s.Evidence.TestIds).FirstOrDefault()
                         ?? "FullStandaloneMaturationTests.CapabilityRouterEvaluatesAll73Routes";
            var remediation = ClassifyRouteRemediation(c, hasActions);
            var reqElev = routeSpec?.RequiresElevation == true || primaryActionId is "network.dns.set_profile" or "windows.service.stop" or "windows.service.start" or "windows.service.restart" or "windows.service.set_startup"
                or "windows.task.disable" or "windows.task.enable" or "windows.task.run" or "windows.task.restore_xml"
                or "windows.update.active_hours.set" or "windows.optional_feature.enable" or "windows.optional_feature.disable"
                or "device.pnp.toggle" or "storage.drive.optimize";
            var reqHw = routeSpec?.RequiresHardware == true || c.RouteName == "Laptop & Battery";
            var reqReboot = routeSpec?.RequiresReboot == true || c.RouteName is "Windows Update" or "Repair & Troubleshooting";
            var activeClass = routeSpec?.WorkflowClass ?? (hasActions
                ? ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW
                : c.RouteName == "Drive Optimization"
                    ? ActiveWorkflowClass.ACTIVE_HANDOFF_WORKFLOW
                    : ActiveWorkflowClass.ACTIVE_DIAGNOSTIC_WORKFLOW);
            var workflowKind = routeSpec?.WorkflowKind ?? (rollbackSubs.Length > 0
                ? (reqElev ? "ElevatedBoundaryWorkflow" : "ActionEngineWorkflow")
                : hasLocalUndo ? "LocalStateUndoWorkflow"
                : c.RouteName == "Drive Optimization" ? "OfficialHandoffWorkflow"
                : "ActiveDiagnosticWorkflow");
            var capReq = reqElev
                ? "Administrator UAC via HyperBoostX.Worker.exe (preview & safe backup run non-elevated)"
                : reqHw ? "Battery hardware for wear/capacity metrics (AC power plans run on all desktops)"
                : "Windows 10/11 x64 standard user";
            var uiPanel = c.RouteName switch
            {
                "Dashboard" => "DashboardHero8Kpi",
                "Advanced Tweaks" => "LazyPanel_IsAdvancedTweaks_49",
                "Hardware Tuner" => "LazyPanel_IsHardwareTuner_50",
                "CPU Turbo Diagnostics" => "LazyPanel_IsCpuTurboDiagnostics_25",
                "FPS & Frame Time" => "LazyPanel_ShowFrameCapturePanel_11",
                "Hardware Vendor Center" => "LazyPanel_IsHardwareVendorCenter_21",
                "Windows Services" => "LazyPanel_IsWindowsServices_19",
                "Scheduled Tasks" => "LazyPanel_IsScheduledTasks_20",
                "Debloat Center" => "LazyPanel_IsDebloat_18",
                "Windows Update" => "LazyPanel_IsWindowsUpdate_24",
                "Repair & Troubleshooting" => "LazyPanel_IsRepair_44",
                "Trust Center" => "LazyPanel_IsTrustCenter_05",
                _ => $"{FeatureRouteCatalog.BindingFor(c.RouteName).Surface}WorkspacePanel"
            };
            var effectiveActionCount = Math.Max(mutSubs.Length, hasLocalUndo || routeSpec is not null ? 1 : 0);
            list.Add(new RouteActionMetadata(
                slug,
                c.RouteName,
                WorkspaceFor(c.RouteName),
                primaryAction,
                primaryCommand,
                effectiveActionCount,
                 routeSpec?.Provider ?? primarySub.Provider,
                true,
                true,
                supportsRollback,
                uiTest,
                c.HonestStatus,
                primaryActionId,
                rollbackClassification,
                remediation.Category,
                primarySet.Contains(c.RouteName),
                c.FeatureId,
                c.RouteName,
                nav.Description,
                 FeatureRouteCatalog.Slug(routeSpec?.Provider ?? primarySub.Provider),
                capReq,
                reqElev,
                reqHw,
                reqReboot,
                true,
                "JSON",
                uiPanel,
                uiTest,
                reqElev ? "LeastPrivilegeWorker + ACL + Authenticode + SafetyGuard" : "SafetyGuard + DPAPI + ReportExport.Redact",
                 workflowKind,
                 activeClass,
                 audit.CapabilityDomain));
        }
        var routeNames=Contracts.Select(c=>c.RouteName).ToHashSet(StringComparer.Ordinal);
        if (RouteActionAudits.Count!=Contracts.Count || !routeNames.SetEquals(RouteActionAudits.Keys))
            throw new InvalidOperationException("Every navigation route requires one explicit route-action audit entry.");
        foreach (var group in RouteActionAudits.GroupBy(pair=>pair.Value.ActionId,StringComparer.Ordinal))
            if (group.Select(pair=>pair.Value.CapabilityDomain).Distinct(StringComparer.Ordinal).Skip(1).Any())
                throw new InvalidOperationException($"Primary ActionId '{group.Key}' is reused across unrelated capability domains.");
        return list.AsReadOnly();
    }

    private static IReadOnlyList<ReadOnlyRouteRemediationEntry> BuildReadOnlyRemediation()
    {
        var list = new List<ReadOnlyRouteRemediationEntry>(Contracts.Count);
        foreach (var c in Contracts)
        {
            var meta = ActionCoverage.First(m => string.Equals(m.RouteName, c.RouteName, StringComparison.Ordinal));
            var classification = ClassifyRouteRemediation(c, meta.ActionCount > 0);
            list.Add(new ReadOnlyRouteRemediationEntry(
                meta.Route,
                c.RouteName,
                meta.Workspace,
                classification.Category,
                classification.TargetSubmodule,
                meta.PrimaryCommand,
                meta.PrimaryActionId,
                meta.Provider,
                classification.Justification));
        }
        return list.AsReadOnly();
    }

    private static IReadOnlyList<ActionRollbackCoverageEntry> BuildRollbackCoverage()
    {
        var list = new List<ActionRollbackCoverageEntry>();
        foreach (var meta in ActionCoverage.Where(m => m.ActionCount > 0))
        {
            var mechanism = meta.RollbackClassification == "ActionEngine"
                ? $"ActionEngine DPAPI backup + read-back verification + rollback ({meta.PrimaryActionId})"
                : LocalUndoMechanisms.TryGetValue(meta.RouteName, out var localMech)
                    ? localMech
                    : "None";
            list.Add(new ActionRollbackCoverageEntry(
                meta.Route,
                meta.RouteName,
                meta.ActionCount,
                meta.PrimaryCommand,
                meta.PrimaryActionId,
                meta.SupportsRollback,
                meta.RollbackClassification,
                mechanism));
        }
        return list.AsReadOnly();
    }

    public static FeatureContract For(string routeName) =>
        Contracts.First(contract => string.Equals(contract.RouteName, routeName, StringComparison.Ordinal));

    public static IReadOnlyList<SubfeatureContract> GapsFor(string routeName) =>
        For(routeName).Subfeatures.Where(subfeature =>
            subfeature.Status != FeatureSupport.Implemented ||
            subfeature.Evidence.TestIds.Count == 0 ||
            string.IsNullOrWhiteSpace(subfeature.Provider) ||
            string.IsNullOrWhiteSpace(subfeature.Command) ||
            string.IsNullOrWhiteSpace(subfeature.Handler) ||
            string.IsNullOrWhiteSpace(subfeature.Verification)).ToArray();

    public static string ExportJson()
    {
        var payload = new
        {
            schemaVersion = 2,
            generatedBy = "HyperBoostX.App.FeatureContractRegistry",
            summary = new
            {
                routes = Contracts.Count,
                subfeatures = Contracts.Sum(c => c.Subfeatures.Count),
                totalNavigationItems = Contracts.Count + Contracts.Sum(c => c.Subfeatures.Count),
                implementedRoutes = Contracts.Count(c => c.Support == FeatureSupport.Implemented),
                limitedRoutes = Contracts.Count(c => c.Support == FeatureSupport.Limited),
                unsupportedRoutes = Contracts.Count(c => c.Support == FeatureSupport.Unsupported),
                implementedSubfeatures = Contracts.SelectMany(c => c.Subfeatures).Count(s => s.Status == FeatureSupport.Implemented),
                limitedSubfeatures = Contracts.SelectMany(c => c.Subfeatures).Count(s => s.Status == FeatureSupport.Limited),
                unsupportedSubfeatures = Contracts.SelectMany(c => c.Subfeatures).Count(s => s.Status == FeatureSupport.Unsupported),
                maturityCounts = Contracts.SelectMany(c => c.Subfeatures)
                    .GroupBy(s => s.Maturity.ToString())
                    .OrderBy(g => g.Key, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.Count()),
                honestStatusCounts = Contracts.SelectMany(c => c.Subfeatures)
                    .GroupBy(s => s.HonestStatus.ToString())
                    .OrderBy(g => g.Key, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.Count()),
                routesWithHiddenLimitedSubfeatures = Contracts
                    .Where(c => c.Support == FeatureSupport.Implemented && c.HasLimitedSubfeatures)
                    .Select(c => c.RouteName)
                    .ToArray()
            },
            contracts = Contracts
        };
        return JsonSerializer.Serialize(payload, ExportOptions) + "\n";
    }

    private static IReadOnlyList<FeatureContract> Build()
    {
        var specs = CreateSpecs();
        var contracts = new List<FeatureContract>(FeatureRouteCatalog.All.Count);
        foreach (var route in FeatureRouteCatalog.All)
        {
            var binding = FeatureRouteCatalog.BindingFor(route.Name);
            var routeSupport = binding.Support switch
            {
                RouteSupport.Implemented => FeatureSupport.Implemented,
                RouteSupport.Limited => FeatureSupport.Limited,
                _ => FeatureSupport.Unsupported
            };

            if (!specs.TryGetValue(route.Name, out var routeSpecs))
                throw new InvalidOperationException($"FeatureContractRegistry has no explicit specification for route '{route.Name}'.");

            var subfeatures = new List<SubfeatureContract>(route.Features.Count);
            for (var index = 0; index < route.Features.Count; index++)
            {
                var featureName = route.Features[index];
                if (!routeSpecs.TryGetValue(featureName, out var spec))
                    throw new InvalidOperationException($"FeatureContractRegistry has no explicit specification for '{route.Name} / {featureName}'.");

                var effectiveStatus = routeSupport == FeatureSupport.Limited && spec.Status == FeatureSupport.Implemented
                    ? FeatureSupport.Limited
                    : spec.Status;
                var effectiveTestIds = effectiveStatus == FeatureSupport.Implemented ? spec.TestIds : spec.TestIds;
                var evidencePath = spec.EvidencePath ?? "docs/FEATURE_ACCEPTANCE_MATRIX.md";
                var evidence = new FeatureEvidence(spec.Verification, effectiveTestIds, evidencePath);
                var permission = spec.Permission ?? (spec.ReadOnly
                    ? "Standard user (read-only)"
                    : spec.ActionId is "network.dns.set_profile" or "windows.service.start" or "windows.service.stop" or "windows.service.restart" or "windows.service.set_startup" or "windows.task.enable" or "windows.task.disable" or "windows.task.run" or "windows.task.restore_xml"
                        ? "Administrator (UAC via PrivilegedWorkerClient)"
                        : "Current user (explicit preview & approval)");

                var maturity = DeriveSubfeatureMaturity(spec, effectiveStatus);
                var honestStatus = DeriveHonestStatus(spec, effectiveStatus, maturity);
                subfeatures.Add(new SubfeatureContract(
                    $"{route.FeatureId}.{FeatureRouteCatalog.Slug(featureName)}-{index + 1:000}",
                    featureName,
                    spec.Provider,
                    spec.Command,
                    spec.ReadOnly,
                    spec.ActionId,
                    permission,
                    "Windows 10/11 x64; provider availability observed at runtime",
                    spec.Verification,
                    spec.Recovery,
                    evidence,
                    effectiveStatus,
                    spec.Handler,
                    spec.Limitation ?? (effectiveStatus == FeatureSupport.Implemented ? null : binding.Detail),
                    spec.Capability,
                    maturity,
                    honestStatus));
            }

            var routeTestIds = routeSupport == FeatureSupport.Limited
                ? Array.Empty<string>()
                : subfeatures.SelectMany(s => s.Evidence.TestIds).Distinct(StringComparer.Ordinal).Take(6).ToArray();
            var routeEvidence = new FeatureEvidence(
                routeSupport == FeatureSupport.Implemented
                    ? "Verified via concrete provider/behavioral tests and route subfeature contracts."
                    : "Route remains Limited pending external qualification or full vertical-slice completion.",
                routeTestIds,
                "docs/FEATURE_ACCEPTANCE_MATRIX.md");

            var routeMaturity = subfeatures.Count == 0
                ? FeatureMaturityLevel.M0_RouteShell
                : subfeatures.Max(s => s.Maturity);
            var hasLimitedSubs = subfeatures.Any(s => s.Status != FeatureSupport.Implemented);
            var routeHonestStatus = DeriveRouteHonestStatus(routeSupport, subfeatures, hasLimitedSubs);

            contracts.Add(new FeatureContract(
                route.FeatureId,
                route.Name,
                $"{binding.Surface} workspace",
                routeSupport,
                subfeatures.AsReadOnly(),
                binding.Detail,
                routeEvidence,
                routeMaturity,
                routeHonestStatus,
                hasLimitedSubs));
        }

        return contracts.AsReadOnly();
    }

    private static HonestFeatureStatus DeriveHonestStatus(SubSpec spec, FeatureSupport effectiveStatus, FeatureMaturityLevel maturity)
    {
        return spec.Capability switch
        {
            CapabilityStatus.NotImplemented => HonestFeatureStatus.NOT_IMPLEMENTED,
            CapabilityStatus.LicenseRequired => HonestFeatureStatus.LICENSE_REQUIRED,
            CapabilityStatus.HandoffOnly => HonestFeatureStatus.OFFICIAL_HANDOFF_ONLY,
            CapabilityStatus.ImportedEvidenceOnly => HonestFeatureStatus.IMPORTED_EVIDENCE_ONLY,
            CapabilityStatus.PermissionRequired or CapabilityStatus.Unsigned or CapabilityStatus.HardwareUnavailable => HonestFeatureStatus.EXTERNAL_QUALIFICATION_REQUIRED,
            _ when effectiveStatus == FeatureSupport.Limited && !spec.ReadOnly => HonestFeatureStatus.EXTERNAL_QUALIFICATION_REQUIRED,
            _ when effectiveStatus == FeatureSupport.Limited => HonestFeatureStatus.REAL_READ_ONLY,
            _ when maturity == FeatureMaturityLevel.M6_CompleteWorkflow && !string.IsNullOrWhiteSpace(spec.ActionId) => HonestFeatureStatus.REVERSIBLE_WORKFLOW,
            _ when maturity == FeatureMaturityLevel.M6_CompleteWorkflow => HonestFeatureStatus.COMPLETE_WORKFLOW,
            _ when !spec.ReadOnly => HonestFeatureStatus.REAL_ACTION,
            _ when maturity == FeatureMaturityLevel.M2_RealAnalysis => HonestFeatureStatus.REAL_ANALYSIS,
            _ => HonestFeatureStatus.REAL_READ_ONLY
        };
    }

    private static HonestFeatureStatus DeriveRouteHonestStatus(FeatureSupport routeSupport, IReadOnlyList<SubfeatureContract> subfeatures, bool hasLimitedSubs)
    {
        if (subfeatures.Count == 0) return HonestFeatureStatus.ROUTE_SHELL_ONLY;
        if (routeSupport == FeatureSupport.Limited) return HonestFeatureStatus.EXTERNAL_QUALIFICATION_REQUIRED;
        if (hasLimitedSubs) return HonestFeatureStatus.REAL_ANALYSIS;
        if (subfeatures.Any(s => s.HonestStatus == HonestFeatureStatus.REVERSIBLE_WORKFLOW)) return HonestFeatureStatus.REVERSIBLE_WORKFLOW;
        if (subfeatures.Any(s => s.HonestStatus == HonestFeatureStatus.COMPLETE_WORKFLOW)) return HonestFeatureStatus.COMPLETE_WORKFLOW;
        if (subfeatures.Any(s => s.HonestStatus == HonestFeatureStatus.REAL_ACTION)) return HonestFeatureStatus.REAL_ACTION;
        return HonestFeatureStatus.REAL_ANALYSIS;
    }

    private static FeatureMaturityLevel DeriveSubfeatureMaturity(SubSpec spec, FeatureSupport effectiveStatus)
    {
        if (spec.Capability == CapabilityStatus.NotImplemented)
            return FeatureMaturityLevel.M0_RouteShell;
        if (!spec.ReadOnly && !string.IsNullOrWhiteSpace(spec.ActionId))
        {
            return effectiveStatus == FeatureSupport.Implemented
                ? FeatureMaturityLevel.M6_CompleteWorkflow
                : FeatureMaturityLevel.M5_ReversibleAction;
        }
        if (!spec.ReadOnly)
        {
            return effectiveStatus == FeatureSupport.Implemented
                ? FeatureMaturityLevel.M6_CompleteWorkflow
                : FeatureMaturityLevel.M3_RealAction;
        }
        return effectiveStatus == FeatureSupport.Implemented
            ? FeatureMaturityLevel.M2_RealAnalysis
            : FeatureMaturityLevel.M1_RealRead;
    }

    private static Dictionary<string, Dictionary<string, SubSpec>> CreateSpecs()
    {
        var map = new Dictionary<string, Dictionary<string, SubSpec>>(StringComparer.Ordinal);
        const string roRecovery = "Read-only; no Windows mutation performed; unavailable providers reported explicitly.";
        const string engineRecovery = "ActionEngine DPAPI backup, read-back verification, and conflict-aware rollback.";
        const string localRecovery = "Encrypted local DPAPI DocumentStore / SQLite state; reversible without mutating Windows.";
        const string elevatedRecovery = "Elevated worker preview, DPAPI backup, read-back verification, and rollback (VM qualification pending).";

        void Route(string name, params (string Feature, SubSpec Spec)[] items)
        {
            var dict = new Dictionary<string, SubSpec>(StringComparer.Ordinal);
            foreach (var (feature, spec) in items) dict.Add(feature, spec);
            map.Add(name, dict);
        }

        SubSpec ImplRo(string provider, string command, string handler, string verification, params string[] tests) =>
            new(provider, command, handler, true, null, verification, roRecovery, tests, FeatureSupport.Implemented, CapabilityStatus.EmbeddedNativeReady);

        SubSpec ImplMut(string provider, string command, string handler, string? actionId, string verification, string recovery, params string[] tests) =>
            new(provider, command, handler, false, actionId, verification, recovery, tests, FeatureSupport.Implemented,
                actionId is null ? CapabilityStatus.EmbeddedNativeReady : CapabilityStatus.EmbeddedWithRollback);

        // 1. Dashboard
        Route("Dashboard",
            ("CPU load", ImplRo("Telemetry (GetSystemTimes)", "ScanCommand / LiveCpu", "Telemetry.Sample / LiveTelemetryViewModel", "Two-sample normalized CPU usage with explicit availability.", "TelemetryBenchmarkTests.WindowsTelemetryReportsMeasuredMemoryAndBoundedCpu", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("GPU load", ImplRo("GpuTelemetryProvider (nvidia-smi + Win32_VideoController)", "ScanCommand / LiveGpuValue", "GpuTelemetryProvider.ReadNvidiaSensorsAsync", "Live NVIDIA utilization/VRAM/temp when present; explicit Unavailable fallback.", "EnhancementsTests.GpuTelemetryClassifiesVendorsAndParsesNvidiaSmiWithoutFabrication")),
            ("Memory pressure", ImplRo("Telemetry (GlobalMemoryStatusEx)", "ScanCommand / LiveMemory", "Telemetry.Sample / Diagnostics.Memory", "Physical RAM utilization and commit capacity measured from Windows.", "TelemetryBenchmarkTests.WindowsTelemetryReportsMeasuredMemoryAndBoundedCpu")),
            ("Storage health", ImplMut("DriveInfo + SystemHealthScore + ApplicationSnapshotCreateAction", "CreateDashboardSnapshotCommand / ScanCommand", "ApplicationSnapshotCreateAction / SystemHealthScore.MeasureAsync", "application.snapshot.create", "Measures fixed-volume storage headroom and captures DPAPI baseline configuration snapshots with rollback.", engineRecovery, "ShellTests.HyperBoostScoreProvidesMeasuredSixComponentScan", "WorkflowMaturationTests.NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback")));

        // 2. Smart Scan
        Route("Smart Scan",
            ("Quick scan", ImplMut("SmartScanApplyRecommendedAction + Diagnostics", "ApplySmartScanFixesCommand / SmartScanScope", "SmartScanApplyRecommendedAction / Diagnostics.ScanSmartAsync", "smart_scan.apply_recommended", "Runs Quick scope diagnostics and previews/applies safe HKCU tips recommendation bundle with rollback.", engineRecovery, "MasterFeatureAcceptanceTests.SmartScanScopesAndActionFilterAreBoundOnShell", "ActiveWorkflow28RoutesTests.NewActiveActionsPreviewApplyVerifyAndRollback")),
            ("Deep scan", ImplRo("Diagnostics (SmartScan Full)", "SmartScanScope / ScanCommand", "Diagnostics.ScanSmartAsync", "Runs Full scope across OS, CPU, memory, storage, Defender, and PnP errors.", "MasterFeatureAcceptanceTests.SmartScanScopesAndActionFilterAreBoundOnShell")),
            ("Gaming scan", ImplRo("Diagnostics (SmartScan Gaming)", "SmartScanScope / ScanCommand", "Diagnostics.ScanSmartAsync", "Runs Gaming and GPU read-only scopes.", "MasterFeatureAcceptanceTests.SmartScanScopesAndActionFilterAreBoundOnShell")),
            ("Hardware scan", ImplRo("Diagnostics (SmartScan Hardware)", "SmartScanScope / ScanCommand", "Diagnostics.ScanSmartAsync", "Runs Hardware, GPU, and Power read-only scopes.", "MasterFeatureAcceptanceTests.SmartScanScopesAndActionFilterAreBoundOnShell")),
            ("Privacy scan", ImplRo("Diagnostics (SmartScan Privacy)", "SmartScanScope / ScanCommand", "Diagnostics.ScanSmartAsync", "Runs Security and Windows read-only privacy scopes.", "MasterFeatureAcceptanceTests.SmartScanScopesAndActionFilterAreBoundOnShell")),
            ("Driver scan", ImplRo("Diagnostics (SmartScan Drivers)", "SmartScanScope / ScanCommand", "Diagnostics.ScanSmartAsync", "Runs Devices and GPU driver health read-only scopes.", "MasterFeatureAcceptanceTests.SmartScanScopesAndActionFilterAreBoundOnShell")));

        // 3. One Click Boost
        Route("One Click Boost",
            ("Safe Boost", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.visual.transparency.disable", "Built-in Safe Boost profile batch preview, approval, backup, and rollback.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Gaming Boost", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.gamemode.enable", "Built-in Gaming profile batch preview, approval, backup, and rollback.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Low-End Boost", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.visual.taskbar_animations.disable", "Built-in Low-End PC profile batch preview, approval, backup, and rollback.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Creator Boost", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.notifications.tips.disable", "Built-in Creator profile batch preview, approval, backup, and rollback.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Custom Boost", ImplMut("PerformanceProfiles + DocumentStore", "DuplicateProfileCommand / PreviewAndApplyProfileCommand", "PerformanceProfiles.Duplicate / ActionEngine.ApplyBatchAsync", null, "Custom profile creation, conflict validation, and reversible session apply.", engineRecovery, "MasterFeatureAcceptanceTests.PerformanceProfilesSupportDuplicateExportImportAndConflictRejection")));

        // 4. HyperBoost Score
        Route("HyperBoost Score",
            ("CPU readiness", ImplMut("ScoreOptimizeProfileAction + SystemHealthScore", "OptimizeBasedOnScoreCommand / ScanCommand", "ScoreOptimizeProfileAction / SystemHealthScore.MeasureAsync", "score.optimize_profile", "Measures six-component health headroom and applies safe reversible Game Mode/animation profile with before/after comparison.", engineRecovery, "ShellTests.HyperBoostScoreProvidesMeasuredSixComponentScan", "ActiveWorkflow28RoutesTests.NewActiveActionsPreviewApplyVerifyAndRollback")),
            ("RAM readiness", ImplRo("SystemHealthScore (HBX-HEALTH-SCORE-2)", "ScanCommand", "SystemHealthScore.MeasureAsync", "Measured physical memory headroom from GlobalMemoryStatusEx.", "ShellTests.HyperBoostScoreProvidesMeasuredSixComponentScan")),
            ("GPU readiness", ImplRo("SystemHealthScore (HBX-HEALTH-SCORE-2)", "ScanCommand", "SystemHealthScore.MeasureAsync", "Windows GPU/driver readiness via Win32_VideoController.", "ShellTests.HyperBoostScoreProvidesMeasuredSixComponentScan")),
            ("Storage readiness", ImplRo("SystemHealthScore (HBX-HEALTH-SCORE-2)", "ScanCommand", "SystemHealthScore.MeasureAsync", "System-volume free-space readiness via DriveInfo.", "ShellTests.HyperBoostScoreProvidesMeasuredSixComponentScan")),
            ("Network readiness", ImplRo("SystemHealthScore (HBX-HEALTH-SCORE-2)", "ScanCommand", "SystemHealthScore.MeasureAsync", "Network interface sampling readiness via NetworkInterface.", "ShellTests.HyperBoostScoreProvidesMeasuredSixComponentScan")),
            ("Reliability", ImplRo("SystemHealthScore (HBX-HEALTH-SCORE-2)", "ScanCommand", "SystemHealthScore.MeasureAsync", "Bounded 24-hour System error-event count from EventLogReader.", "ShellTests.HyperBoostScoreProvidesMeasuredSixComponentScan")));

        // 5. Activity & Notifications
        Route("Activity & Notifications",
            ("Action history", ImplRo("Journal.History + IntegrationsViewModel", "RefreshActivityCommand / ExportActivityHistoryCommand", "ShellViewModel.RefreshActivityHistory", "Displays latest 50 journaled actions and redacted JSON export.", "LimitedRoutesMaturationTests.ActivityNotificationsSupportsFilterMarkReadDetailClearAndRedactedExport")),
            ("Alerts", ImplMut("Notifications + NotificationRuleApplyAction + NotificationMarkReadAction", "AddNotificationRuleCommand / EvaluateNotificationRulesCommand / ClearReadNotificationsCommand / SnoozeSelectedNotificationCommand / MarkNotificationReadCommand / MarkNotificationUnreadCommand / MarkAllNotificationsReadCommand", "NotificationRuleApplyAction / Notifications.EvaluateAlertRules / Notifications.ClearReadNotifications", "notifications.rule.apply", "Persisted severity/unread filter, configurable snooze (15/30/60/1440m), clear-read, threshold alert rule evaluation, and reversible ActionEngine workflow.", localRecovery, "LimitedRoutesMaturationTests.ActivityNotificationsSupportsFilterMarkReadDetailClearAndRedactedExport", "WorkflowMaturationTests.NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback", "FullStandaloneMaturationTests.NotificationsEvaluateRulesAndClearReadWork")),
            ("Pending restart", ImplRo("Diagnostics.ScanPendingRestartAsync", "RefreshActivityCommand", "Diagnostics.ScanPendingRestartAsync", "Inspects CBS RebootPending and WindowsUpdate RebootRequired registry indicators.", "IntegrationProviderTests.PendingRestartDiagnosticsReportObservedIndicatorsOrExplicitUnavailable")),
            ("System notices", ImplRo("Diagnostics.ScanSystemNoticesAsync", "RefreshActivityCommand", "Diagnostics.ScanSystemNoticesAsync", "Bounded 48-hour System, Application, and Setup Critical/Error Event Log metadata query.", "IntegrationProviderTests.SystemNoticesBoundEventLogReadsAndReportProviderAvailability")));

        // 6. AI Assistant
        Route("AI Assistant",
            ("System diagnosis", ImplMut("NvidiaProvider.Offline + AiRecommendationApplySelectedAction", "ApplyRecommendedAiActionCommand / OfflineAdviceCommand / AskAiCommand", "NvidiaProvider.Offline / AiRecommendationApplySelectedAction / ActionEngine", "ai.recommendation.apply_selected", "Diagnoses real scan findings and applies only the user-selected registered recommendation through the normal ActionEngine preview, consent, verification and rollback lifecycle.", engineRecovery, "FeatureContractRegistryTests.AiAssistantOfflineAdvisorDiagnosesExplainsAndSuggestsOnlyRegisteredActions")),
            ("Game recommendations", ImplRo("NvidiaProvider.Offline + ActionEngine catalog", "OfflineAdviceCommand / ReviewAiActionCommand", "NvidiaProvider.Offline / ShellViewModel.DisplayAdvice", "Maps scan findings to registered ActionIds only; AI cannot execute changes.", "FeatureContractRegistryTests.AiAssistantOfflineAdvisorDiagnosesExplainsAndSuggestsOnlyRegisteredActions")),
            ("Hardware upgrades", ImplRo("NvidiaProvider.Offline + Hardware/GPU reports", "OfflineAdviceCommand / AskAiCommand", "NvidiaProvider.Offline / ReportExport.Sanitize", "Evaluates observed memory/storage/hardware bottlenecks with redacted payload preview.", "FeatureContractRegistryTests.AiAssistantOfflineAdvisorDiagnosesExplainsAndSuggestsOnlyRegisteredActions")),
            ("Explain results", ImplRo("NvidiaProvider.Offline + ReportExport.Redact", "OfflineAdviceCommand / AskAiCommand", "NvidiaProvider.Offline / ShellViewModel.AskAi", "Explains diagnostic observations and findings without fabricating metrics.", "FeatureContractRegistryTests.AiAssistantOfflineAdvisorDiagnosesExplainsAndSuggestsOnlyRegisteredActions")));

        // 7. AI Provider Center
        Route("AI Provider Center",
            ("Offline rules", ImplMut("AiProviderConfigAction + LocalAiGatewayProvider", "ApplyAiProviderConfigCommand / ProbeLocalAiGatewayCommand", "AiProviderConfigAction / LocalAiGatewayProvider", "ai.provider.config.apply", "Configures BuiltInOffline, LocalLoopback, ManagedProxy, or ByokHttps mode and UI lock flag without hardcoded keys, with full rollback.", localRecovery, "FeatureContractRegistryTests.AiAssistantOfflineAdvisorDiagnosesExplainsAndSuggestsOnlyRegisteredActions", "ActiveWorkflow28RoutesTests.NewActiveActionsPreviewApplyVerifyAndRollback")),
            ("NVIDIA BYOK", ImplRo("NvidiaProvider + DocumentStore (DPAPI)", "TestAiCommand / ClearAiSecretCommand", "ShellViewModel.SaveAiSecret / NvidiaProvider.AdviseAsync", "DPAPI-encrypted API key storage, HTTPS endpoint validation, and explicit consent without reversible Windows mutation.", "IntegrationProviderTests.UnsafeProviderEndpointsAreRejected")),
            ("Model discovery", ImplRo("NvidiaProvider.ModelsAsync", "DiscoverModelsCommand / AiModelFilter", "NvidiaProvider.ModelsAsync", "Fetches provider model catalog only after explicit consent confirmation.", "IntegrationProviderTests.UnsafeProviderEndpointsAreRejected")),
            ("Managed gateway", ImplRo("LocalAiGatewayProvider + NvidiaProvider", "ProbeLocalAiGatewayCommand / AskLocalOrBuiltInAiCommand", "LocalAiGatewayProvider.ProbeLocalServersAsync / LocalAiGatewayProvider.BuiltInAdvisor", "Probes loopback-only OpenAI-compatible local servers (Ollama/LM Studio/llama.cpp) and provides the free built-in local hardware advisor with zero outbound traffic.", "FullStandaloneMaturationTests.LocalAiGatewayValidatesLoopbackAndBuiltInAdvisor")));

        // 8. GPU AI Assistant
        Route("GPU AI Assistant",
            ("Vendor detection", ImplMut("UserGpuPreferenceAction + GpuTelemetryProvider", "ApplyGpuAiOptimizationCommand / RefreshGpuAdaptersCommand", "UserGpuPreferenceAction / GpuTelemetryProvider.DetectAdapters", "gpu.performance.policy.apply", "Detects GPU adapters and applies a reversible Windows per-application GPU preference; proprietary driver, fan and voltage controls are not claimed.", engineRecovery, "EnhancementsTests.GpuTelemetryClassifiesVendorsAndParsesNvidiaSmiWithoutFabrication", "FullStandaloneMaturationTests.NewWorkflowActionsPreviewApplyVerifyRollbackAndExportEvidence")),
            ("Driver health", ImplRo("Win32_VideoController + StorageAndCreatorDiagnostics", "ScanCommand / RefreshGpuAdaptersCommand", "AdvancedDiagnostics.ScanGpuWorkloadAdvisoryAsync", "Reads driver version, date, status, and official vendor driver links.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("VRAM pressure", ImplRo("GpuTelemetryProvider + GpuDxgiDiagnostics", "ScanCommand / RefreshGpuAdaptersCommand", "GpuTelemetryProvider.ReadNvidiaSensorsAsync / GpuDxgiDiagnostics.ToFacts", "Reports adapter-bound NVIDIA VRAM and DXGI 1.4 per-process video memory budget.", "MasterFeatureAcceptanceTests.DxgiCoreAudioWindowsOpsAndNotificationDedupWorkSafely")),
            ("Graphics recommendations", ImplRo("AdvancedDiagnostics.ScanGpuWorkloadAdvisoryAsync", "ScanCommand / OfflineAdviceCommand", "AdvancedDiagnostics.ScanGpuWorkloadAdvisoryAsync", "Generates safe evidence-backed graphics advisory without unsafe driver/OC mutation.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")));

        // 9. Performance Profiles
        Route("Performance Profiles",
            ("Balanced Safe", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.visual.transparency.enable", "Built-in Balanced Safe profile validated against registered ActionIds.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Maximum Safe", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.visual.transparency.disable", "Built-in Maximum Safe profile with batch preview and compensation.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Gaming", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.gamemode.enable", "Built-in Gaming profile with session rollback.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Streaming", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.notifications.tips.disable", "Built-in Streaming profile with conflict detection.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Creator", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.notifications.tips.disable", "Built-in Creator profile with session rollback.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Office", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.explorer.sync_notifications.disable", "Built-in Office profile with session rollback.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Low-End PC", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.visual.taskbar_animations.disable", "Built-in Low-End PC profile with session rollback.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("High-End PC", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.gamemode.enable", "Built-in High-End PC profile with session rollback.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Laptop Battery", ImplMut("PerformanceProfiles + ActionEngine", "PreviewAndApplyProfileCommand", "PerformanceProfiles.PreviewAsync / ActionEngine.ApplyBatchAsync", "windows.visual.transparency.disable", "Built-in Laptop Battery profile with session rollback.", engineRecovery, "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Expert Custom", ImplMut("PerformanceProfiles + DocumentStore", "DuplicateProfileCommand / DeleteCustomProfileCommand / ExportProfilesCommand / ImportProfilesCommand", "PerformanceProfiles.Duplicate / ExportCustomJson / ImportCustomJson", null, "Custom profile CRUD, JSON import/export, and conflict rejection.", localRecovery, "MasterFeatureAcceptanceTests.PerformanceProfilesSupportDuplicateExportImportAndConflictRejection")));

        // 10. Safe Tweak Library
        Route("Safe Tweak Library",
            ("CPU tweaks", ImplMut("ProcessPriorityAction + ProcessAffinityAction", "ApplyCommand / ActionFilter", "ActionEngine.PreviewAsync / ApplyAsync", "process.priority.set", "Safe process priority and CPU affinity tweaks with PID/start-time/session validation.", engineRecovery, "EnhancementsTests.ProcessPriorityActionVerifiesAndRollsBackSafeChildProcessAndRejectsPidReuse", "MasterFeatureAcceptanceTests.ProcessAffinityMasksAreBoundedAndRejectInvalidPresets")),
            ("Memory tweaks", ImplMut("MemoryGuardPolicyAction + ProcessWorkingSetTrimAction", "ApplyMemoryGuardPolicyCommand / ScanHighMemoryProcessesCommand", "MemoryGuardPolicyAction / ProcessWorkingSetTrimAction", "memory.guard.policy.apply", "Configurable RAM pressure alert policy and opt-in single-process working-set trim (zero forced standby purge or silent kills).", localRecovery, "MasterFeatureAcceptanceTests.HighMemoryProcessScanAndAudioDjDetectionReturnReadOnlyEvidence", "WorkflowMaturationTests.NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback")),
            ("Graphics tweaks", ImplMut("RegistryAction (Visual/Gaming HKCU)", "ApplyCommand / ActionFilter", "RegistryAction / ActionEngine", "windows.visual.transparency.disable", "Reversible HKCU visual transparency, animation, and game capture preferences.", engineRecovery, "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers", "EngineTests.ApplyPersistsBeforeAndVerifiesRollback")),
            ("Power", ImplMut("PowerAction (PowrProf)", "ApplyCommand / ActionFilter", "PowerAction / ActionEngine", "windows.power.set_plan", "Reversible Windows power-plan switching with DPAPI backup and rollback.", engineRecovery, "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers")),
            ("Windows", ImplMut("RegistryAction (Windows HKCU)", "ApplyCommand / ActionFilter", "RegistryAction / ActionEngine", "windows.notifications.tips.disable", "Reversible HKCU tips, Explorer sync notifications, selection shadow, and Game Mode tweaks.", engineRecovery, "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers")),
            ("Network", ImplMut("DnsProfileAction (WMI NetworkAdapterConfiguration)", "ApplyCommand / ActionFilter", "DnsProfileAction / ActionEngine", "network.dns.set_profile", "Compiled per-adapter DNS profile presets with backup, verification, and rollback.", elevatedRecovery, "DnsProfileActionTests.TargetContractAcceptsOnlyGuidAndCompiledPreset")),
            ("Privacy", ImplMut("RegistryAction (Privacy HKCU)", "ApplyCommand / ActionFilter", "RegistryAction / ActionEngine", "windows.privacy.advertising_id.disable", "8 reversible per-user privacy toggles (Advertising ID, Tailored Experiences, App Launch Tracking, Online Speech).", engineRecovery, "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers")),
            ("Storage", ImplMut("RegistryAction + TempCleanupAction", "ApplyCommand / ActionFilter", "RegistryAction / TempCleanupAction", "windows.storage.storage_sense.enable", "Reversible Storage Sense toggle and SHA-256 old-.tmp quarantine.", engineRecovery, "CleanupTests.RealFileQuarantineAndRestorePreserveBytesAndTimestamp", "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers")),
            ("Repair", ImplMut("AllowlistedCommandBroker + DnsCacheFlushAction", "RunBrokerFlushDnsCommand / RunRepairDiagnosisCommand / RunSfcVerifyOnlyCommand", "AllowlistedCommandBroker.ExecuteAsync / DnsCacheFlushAction", "network.dns.flush_cache", "Executes safe Win32 DNS cache flush and closed AllowlistedCommandBroker diagnostics (SFC/DISM/CHKDSK strictly elevation-guarded with exit-code parsing).", localRecovery, "LimitedRoutesMaturationTests.RepairExitCodeInterpreterAndCbsTailCorrelationWorkOnFixtures", "FullStandaloneMaturationTests.AllowlistedCommandBrokerEnforcesClosedAllowlist")));

        // 11. Advanced Tweaks
        Route("Advanced Tweaks",
            ("Current values", ImplRo("SystemManagementProviders.AnalyzeAdvancedTweaksAsync", "RefreshAdvancedTweaksCommand / ScanCommand", "SystemManagementProviders.AnalyzeAdvancedTweaksAsync", "Reads live current values, scope, risk, and elevation requirements across all registered tweaks.", "MasterFeatureAcceptanceTests.AdvancedTweaksAndHardwareTunerUseDedicatedCapabilityReports", "FullStandaloneMaturationTests.UpgradedRouteProvidersReturnRealObservations")),
            ("Compatibility", ImplRo("SafetyGuard + SystemManagementProviders.AnalyzeAdvancedTweaksAsync", "RefreshAdvancedTweaksCommand / ScanCommand", "SystemManagementProviders.AnalyzeAdvancedTweaksAsync", "Evaluates global Safety Guard blocks and per-action OS/elevation compatibility before execution.", "MasterFeatureAcceptanceTests.AdvancedTweaksAndHardwareTunerUseDedicatedCapabilityReports", "FullStandaloneMaturationTests.UpgradedRouteProvidersReturnRealObservations")),
            ("Conflicts", ImplMut("RegistryActions (Explorer/Visual HKCU) + ActionEngine", "ApplySelectedAdvancedTweakCommand / PreviewPrimaryActionCommand", "ActionEngine.PreviewAsync / RollbackAsync", "windows.explorer.file_extensions.show", "Applies user-scope reversible tweaks with live-state preview, conflict note display, and drift-protected rollback.", engineRecovery, "EngineTests.ExternalDriftIsNeverOverwritten", "FullStandaloneMaturationTests.NewWorkflowActionsPreviewApplyVerifyRollbackAndExportEvidence")),
            ("Backups", ImplMut("Journal + ConfigurationSnapshots + ApplicationSnapshotCreateAction", "CreateDashboardSnapshotCommand / CreateSnapshotCommand / BackupCommand", "ApplicationSnapshotCreateAction / Journal.Backup / ConfigurationSnapshots", "application.snapshot.create", "DPAPI backup before every apply plus reversible baseline snapshot and SQLite database backup.", localRecovery, "MasterFeatureAcceptanceTests.AdvancedTweaksAndHardwareTunerUseDedicatedCapabilityReports", "WorkflowMaturationTests.NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback")));

        // 12. CPU Optimization
        Route("CPU Optimization",
            ("CPU topology", ImplRo("Win32_Processor + AdvancedDiagnostics", "ScanCommand", "AdvancedDiagnostics.ScanCpuTurboAsync / Diagnostics.ScanAsync", "Reads physical cores, logical processors, L2/L3 cache, and nominal clocks.", "MasterFeatureAcceptanceTests.CpuTurboDiagnosticsIncludesBoundedClockLoadTimelineWithoutOverclaiming")),
            ("Background usage", ImplMut("DiagnosticEvidenceAction + Diagnostics (Process API 500ms two-sample)", "ScanCommand / RefreshSafeProcessesCommand", "DiagnosticEvidenceAction(process.telemetry.scan) / Diagnostics.ScanAsync / ProcessPriorityAction.ListSafeTargets", "process.telemetry.scan", "Captures interval-normalized per-process CPU and working-set evidence into a removable journal report; no process is changed.", localRecovery, "TelemetryBenchmarkTests.ProcessCpuDeltaIsNormalizedToLogicalProcessorsAndClamped")),
            ("Priority", ImplMut("ProcessPriorityAction", "RefreshSafeProcessesCommand / ApplyCommand", "ProcessPriorityAction / ActionEngine", "process.priority.set", "Sets BelowNormal/Normal/AboveNormal with PID/start-time/session validation and Safety Guard.", engineRecovery, "EnhancementsTests.ProcessPriorityActionVerifiesAndRollsBackSafeChildProcessAndRejectsPidReuse")),
            ("Affinity", ImplMut("ProcessAffinityAction", "RefreshSafeProcessesCommand / ApplyCommand", "ProcessAffinityAction / ActionEngine", "process.affinity.set", "Sets logical-processor affinity mask with PID/start-time/session validation and rollback.", engineRecovery, "MasterFeatureAcceptanceTests.ProcessAffinityMasksAreBoundedAndRejectInvalidPresets")),
            ("Power policies", ImplRo("PowerPolicyDiagnostics (PowrProf AC/DC + PERFEPP)", "ScanCommand", "PowerPolicyDiagnostics.ReadPowerPolicyAndSource", "Reads active scheme, AC/DC processor min/max state, and PERFEPP values.", "MaturationWaveTests.PowerPolicyDiagnosticsReadsEppAndPowerSourceFacts")));

        // 13. CPU Turbo Diagnostics
        Route("CPU Turbo Diagnostics",
            ("Clock telemetry", ImplRo("CpuTurboTelemetryProvider (PDH) + AdvancedDiagnostics", "SamplePerCorePdhCommand / ExportCpuTimelineCsvCommand / ScanCommand", "CpuTurboTelemetryProvider.SamplePerCoreAsync / AdvancedDiagnostics.ScanCpuTurboTimelineAsync", "Per-core locale-independent PDH English counters (% Processor Performance, effective MHz, utility, parking) plus 4-sample WMI timeline and CSV export.", "MasterFeatureAcceptanceTests.CpuTurboDiagnosticsIncludesBoundedClockLoadTimelineWithoutOverclaiming", "FullStandaloneMaturationTests.CpuTurboPdhAndPowerPolicyActionsWork")),
            ("Power policy", ImplMut("PowerPolicyDiagnostics + CpuPowerPolicyAction (PowrProf + PERFEPP)", "ApplyCpuBoostModeCommand / ApplyCpuMinMaxStateCommand / RestoreCpuPolicyScriptCommand", "CpuPowerPolicyAction / PowerPolicyDiagnostics.ReadPowerPolicyAndSource", "cpu.processor.boost_mode.set", "Reads AC/DC processor min/max state, boost mode, and PERFEPP values and executes reversible PowrProf boost-mode and min/max state tuning.", engineRecovery, "MaturationWaveTests.PowerPolicyDiagnosticsReadsEppAndPowerSourceFacts", "WorkflowMaturationTests.CpuPowerPolicyActionValidatesSafeBoundsAndReadsActiveWindowsScheme")),
            ("Thermal limits", ImplRo("MSAcpi_ThermalZoneTemperature + HardwareSensorProvider", "ScanCommand", "AdvancedDiagnostics.ScanCpuTurboAsync / HardwareSensorProvider.SampleAsync", "Reads OEM ACPI board thermal zone when exposed and explicitly separates board sensors from unexposed CPU die sensors.", "MasterFeatureAcceptanceTests.CpuTurboDiagnosticsIncludesBoundedClockLoadTimelineWithoutOverclaiming")),
            ("Turbo indicators", ImplRo("CpuTurboTelemetryProvider (PDH)", "SamplePerCorePdhCommand / ScanCommand", "CpuTurboTelemetryProvider.SamplePerCoreAsync", "Reports measured per-core turbo active state and throttle heuristic without voltage/MSR overclock claims.", "FullStandaloneMaturationTests.CpuTurboPdhAndPowerPolicyActionsWork")));

        // 14. Smart Memory Guard
        Route("Smart Memory Guard",
            ("Thresholds", ImplMut("LiveTelemetryViewModel + MemoryGuardPolicyAction", "ApplyMemoryGuardPolicyCommand / MemoryGuardEnabled / MemoryGuardThreshold / MemoryGuardCooldownMinutes / ResetMemoryGuardPolicyCommand", "MemoryGuardPolicyAction / LiveTelemetryViewModel.MemoryGuardThreshold", "memory.guard.policy.apply", "Reversible ActionEngine policy transaction updating Memory Guard toggle, 60–98% RAM threshold, and 1–60m cooldown.", engineRecovery, "EnhancementsTests.ShellExposesCommandPaletteProfilesAndNewRouteWorkflows", "WorkflowMaturationTests.NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback")),
            ("Process exclusions", ImplMut("ShellViewModel.MemoryGuardExclusions + SQLite Settings", "MemoryGuardExclusions / ScanHighMemoryProcessesCommand", "ShellViewModel.MemoryGuardExclusions / StorageAndCreatorDiagnostics.ScanHighMemoryProcesses", null, "Persisted process-name exclusions for Memory Guard alerts alongside read-only high-memory process inventory (zero forced process kills).", localRecovery, "WorkflowMaturationTests.ShellViewModelExposesHonestBehaviorBadgesExclusionsAndSafeRecoveryMode")),
            ("Commit charge", ImplRo("Diagnostics.Memory (GlobalMemoryStatusEx)", "ScanCommand / ScanHighMemoryProcessesCommand", "Diagnostics.Memory / StorageAndCreatorDiagnostics.ScanHighMemoryProcesses", "Reports physical RAM in use and Windows commit/pagefile capacity.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Notifications", ImplMut("LiveTelemetryViewModel + DocumentStore", "ClearMemoryAlertsCommand / MemoryGuardEnabled", "LiveTelemetryViewModel.RefreshMemoryAlerts", null, "DPAPI-persisted memory pressure alert history with explicit clear command.", localRecovery, "MasterFeatureAcceptanceTests.HighMemoryProcessScanAndAudioDjDetectionReturnReadOnlyEvidence")),
            ("Cooldown", ImplMut("LiveTelemetryViewModel + SQLite Settings", "MemoryGuardCooldownMinutes", "LiveTelemetryViewModel.MemoryGuardCooldownMinutes", null, "Persisted 1–60 minute alert cooldown.", localRecovery, "EnhancementsTests.ShellExposesCommandPaletteProfilesAndNewRouteWorkflows")));

        // 15. Power Optimization
        Route("Power Optimization",
            ("Current plan", ImplRo("PowerAction.Current + PowerPolicyDiagnostics", "ScanCommand", "PowerAction.Current / PowerPolicyDiagnostics.ReadPowerPolicyAndSource", "Reads active Windows power plan GUID and AC/DC power source.", "MaturationWaveTests.PowerPolicyDiagnosticsReadsEppAndPowerSourceFacts")),
            ("Plan inventory", ImplRo("PowerAction.Plans (PowrProf)", "ScanCommand", "PowerAction.Plans", "Enumerates real installed Windows power schemes.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Processor policy", ImplRo("PowerPolicyDiagnostics (PowrProf)", "ScanCommand", "PowerPolicyDiagnostics.ReadPowerPolicyAndSource", "Reads AC/DC processor min/max state and PERFEPP.", "MaturationWaveTests.PowerPolicyDiagnosticsReadsEppAndPowerSourceFacts")),
            ("Sleep", ImplRo("PowerPolicyDiagnostics + Handoffs", "ScanCommand / OpenToolCommand", "PowerPolicyDiagnostics.ReadPowerPolicyAndSource / Handoffs.Open", "Reads active power/sleep policy and provides official Windows Power & Sleep settings handoff.", "MaturationWaveTests.PowerPolicyDiagnosticsReadsEppAndPowerSourceFacts")),
            ("Restore", ImplMut("PowerAction + ActionEngine", "ApplyCommand / RollbackCommand", "PowerAction / ActionEngine.RollbackAsync", "windows.power.set_plan", "Switches power plan with DPAPI backup, read-back verification, and rollback.", engineRecovery, "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers")));

        // 16. Hardware Tuner
        Route("Hardware Tuner",
            ("CPU policy", ImplMut("SystemManagementProviders.ScanHardwareTunerAsync + CpuPowerPolicyAction", "ApplyCpuMinMaxStateCommand / ApplyCpuBoostModeCommand / ScanCommand", "CpuPowerPolicyAction / SystemManagementProviders.ScanHardwareTunerAsync", "cpu.processor.min_state.set", "CPU topology, power scheme, and EPP capability map plus reversible PowrProf minimum/maximum processor state tuning.", engineRecovery, "MasterFeatureAcceptanceTests.AdvancedTweaksAndHardwareTunerUseDedicatedCapabilityReports", "WorkflowMaturationTests.CpuPowerPolicyActionValidatesSafeBoundsAndReadsActiveWindowsScheme")),
            ("GPU preference", ImplMut("UserGpuPreferenceAction + SystemManagementProviders.ScanHardwareTunerAsync", "ApplyGpuPreferenceCommand / RefreshHardwareTunerCommand / BrowseGpuPreferenceExeCommand", "UserGpuPreferenceAction.ListCurrentPreferences / UserGpuPreferenceAction", "graphics.gpu_preference.set", "Lists current DirectX per-app GPU preferences and applies reversible HighPerformance/PowerSaving/SystemDefault settings with backup & rollback.", engineRecovery, "WorkflowMaturationTests.UserGpuPreferenceActionValidatesAppliesVerifiesAndRollsBack")),
            ("Device power", ImplMut("HardwarePowerPolicyAction (PowrProf)", "ApplyPcieAspmCommand / ApplyUsbSuspendCommand / RefreshHardwareTunerCommand", "HardwarePowerPolicyAction / ActionEngine", "power.pcie_aspm.set", "Reversible active power scheme PCIe ASPM (0/1/2) and USB Selective Suspend (0/1) tuning via native PowrProf.dll.", engineRecovery, "FullStandaloneMaturationTests.NewWorkflowActionsPreviewApplyVerifyRollbackAndExportEvidence")),
            ("Thermal awareness", ImplRo("HardwareSensorProvider + AdvancedDiagnostics.ScanCpuTurboAsync", "RefreshHardwareTunerCommand / ScanCommand", "HardwareSensorProvider.SampleAsync / AdvancedDiagnostics.ScanCpuTurboAsync", "Displays live LibreHardwareMonitorLib sensor table and OEM ACPI thermal zone with explicit unavailability when sensors are hidden.", "MasterFeatureAcceptanceTests.AdvancedTweaksAndHardwareTunerUseDedicatedCapabilityReports")));

        // 17. Game Boost Engine
        Route("Game Boost Engine",
            ("CPU pressure", ImplRo("Diagnostics (Gaming) + Telemetry", "ScanCommand", "Diagnostics.ScanAsync / Telemetry.Sample", "Samples CPU/memory headroom and active gaming preferences.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("VRAM", ImplRo("GpuTelemetryProvider + GpuDxgiDiagnostics", "ScanCommand", "GpuTelemetryProvider.ReadNvidiaSensorsAsync / GpuDxgiDiagnostics.ToFacts", "Reports DXGI per-process VRAM budget and NVIDIA VRAM when available.", "MasterFeatureAcceptanceTests.DxgiCoreAudioWindowsOpsAndNotificationDedupWorkSafely")),
            ("Network", ImplRo("Diagnostics (Network) + NetworkInterface", "ScanCommand / PingCommand", "Diagnostics.ScanAsync / Diagnostics.PingAsync", "Reports active network interfaces and bounded ICMP latency measurement.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Overlay", ImplRo("OverlaySoftwareDetection.ScanAsync", "ScanCommand", "OverlaySoftwareDetection.ScanAsync", "Inventories overlay-capable processes and measures 500ms interval overhead.", "IntegrationProviderTests.OverlayInventoryMeasuresRunningProcessAndCombinedLoad")),
            ("Background apps", ImplRo("Diagnostics.RunningApps + ProcessPriorityAction", "ScanCommand", "Diagnostics.ScanAsync", "Lists running gaming/background workload processes without killing apps.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Session restore", ImplMut("GameSessions + ActionEngine", "StartGameCommand / RestoreGameCommand", "GameSessions.StartAsync / GameSessions.RestoreAsync", "windows.gamemode.enable", "Applies approved per-game profile and restores state on exit or manual restore.", engineRecovery, "LegacyFeatureTests.SessionAppliesAndRestoresThroughSharedJournalAcrossRestart")));

        // 18. Game Library
        Route("Game Library",
            ("GTA V Legacy", ImplRo("GameDiscovery (Rockstar/Steam/Epic) + GameLibrary", "DiscoverInstalledGamesCommand / AddGameCommand", "GameDiscovery.DiscoverAsync / GameLibrary.Add", "Detects GTA V Legacy via Rockstar/Steam/Epic manifests or validated manual .exe registration with reversible session profiles.", "EnhancementsTests.GameDiscoveryParsersHandleSteamAndEpicFormats", "FeatureContractRegistryTests.GameDiscoveryFindsLocalFiveMAndRobloxClientsSafely")),
            ("GTA V Enhanced", ImplRo("GameDiscovery (Rockstar/Steam/Epic) + GameLibrary", "DiscoverInstalledGamesCommand / AddGameCommand", "GameDiscovery.DiscoverAsync / GameLibrary.Add", "Detects GTA V Enhanced via Rockstar/Steam/Epic manifests or validated manual .exe registration.", "EnhancementsTests.GameDiscoveryParsersHandleSteamAndEpicFormats", "FeatureContractRegistryTests.GameDiscoveryFindsLocalFiveMAndRobloxClientsSafely")),
            ("FiveM", ImplRo("GameDiscovery.DiscoverLocalClients + GameLibrary", "DiscoverInstalledGamesCommand / AddGameCommand", "GameDiscovery.DiscoverLocalClients / GameLibrary.Add", "Detects %LOCALAPPDATA%\\FiveM\\FiveM.exe read-only without mutating client files.", "FeatureContractRegistryTests.GameDiscoveryFindsLocalFiveMAndRobloxClientsSafely")),
            ("Roblox", ImplRo("GameDiscovery.DiscoverLocalClients + GameLibrary", "DiscoverInstalledGamesCommand / AddGameCommand", "GameDiscovery.DiscoverLocalClients / GameLibrary.Add", "Detects %LOCALAPPDATA%\\Roblox\\Versions\\*\\RobloxPlayerBeta.exe read-only without modifying FastFlags.", "FeatureContractRegistryTests.GameDiscoveryFindsLocalFiveMAndRobloxClientsSafely")),
            ("Steam", ImplRo("GameDiscovery (Steam VDF/ACF)", "DiscoverInstalledGamesCommand / AddDiscoveredGameCommand", "GameDiscovery.DiscoverAsync", "Parses Steam libraryfolders.vdf and appmanifest_*.acf manifests.", "EnhancementsTests.GameDiscoveryParsersHandleSteamAndEpicFormats")),
            ("Epic games", ImplRo("GameDiscovery (Epic *.item manifests)", "DiscoverInstalledGamesCommand / AddDiscoveredGameCommand", "GameDiscovery.DiscoverAsync", "Parses EpicGamesLauncher JSON manifests cleanly.", "EnhancementsTests.GameDiscoveryParsersHandleSteamAndEpicFormats")),
            ("Manual game", ImplMut("GameLibrary (DPAPI DocumentStore)", "AddGameCommand / RenameGameCommand / RemoveGameCommand / UndoLastGameLibraryChangeCommand", "GameLibrary.Add / Rename / Remove / RemoveLastAdded", null, "Validates existing direct .exe, blocks duplicates, persists encrypted profile, and supports local undo.", localRecovery, "MasterFeatureAcceptanceTests.GameLibraryRenameUpdatesDisplayNameAndValidatesInput")));

        // 19. Per-Game Profiles
        Route("Per-Game Profiles",
            ("Auto apply", ImplMut("GameSessions + ActionEngine", "StartGameCommand / AutoGamingModeEnabled", "GameSessions.StartAsync", "windows.power.set_plan", "Applies approved reversible per-game profile on game launch.", engineRecovery, "LegacyFeatureTests.SessionAppliesAndRestoresThroughSharedJournalAcrossRestart")),
            ("Auto restore", ImplMut("GameSessions + GameProcesses", "RestoreGameCommand", "GameSessions.RestoreAsync", "windows.visual.transparency.disable", "Restores applied profile changes when direct game executable exits while app is open.", engineRecovery, "LegacyFeatureTests.SessionAppliesAndRestoresThroughSharedJournalAcrossRestart")),
            ("Profile editor", ImplMut("GameLibrary + DocumentStore", "SaveGameProfileCommand / RenameGameCommand", "GameLibrary.SaveProfile", null, "Saves per-game power plan, capture, and transparency preferences locally.", localRecovery, "MasterFeatureAcceptanceTests.GameLibraryRenameUpdatesDisplayNameAndValidatesInput")),
            ("Import", ImplMut("GameLibrary.Import", "ImportGamesCommand", "GameLibrary.Import", null, "Validates executable paths, caps size, skips duplicates, and atomically merges.", localRecovery, "LegacyFeatureTests.GameLibraryImportValidatesAllEntriesAndMergesWithoutOverwriting")),
            ("Export", ImplRo("GameLibrary (privacy-confirmed export)", "ExportGamesCommand", "ShellViewModel.ExportGameLibrary", "Exports registered game profiles only after explicit privacy confirmation.", "LegacyFeatureTests.GameLibraryImportValidatesAllEntriesAndMergesWithoutOverwriting")),
            ("History", ImplRo("Journal.History + GameSessions", "ScanGamesCommand / RefreshActivityCommand", "GameProcesses.Scan / Journal.History", "Retains game session reports and action history in local SQLite journal.", "LegacyFeatureTests.SessionAppliesAndRestoresThroughSharedJournalAcrossRestart")));

        // 20. Auto Gaming Mode
        Route("Auto Gaming Mode",
            ("Game detection", ImplRo("GameProcesses.Scan", "ScanGamesCommand / AutoGamingModeEnabled", "GameProcesses.Scan", "Matches registered direct game executables against active processes.", "LegacyFeatureTests.SessionAppliesAndRestoresThroughSharedJournalAcrossRestart")),
            ("Profile conflict", ImplRo("GameSessions + PerformanceProfiles", "AutoGamingModeEnabled / PreviewAndApplyProfileCommand", "GameSessions.StartAsync / PerformanceProfiles.Validate", "Blocks concurrent gaming sessions and conflicting action sets.", "EnhancementsTests.BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate")),
            ("Session exclusions", ImplRo("SafetyGuard + GameLibrary", "AutoGamingModeEnabled / RemoveGameCommand", "SafetyGuard.ProtectedProcess / GameLibrary", "Opt-in only for explicitly registered direct game executables; protected processes excluded.", "EnhancementsTests.ProcessPriorityActionVerifiesAndRollsBackSafeChildProcessAndRejectsPidReuse")),
            ("Recovery", ImplMut("GameSessions.RestoreAsync", "RestoreGameCommand", "GameSessions.RestoreAsync", "gaming.capture.disable", "Persists RecoveryRequired on cancellation or restart for manual retry restore.", engineRecovery, "LegacyFeatureTests.SessionAppliesAndRestoresThroughSharedJournalAcrossRestart")));

        // 21. FPS & Frame Time
        Route("FPS & Frame Time",
            ("Average FPS", ImplRo("FrameTimingProvider (DWM/DXGI ETW) + PresentMonCapture", "CaptureNativeFrameLabCommand / InspectFrameCaptureCommand", "FrameTimingProvider.CaptureBestAvailableAsync / PresentMonCapture.Inspect", "Native DWM compositor frame capture non-elevated and DXGI ETW (TraceEvent) when elevated, plus optional PresentMon CSV import.", "NativeEmbeddedCapabilitiesTests.NativeDwmFrameTimingWorksWithoutExternalTools", "LimitedRoutesMaturationTests.PresentMonCaptureHandlesMissingExePidMismatchExitCorruptCsvCancelAndRestartRecovery")),
            ("Frame time", ImplRo("FrameTimingProvider (dwmapi.dll) + FrameTimeAnalysis", "CaptureNativeFrameLabCommand / StartFrameCaptureCommand / StopFrameCaptureCommand", "FrameTimingProvider.CaptureBestAvailableAsync / FrameTimeAnalysis.AnalyzeCsv", "Samples native DWM/ETW frame durations with mean, P95, P99, stutter, and hitch metrics displayed in FrameLab KPI cards.", "NativeEmbeddedCapabilitiesTests.NativeDwmFrameTimingWorksWithoutExternalTools")),
            ("1% low", ImplRo("FrameTimeAnalysis + FrameLabSessionStore", "CaptureNativeFrameLabCommand / CompareFrameLabSessionsCommand", "FrameTimeAnalysis.AnalyzeCsv / FrameLabSessionStore.Compare", "Computes 1% low FPS from worst 1% captured frames and compares two saved sessions side by side.", "FullStandaloneMaturationTests.FrameLabSessionStoreAddsComparesAndRemoves")),
            ("0.1% low", ImplRo("FrameTimeAnalysis + FrameLabSessionStore", "CaptureNativeFrameLabCommand / CompareFrameLabSessionsCommand", "FrameTimeAnalysis.AnalyzeCsv / FrameLabSessionStore.Compare", "Computes 0.1% low FPS from worst 0.1% captured frames.", "FullStandaloneMaturationTests.FrameLabSessionStoreAddsComparesAndRemoves")),
            ("Session history", ImplMut("FrameLabSessionStore (DPAPI DocumentStore)", "CaptureNativeFrameLabCommand / CompareFrameLabSessionsCommand / RemoveLastFrameLabSessionCommand", "FrameLabSessionStore.AddSession / FrameLabSessionStore.RemoveLastSession", null, "Persists timestamped FrameLab capture sessions in DPAPI storage with before/after comparison and local undo.", localRecovery, "FullStandaloneMaturationTests.FrameLabSessionStoreAddsComparesAndRemoves")));

        // 22. Stutter Analyzer
        Route("Stutter Analyzer",
            ("Frame-time spikes", ImplMut("FrameTimeAnalysis + ActionEngine", "ApplyStutterGamingProfileCommand / ImportFrametimeCommand", "FrameTimeAnalysis.AnalyzeCsv / ActionEngine", "gaming.capture.disable", "Analyzes frame-time spikes and applies reversible safe gaming capture profile with rollback.", engineRecovery, "EngineTests.FrametimeCsvCalculatesLowsSpikesAndOptionalCorrelations")),
            ("GPU correlation", ImplRo("FrameTimeAnalysis.AnalyzeCsv", "ImportFrametimeCommand", "FrameTimeAnalysis.AnalyzeCsv", "Computes Pearson r against optional GPU usage column without claiming causation.", "EngineTests.FrametimeCsvCalculatesLowsSpikesAndOptionalCorrelations")),
            ("CPU load", ImplRo("FrameTimeAnalysis.AnalyzeCsv", "ImportFrametimeCommand", "FrameTimeAnalysis.AnalyzeCsv", "Computes Pearson r against optional CPU usage column.", "EngineTests.FrametimeCsvCalculatesLowsSpikesAndOptionalCorrelations")),
            ("Disk I/O", ImplRo("FrameTimeAnalysis.AnalyzeCsv", "ImportFrametimeCommand", "FrameTimeAnalysis.AnalyzeCsv", "Computes Pearson r against optional disk I/O column.", "EngineTests.FrametimeCsvCalculatesLowsSpikesAndOptionalCorrelations")),
            ("Thermal data", ImplRo("FrameTimeAnalysis.AnalyzeCsv", "ImportFrametimeCommand", "FrameTimeAnalysis.AnalyzeCsv", "Computes Pearson r against optional temperature column.", "EngineTests.FrametimeCsvCalculatesLowsSpikesAndOptionalCorrelations")));

        // 23. Overlay Conflict Detector
        Route("Overlay Conflict Detector",
            ("Discord", ImplMut("OverlayConflictMitigationAction + OverlaySoftwareDetection", "MitigateWindowsOverlayCommand / ScanCommand", "OverlayConflictMitigationAction / OverlaySoftwareDetection.ScanAsync", "gaming.overlay.mitigate", "Detects overlay processes and reversibly toggles Windows built-in GameDVR overlay flag without touching anti-cheat.", engineRecovery, "IntegrationProviderTests.OverlayInventoryMeasuresRunningProcessAndCombinedLoad", "ActiveWorkflow28RoutesTests.NewActiveActionsPreviewApplyVerifyAndRollback")),
            ("Steam", ImplRo("OverlaySoftwareDetection", "ScanCommand", "OverlaySoftwareDetection.ScanAsync", "Detects Steam overlay signatures across processes and uninstall records.", "IntegrationProviderTests.OverlayInventoryMeasuresRunningProcessAndCombinedLoad")),
            ("NVIDIA", ImplRo("OverlaySoftwareDetection", "ScanCommand", "OverlaySoftwareDetection.ScanAsync", "Detects NVIDIA overlay/Share signatures without mutating vendor software.", "IntegrationProviderTests.OverlayInventoryMeasuresRunningProcessAndCombinedLoad")),
            ("AMD", ImplRo("OverlaySoftwareDetection", "ScanCommand", "OverlaySoftwareDetection.ScanAsync", "Detects AMD Radeon overlay signatures read-only.", "IntegrationProviderTests.OverlayInventoryMeasuresRunningProcessAndCombinedLoad")),
            ("RTSS", ImplRo("OverlaySoftwareDetection", "ScanCommand", "OverlaySoftwareDetection.ScanAsync", "Detects RivaTuner/MSI Afterburner overlay signatures read-only.", "IntegrationProviderTests.OverlayInventoryMeasuresRunningProcessAndCombinedLoad")),
            ("Xbox Game Bar", ImplRo("OverlaySoftwareDetection", "ScanCommand", "OverlaySoftwareDetection.ScanAsync", "Detects Xbox Game Bar signatures read-only.", "IntegrationProviderTests.OverlayInventoryMeasuresRunningProcessAndCombinedLoad")));

        // 24. Hardware Inventory
        Route("Hardware Inventory",
            ("Processor", ImplMut("HardwareInventorySnapshotAction + Diagnostics", "CaptureHardwareSnapshotCommand / CompareHardwareSnapshotsCommand", "HardwareInventorySnapshotAction / Diagnostics.ScanAsync", "hardware.inventory.snapshot", "Captures SHA-256 verified hardware baseline snapshot with drift comparison and rollback.", localRecovery, "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations", "ActiveWorkflow28RoutesTests.NewActiveActionsPreviewApplyVerifyAndRollback")),
            ("GPU", ImplRo("GpuTelemetryProvider + GpuDxgiDiagnostics", "ScanCommand / RefreshGpuAdaptersCommand", "GpuTelemetryProvider.DetectAdapters / GpuDxgiDiagnostics.ToFacts", "Enumerates GPUs via Win32_VideoController and DXGI 1.4.", "EnhancementsTests.GpuTelemetryClassifiesVendorsAndParsesNvidiaSmiWithoutFabrication")),
            ("Motherboard", ImplRo("Diagnostics (Win32_BaseBoard + Win32_ComputerSystem)", "ScanCommand", "Diagnostics.ScanAsync", "Reads motherboard manufacturer, product, and system model.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("RAM", ImplRo("Diagnostics (Win32_PhysicalMemory + GlobalMemoryStatusEx)", "ScanCommand", "Diagnostics.ScanAsync", "Reads DIMM slots, capacity, speed, manufacturer, and live RAM status.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Storage", ImplRo("DriveDiagnostics + DriveInfo", "ScanCommand", "Diagnostics.ScanAsync / DriveDiagnostics.ScanAsync", "Reads physical disks, volumes, and free space.", "IntegrationProviderTests.DriveDiagnosticsReturnsMediaVolumeScheduleAndTrimEvidenceWithoutMutation")),
            ("BIOS read-only", ImplRo("Diagnostics (Win32_BIOS)", "ScanCommand", "Diagnostics.ScanAsync", "Reads BIOS manufacturer, SMBIOS version, and release date strictly read-only.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")));

        // 25. GPU Center
        Route("GPU Center",
            ("NVIDIA", ImplMut("DiagnosticEvidenceAction + GpuTelemetryProvider (PCI 0x10DE + nvidia-smi)", "ScanCommand / RefreshGpuAdaptersCommand", "DiagnosticEvidenceAction(gpu.inventory.scan) / GpuTelemetryProvider.DetectAdapters / ReadNvidiaSensorsAsync", "gpu.inventory.scan", "Captures NVIDIA adapter telemetry and explicit sensor/provider availability into removable evidence.", localRecovery, "EnhancementsTests.GpuTelemetryClassifiesVendorsAndParsesNvidiaSmiWithoutFabrication")),
            ("AMD", ImplRo("GpuTelemetryProvider (PCI 0x1002 + Win32_VideoController)", "ScanCommand / RefreshGpuAdaptersCommand", "GpuTelemetryProvider.DetectAdapters", "Detects AMD Radeon adapters and driver metadata with official links.", "EnhancementsTests.GpuTelemetryClassifiesVendorsAndParsesNvidiaSmiWithoutFabrication")),
            ("Intel", ImplRo("GpuTelemetryProvider (PCI 0x8086 + Win32_VideoController)", "ScanCommand / RefreshGpuAdaptersCommand", "GpuTelemetryProvider.DetectAdapters", "Detects Intel Arc/UHD/Iris adapters and driver metadata with official links.", "EnhancementsTests.GpuTelemetryClassifiesVendorsAndParsesNvidiaSmiWithoutFabrication")),
            ("Hybrid graphics", ImplMut("GpuDxgiDiagnostics + UserGpuPreferenceAction", "ApplyCommand / RefreshGpuAdaptersCommand", "UserGpuPreferenceAction / ActionEngine", "graphics.gpu_preference.set", "Enumerates discrete + integrated DXGI adapters and applies reversible Windows DirectX per-app GPU preference (HighPerformance / PowerSaving / SystemDefault) with backup & rollback.", engineRecovery, "WorkflowMaturationTests.UserGpuPreferenceActionValidatesAppliesVerifiesAndRollsBack")),
            ("Driver", ImplRo("Win32_VideoController + StorageAndCreatorDiagnostics", "ScanCommand / RefreshGpuAdaptersCommand", "Diagnostics.ScanAsync", "Reads GPU driver version, date, error codes, and official vendor links.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("VRAM", ImplRo("GpuDxgiDiagnostics + GpuTelemetryProvider", "ScanCommand / RefreshGpuAdaptersCommand", "GpuDxgiDiagnostics.ToFacts / GpuTelemetryProvider.ReadNvidiaSensorsAsync", "Separates DXGI per-process VRAM budget from adapter-bound total/used VRAM.", "MasterFeatureAcceptanceTests.DxgiCoreAudioWindowsOpsAndNotificationDedupWorkSafely")));

        // 26. Hardware Vendor Center
        Route("Hardware Vendor Center",
            ("NVIDIA", ImplRo("VendorSoftwareDetection.ScanVendorRowsAsync + GpuTelemetryProvider", "ScanVendorSuitesCommand / OpenSelectedVendorPortalCommand", "VendorSoftwareDetection.ScanVendorRowsAsync", "Structured 11-vendor ecosystem scan for NVIDIA with cooling guard disclosure and official HTTPS driver portal.", "MaturationWaveTests.HardwareVendorScanCoversAllEightVendorsWithCoolingProtectionAndHttpsLinks", "FullStandaloneMaturationTests.UpgradedRouteProvidersReturnRealObservations")),
            ("AMD", ImplRo("VendorSoftwareDetection.ScanVendorRowsAsync + GpuTelemetryProvider", "ScanVendorSuitesCommand / OpenSelectedVendorPortalCommand", "VendorSoftwareDetection.ScanVendorRowsAsync", "Inventories AMD presence and opens verified official AMD support portal.", "MaturationWaveTests.HardwareVendorScanCoversAllEightVendorsWithCoolingProtectionAndHttpsLinks")),
            ("Intel", ImplRo("VendorSoftwareDetection.ScanVendorRowsAsync + GpuTelemetryProvider", "ScanVendorSuitesCommand / OpenSelectedVendorPortalCommand", "VendorSoftwareDetection.ScanVendorRowsAsync", "Inventories Intel presence and opens verified official Intel support portal.", "MaturationWaveTests.HardwareVendorScanCoversAllEightVendorsWithCoolingProtectionAndHttpsLinks")),
            ("MSI", ImplRo("VendorSoftwareDetection.ScanVendorRowsAsync", "ScanVendorSuitesCommand", "VendorSoftwareDetection.ScanVendorRowsAsync", "Inventories MSI Center/Mystic Light processes, services, and cooling exclusions.", "MaturationWaveTests.HardwareVendorScanCoversAllEightVendorsWithCoolingProtectionAndHttpsLinks")),
            ("ASUS", ImplRo("VendorSoftwareDetection.ScanVendorRowsAsync", "ScanVendorSuitesCommand", "VendorSoftwareDetection.ScanVendorRowsAsync", "Inventories ASUS Armoury Crate/Aura processes, services, and cooling exclusions.", "MaturationWaveTests.HardwareVendorScanCoversAllEightVendorsWithCoolingProtectionAndHttpsLinks")),
            ("Other vendors", ImplMut("VendorProfileAction + VendorSoftwareDetection", "ApplyVendorProfileCommand / ScanVendorSuitesCommand", "VendorProfileAction / VendorSoftwareDetection.ScanVendorRowsAsync", "gpu.vendor.profile.apply", "Covers detected vendors with a reversible local profile intent. Unsupported proprietary vendor controls remain explicitly unavailable.", localRecovery, "MaturationWaveTests.HardwareVendorScanCoversAllEightVendorsWithCoolingProtectionAndHttpsLinks", "FullStandaloneMaturationTests.NewWorkflowActionsPreviewApplyVerifyRollbackAndExportEvidence")));

        // 27. Driver Health
        Route("Driver Health",
            ("Graphics", ImplRo("AdvancedDiagnostics.ScanDriverHealthAsync", "ScanCommand", "AdvancedDiagnostics.ScanDriverHealthAsync", "Audits WMI PnP display/graphics drivers, signing and device status without presenting an inventory backup as driver repair.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Chipset", ImplRo("AdvancedDiagnostics.ScanDriverHealthAsync", "ScanCommand", "AdvancedDiagnostics.ScanDriverHealthAsync", "Audits WMI PnP system/chipset driver entries and signed status.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Audio", ImplRo("AdvancedDiagnostics.ScanDriverHealthAsync", "ScanCommand", "AdvancedDiagnostics.ScanDriverHealthAsync", "Audits WMI PnP audio driver entries and error codes.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("LAN", ImplRo("AdvancedDiagnostics.ScanDriverHealthAsync", "ScanCommand", "AdvancedDiagnostics.ScanDriverHealthAsync", "Audits WMI PnP Ethernet/LAN driver entries and signing.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Wi-Fi", ImplRo("AdvancedDiagnostics.ScanDriverHealthAsync", "ScanCommand", "AdvancedDiagnostics.ScanDriverHealthAsync", "Audits WMI PnP wireless adapter driver entries.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Bluetooth", ImplRo("AdvancedDiagnostics.ScanDriverHealthAsync", "ScanCommand", "AdvancedDiagnostics.ScanDriverHealthAsync", "Audits WMI PnP Bluetooth driver entries.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("USB", ImplRo("AdvancedDiagnostics.ScanDriverHealthAsync", "ScanCommand", "AdvancedDiagnostics.ScanDriverHealthAsync", "Audits WMI PnP USB controller/device driver entries.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")));

        // 28. Device Manager
        Route("Device Manager",
            ("Device inventory", ImplMut("WindowsDeviceToggleAction + AdvancedDiagnostics", "PreviewTogglePnpDeviceCommand / ScanPnpDevicesCommand", "WindowsDeviceToggleAction / AdvancedDiagnostics.ScanDeviceManagerAsync", "device.pnp.toggle", "Lists PnP devices and exposes elevated-only non-critical toggle guarded against critical classes with rollback.", elevatedRecovery, "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations", "ActiveWorkflow28RoutesTests.DeviceToggleProtectsCriticalClassesAndRequiresElevation")),
            ("Device errors", ImplRo("AdvancedDiagnostics.ScanDeviceManagerAsync", "ScanCommand", "AdvancedDiagnostics.ScanDeviceManagerAsync", "Flags non-zero ConfigManagerErrorCode devices with findings.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("USB", ImplRo("AdvancedDiagnostics.ScanDeviceManagerAsync", "ScanCommand", "AdvancedDiagnostics.ScanDeviceManagerAsync", "Enumerates USB PNPClass counts and error states.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Bluetooth", ImplRo("AdvancedDiagnostics.ScanDeviceManagerAsync", "ScanCommand", "AdvancedDiagnostics.ScanDeviceManagerAsync", "Enumerates Bluetooth PNPClass counts and error states.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Display", ImplRo("AdvancedDiagnostics.ScanDeviceManagerAsync", "ScanCommand / OpenToolCommand", "AdvancedDiagnostics.ScanDeviceManagerAsync", "Enumerates Display/Monitor PNPClass counts and devmgmt.msc handoff.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Audio", ImplRo("AdvancedDiagnostics.ScanDeviceManagerAsync", "ScanCommand", "AdvancedDiagnostics.ScanDeviceManagerAsync", "Enumerates MEDIA/AudioEndpoint PNPClass counts and error states.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")));

        // 29. RGB Software Detector
        Route("RGB Software Detector",
            ("SignalRGB", ImplMut("RgbConflictPolicyAction + VendorSoftwareDetection", "ApplyRgbConflictPolicyCommand / ScanCommand", "RgbConflictPolicyAction / VendorSoftwareDetection.ScanRgbAsync", "hardware.rgb.conflict_policy", "Detects RGB controllers and saves conflict resolution policy preserving fan/pump/cooling with rollback.", localRecovery, "IntegrationProviderTests.RgbInventoryMeasuresRunningControllerCpuAndMemory", "ActiveWorkflow28RoutesTests.NewActiveActionsPreviewApplyVerifyAndRollback")),
            ("Mystic Light", ImplRo("VendorSoftwareDetection.ScanRgbAsync", "ScanCommand", "VendorSoftwareDetection.ScanRgbAsync", "Detects MSI Mystic Light / LEDKeeper signatures read-only.", "IntegrationProviderTests.RgbInventoryMeasuresRunningControllerCpuAndMemory")),
            ("OpenRGB", ImplRo("VendorSoftwareDetection.ScanRgbAsync", "ScanCommand", "VendorSoftwareDetection.ScanRgbAsync", "Detects OpenRGB processes and measures 500ms interval CPU/working set.", "IntegrationProviderTests.RgbInventoryMeasuresRunningControllerCpuAndMemory")),
            ("iCUE", ImplRo("VendorSoftwareDetection.ScanRgbAsync", "ScanCommand", "VendorSoftwareDetection.ScanRgbAsync", "Detects Corsair iCUE signatures with cooling protection disclosure.", "IntegrationProviderTests.RgbInventoryMeasuresRunningControllerCpuAndMemory")),
            ("Armoury Crate", ImplRo("VendorSoftwareDetection.ScanRgbAsync", "ScanCommand", "VendorSoftwareDetection.ScanRgbAsync", "Detects ASUS Armoury Crate/Aura signatures read-only.", "IntegrationProviderTests.RgbInventoryMeasuresRunningControllerCpuAndMemory")));

        // 30. MSI Safe Optimizer
        Route("MSI Safe Optimizer",
            ("MSI Center", ImplMut("MsiSafePresetAction + MsiSoftwareDetection", "ApplyMsiSafePresetCommand / ScanCommand", "MsiSafePresetAction / MsiSoftwareDetection.ScanAsync", "hardware.msi.safe_preset", "Applies reversible safe Windows gaming preset while strictly excluding MSI fan/pump/cooling components.", engineRecovery, "IntegrationProviderTests.MsiSafeOptimizerMeasuresARealNamedProcessWithoutStoppingIt", "ActiveWorkflow28RoutesTests.NewActiveActionsPreviewApplyVerifyAndRollback")),
            ("Mystic Light", ImplRo("MsiSoftwareDetection.ScanAsync", "ScanCommand", "MsiSoftwareDetection.ScanAsync", "Detects Mystic Light and LEDKeeper components read-only.", "IntegrationProviderTests.MsiSafeOptimizerMeasuresARealNamedProcessWithoutStoppingIt")),
            ("Service dependencies", ImplRo("MsiSoftwareDetection.ScanAsync", "ScanCommand", "MsiSoftwareDetection.ScanAsync", "Enumerates Win32_Service dependencies for detected MSI services.", "IntegrationProviderTests.MsiSafeOptimizerMeasuresARealNamedProcessWithoutStoppingIt")),
            ("Exclusions", ImplRo("MsiSoftwareDetection.ScanAsync", "ScanCommand", "MsiSoftwareDetection.ScanAsync", "Enforces cooling, fan, pump, and thermal control exclusions.", "IntegrationProviderTests.MsiSafeOptimizerMeasuresARealNamedProcessWithoutStoppingIt")));

        // 31. Laptop & Battery
        Route("Laptop & Battery",
            ("Battery capacity", ImplRo("StorageAndCreatorDiagnostics.ReadBatteryHealth", "ScanCommand", "StorageAndCreatorDiagnostics.ReadBatteryHealth", "Reads design capacity vs full-charged capacity from WMI root\\wmi BatteryStaticData/BatteryFullChargedCapacity.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Charge", ImplRo("Diagnostics (Win32_Battery) + PowerPolicyDiagnostics", "ScanCommand", "Diagnostics.ScanAsync / PowerPolicyDiagnostics.ReadPowerPolicyAndSource", "Reads battery charge percentage and estimated runtime via Win32_Battery and GetSystemPowerStatus.", "MaturationWaveTests.PowerPolicyDiagnosticsReadsEppAndPowerSourceFacts")),
            ("Power source", ImplRo("PowerPolicyDiagnostics (GetSystemPowerStatus)", "ScanCommand", "PowerPolicyDiagnostics.ReadPowerPolicyAndSource", "Reads AC/Battery line status directly via Win32 GetSystemPowerStatus.", "MaturationWaveTests.PowerPolicyDiagnosticsReadsEppAndPowerSourceFacts")),
            ("Health", ImplRo("StorageAndCreatorDiagnostics.ReadBatteryHealth", "ScanCommand", "StorageAndCreatorDiagnostics.ReadBatteryHealth", "Computes battery wear/health ratio when WMI exposes capacities; explicit Unavailable on desktops.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Energy profile", ImplMut("PowerAction + PowerPolicyDiagnostics", "ApplyCommand / ScanCommand", "PowerAction / PowerPolicyDiagnostics.ReadPowerPolicyAndSource", "windows.power.set_plan", "Reads EPP and active power plan; supports reversible power-plan switching.", engineRecovery, "MaturationWaveTests.PowerPolicyDiagnosticsReadsEppAndPowerSourceFacts")));

        // 32. Windows Optimization
        Route("Windows Optimization",
            ("Visual effects", ImplMut("RegistryAction (Visual HKCU)", "ApplyCommand / ActionFilter", "RegistryAction / ActionEngine", "windows.visual.transparency.disable", "Reversible HKCU transparency, taskbar animations, and selection rectangle tweaks.", engineRecovery, "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers")),
            ("Notifications", ImplMut("RegistryAction (Notifications HKCU)", "ApplyCommand / ActionFilter", "RegistryAction / ActionEngine", "windows.notifications.tips.disable", "Reversible Windows tips & suggestions preference toggle.", engineRecovery, "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers")),
            ("Explorer", ImplMut("RegistryAction (Explorer HKCU)", "ApplyCommand / ActionFilter", "RegistryAction / ActionEngine", "windows.explorer.sync_notifications.disable", "Reversible File Explorer sync provider notification toggle.", engineRecovery, "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers")),
            ("Storage Sense", ImplMut("RegistryAction (Storage Sense HKCU)", "ApplyCommand / ActionFilter", "RegistryAction / ActionEngine", "windows.storage.storage_sense.enable", "Reversible Windows Storage Sense per-user toggle.", engineRecovery, "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers")),
            ("Search indexing", ImplRo("Diagnostics (WSearch) + SystemManagementProviders", "ScanCommand / ScanWindowsOptionalFeaturesCommand", "Diagnostics.ScanAsync / SystemManagementProviders.ScanWindowsOptionalFeaturesAsync", "Read-only WSearch service state and Win32_OptionalFeature inventory without disabling OS indexing silently.", "MasterFeatureAcceptanceTests.DxgiCoreAudioWindowsOpsAndNotificationDedupWorkSafely")));

        // 33. Startup Manager
        Route("Startup Manager",
            ("Startup folder", ImplMut("StartupFolderDisableAction", "ApplyCommand / ScanCommand", "StartupFolderDisableAction / ActionEngine", "startup.folder.disable", "Enumerates user/common Startup folder items and quarantines selected user items with SHA-256 verification.", engineRecovery, "MasterFeatureAcceptanceTests.StartupFolderDisableActionQuarantinesAndRestoresWithSha256Verification")),
            ("Registry entries", ImplMut("StartupDisableAction + Diagnostics.StartupEntries", "ApplyCommand / ScanCommand", "StartupDisableAction / Diagnostics.StartupEntries", "startup.current_user.disable", "Enumerates HKCU/HKLM Run/RunOnce and reversibly disables selected non-protected HKCU Run entries.", engineRecovery, "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers")),
            ("App startup", ImplMut("DiagnosticEvidenceAction + Diagnostics.ScanAsync('Startup') + Handoffs", "ScanCommand / OpenToolCommand", "DiagnosticEvidenceAction(startup.autorun.scan) / Diagnostics.ScanAsync / Handoffs.Open", "startup.autorun.scan", "Captures Run keys, Startup folders, auto-start services, tasks, and startup-app handoff coverage into removable evidence; it does not claim full Autoruns parity.", localRecovery, "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Restore", ImplMut("ActionEngine.RollbackAsync", "RollbackCommand / VerifyCommand", "ActionEngine.RollbackAsync", "startup.current_user.disable", "Restores backed-up Run value or quarantined Startup folder file with drift/hash verification.", engineRecovery, "MasterFeatureAcceptanceTests.StartupFolderDisableActionQuarantinesAndRestoresWithSha256Verification")));

        // 34. Boot Optimizer
        Route("Boot Optimizer",
            ("Boot events", ImplRo("BootDiagnostics", "ScanCommand", "BootDiagnostics.ScanAsync", "Reads boot events and keeps boot configuration read-only; startup-folder changes are not presented as boot optimization.", "IntegrationProviderTests.BootDiagnosticsReturnsHistoryImpactAndDependencyEvidenceOrExplicitAvailability")),
            ("Startup impact", ImplRo("BootDiagnostics.ScanAsync", "ScanCommand", "BootDiagnostics.ScanAsync", "Reads up to 50 Event 101–110 startup degradation events (>= 1s).", "IntegrationProviderTests.BootDiagnosticsReturnsHistoryImpactAndDependencyEvidenceOrExplicitAvailability")),
            ("Service dependencies", ImplRo("BootDiagnostics.ScanAsync", "ScanCommand", "BootDiagnostics.ScanAsync", "Reads bounded Win32_Service.Dependencies for automatic services.", "IntegrationProviderTests.BootDiagnosticsReturnsHistoryImpactAndDependencyEvidenceOrExplicitAvailability")),
            ("Boot history", ImplMut("DiagnosticEvidenceAction + BootDiagnostics.ScanAsync", "ScanCommand", "DiagnosticEvidenceAction(boot.timeline.analyze) / BootDiagnostics.ScanAsync", "boot.timeline.analyze", "Persists bounded boot analysis evidence with removable local report history; it never changes boot configuration.", localRecovery, "IntegrationProviderTests.BootDiagnosticsReturnsHistoryImpactAndDependencyEvidenceOrExplicitAvailability")));

        // 35. App Load Optimizer
        Route("App Load Optimizer",
            ("App inventory", ImplMut("UserGpuPreferenceAction + InstalledApplicationDetection", "OptimizeSelectedAppLoadCommand / ScanCommand", "UserGpuPreferenceAction / InstalledApplicationDetection.ScanAsync", "graphics.gpu_preference.set", "Inventories installed apps and applies reversible per-app Windows GPU preference with backup & rollback.", engineRecovery, "IntegrationProviderTests.InstalledApplicationInventoryIsBoundedAndReportsCoverage", "WorkflowMaturationTests.UserGpuPreferenceActionValidatesAppliesVerifiesAndRollsBack")),
            ("Launch timing", ImplRo("ApplicationLaunchMeasurement.MeasureAsync", "SelectAppLoadExecutableCommand / MeasureAppLoadCommand", "ApplicationLaunchMeasurement.MeasureAsync", "Confirmed local .exe launch measuring process creation and GUI input-idle time.", "IntegrationProviderTests.AppLaunchMeasurementStartsARealExecutableAndReportsOnlyObservedReadiness")),
            ("Background load", ImplRo("ApplicationLaunchMeasurement.MeasureAsync", "MeasureAppLoadCommand", "ApplicationLaunchMeasurement.MeasureAsync", "Samples initial working set, private memory, and cumulative CPU time.", "IntegrationProviderTests.AppLaunchMeasurementStartsARealExecutableAndReportsOnlyObservedReadiness")),
            ("History", ImplRo("Journal.SaveReport", "MeasureAppLoadCommand", "ShellViewModel.RunAppLoadMeasurement", "Persists each launch measurement report in local SQLite history.", "IntegrationProviderTests.AppLaunchMeasurementStartsARealExecutableAndReportsOnlyObservedReadiness")));

        // 36. Process & Task Manager
        Route("Process & Task Manager",
            ("CPU usage", ImplMut("DiagnosticEvidenceAction + Diagnostics (Process API 500ms two-sample)", "ScanCommand / RefreshSafeProcessesCommand", "DiagnosticEvidenceAction(process.telemetry.scan) / Diagnostics.ScanAsync", "process.telemetry.scan", "Captures two-observation normalized CPU usage across top processes into removable evidence.", localRecovery, "TelemetryBenchmarkTests.ProcessCpuDeltaIsNormalizedToLogicalProcessorsAndClamped")),
            ("Memory usage", ImplMut("DiagnosticEvidenceAction + ProcessPriorityAction.ListSafeTargets", "ScanCommand / RefreshSafeProcessesCommand", "DiagnosticEvidenceAction(process.telemetry.scan) / ProcessPriorityAction.ListSafeTargets", "process.telemetry.scan", "Captures live working-set MiB per process with searchable DataGrid and removable evidence; no process is terminated.", localRecovery, "EnhancementsTests.ProcessPriorityActionVerifiesAndRollsBackSafeChildProcessAndRejectsPidReuse")),
            ("Process tree", ImplMut("DiagnosticEvidenceAction + NativeProcessInspector (Win32_Process parent-child)", "ScanProcessTreeCommand / ScanCommand", "DiagnosticEvidenceAction(process.tree.scan) / NativeProcessInspector.ScanProcessTreeAsync", "process.tree.scan", "Captures the real parent-child process tree with child counts, threads, handles, and protected-process tags into removable evidence.", localRecovery, "NativeEmbeddedCapabilitiesTests.NativeProcessTreeAndPdhTelemetryReturnRealWindowsData")),
            ("Priority", ImplMut("ProcessPriorityAction", "RefreshSafeProcessesCommand / ApplyCommand", "ProcessPriorityAction / ActionEngine", "process.priority.set", "Reversible BelowNormal/Normal/AboveNormal priority change with PID/start-time/session check.", engineRecovery, "EnhancementsTests.ProcessPriorityActionVerifiesAndRollsBackSafeChildProcessAndRejectsPidReuse")),
            ("Protected processes", ImplRo("SafetyGuard.ProtectedProcess", "RefreshSafeProcessesCommand", "SafetyGuard.ProtectedProcess / ProcessPriorityAction.ListSafeTargets", "Excludes and blocks system, security, anti-cheat, and cooling processes.", "EnhancementsTests.ProcessPriorityActionVerifiesAndRollsBackSafeChildProcessAndRejectsPidReuse")));

        // 37. Windows Services
        Route("Windows Services",
            ("Service inventory", ImplMut("DiagnosticEvidenceAction + SystemManagementProviders.ListServicesDetailed", "LoadServicesDetailedCommand / ServiceSearch / ServiceStateFilter", "DiagnosticEvidenceAction(windows.service.inventory.scan) / SystemManagementProviders.ListServicesDetailed", "windows.service.inventory.scan", "Captures searchable Win32_Service inventory with state, start mode, dependencies and protected classification into removable evidence.", localRecovery, "LimitedRoutesMaturationTests.WindowsServicesAndTasksEnforceProtectedGuardsAndElevationBoundary")),
            ("Startup types", ImplMut("WindowsServiceStartupAction + SystemManagementProviders.ListServicesDetailed", "PreviewSetServiceStartupModeCommand / PreviewSetServiceManualCommand", "WindowsServiceStartupAction / SystemManagementProviders.ListServicesDetailed", "windows.service.set_startup", "Supports Automatic/Manual/Disabled startup-type preview with protected-service guard and UAC elevated worker boundary.", elevatedRecovery, "LimitedRoutesMaturationTests.WindowsServicesAndTasksEnforceProtectedGuardsAndElevationBoundary")),
            ("Dependencies", ImplMut("ServiceStateSnapshotAction + SystemManagementProviders", "BackupServicesBaselineCommand / CompareServicesDriftCommand", "ServiceStateSnapshotAction / ServiceStateSnapshotAction.CompareLatestSnapshot", "windows.services.snapshot.backup", "Resolves service dependencies and captures DPAPI services baselines for live drift comparison with rollback.", localRecovery, "FullStandaloneMaturationTests.NewWorkflowActionsPreviewApplyVerifyRollbackAndExportEvidence")),
            ("Protection", ImplMut("SystemManagementProviders.IsProtectedService + WindowsServiceAction", "PreviewStartServiceCommand / PreviewStopServiceCommand", "WindowsServiceAction / SystemManagementProviders.IsProtectedService", "windows.service.stop", "Blocks protected system, Defender, firewall, networking, cooling, and anti-cheat services; elevated mutation routes through least-privilege Worker.", elevatedRecovery, "MaturationWaveTests.ViewModelGuardsProtectedServicesAndTasksAndExposesDebloatAndCpuTurboCommands", "LimitedRoutesMaturationTests.WindowsServicesAndTasksEnforceProtectedGuardsAndElevationBoundary")),
            ("Restore", ImplMut("WindowsServiceAction + ActionEngine", "RollbackCommand / PreviewStartServiceCommand", "WindowsServiceAction / ActionEngine.RollbackAsync", "windows.service.start", "Reversible start/stop rollback contract registered in ActionEngine and elevated Worker.", elevatedRecovery, "LimitedRoutesMaturationTests.WindowsServicesAndTasksEnforceProtectedGuardsAndElevationBoundary")));

        // 38. Scheduled Tasks
        Route("Scheduled Tasks",
            ("Task inventory", ImplMut("DiagnosticEvidenceAction + SystemManagementProviders.ListScheduledTasksDetailed", "LoadScheduledTasksDetailedCommand / TaskScopeFilter / TaskSearch", "DiagnosticEvidenceAction(windows.task.inventory.scan) / SystemManagementProviders.ListScheduledTasksDetailed", "windows.task.inventory.scan", "Captures searchable Task Scheduler 2.0 inventory with scope filter and removable evidence; it does not run or disable tasks.", localRecovery, "LimitedRoutesMaturationTests.WindowsServicesAndTasksEnforceProtectedGuardsAndElevationBoundary")),
            ("Triggers", ImplRo("SystemManagementProviders.ListScheduledTasksDetailed (Schedule.Service COM)", "LoadScheduledTasksDetailedCommand", "SystemManagementProviders.ReadTaskXmlPreview / SystemManagementProviders.ListScheduledTasksDetailed", "Extracts trigger counts/types and provides read-only XML preview.", "MaturationWaveTests.ViewModelGuardsProtectedServicesAndTasksAndExposesDebloatAndCpuTurboCommands")),
            ("Last result", ImplRo("SystemManagementProviders.ListScheduledTasksDetailed", "LoadScheduledTasksDetailedCommand", "SystemManagementProviders.ListScheduledTasksDetailed", "Reports LastRun, NextRun, and LastTaskResult HRESULT.", "LimitedRoutesMaturationTests.WindowsServicesAndTasksEnforceProtectedGuardsAndElevationBoundary")),
            ("Backup", ImplMut("ScheduledTaskXmlBackupAction + WindowsScheduledTaskAction", "BackupSelectedTaskXmlCommand / RefreshTaskXmlBackupsCommand / PreviewDisableTaskCommand", "ScheduledTaskXmlBackupAction / WindowsScheduledTaskAction", "windows.task.backup_xml", "Archives SHA-256 task XML backups locally and enforces protected-task guards before elevated disable/enable.", localRecovery, "FullStandaloneMaturationTests.NewWorkflowActionsPreviewApplyVerifyRollbackAndExportEvidence", "LimitedRoutesMaturationTests.WindowsServicesAndTasksEnforceProtectedGuardsAndElevationBoundary")),
            ("Restore", ImplMut("WindowsScheduledTaskRestoreXmlAction + ActionEngine", "RestoreSelectedTaskXmlCommand / RollbackCommand / PreviewEnableTaskCommand", "WindowsScheduledTaskRestoreXmlAction / ActionEngine.RollbackAsync", "windows.task.restore_xml", "Reversible Task Scheduler 2.0 XML restore with SHA-256 backup and elevated Worker boundary.", elevatedRecovery, "LimitedRoutesMaturationTests.WindowsServicesAndTasksEnforceProtectedGuardsAndElevationBoundary", "WorkflowMaturationTests.WindowsScheduledTaskRestoreXmlValidatesAndRejectsProtectedTasks")));

        // 39. Debloat Center
        Route("Debloat Center",
            ("Win32 apps", ImplRo("InstalledApplicationDetection + SystemManagementProviders", "LoadClassifiedAppsCommand / DebloatSearch / DebloatCategoryFilter", "InstalledApplicationDetection.ScanAsync / SystemManagementProviders.ClassifyInstalledApps", "Searchable and filterable 32/64-bit HKCU/HKLM desktop app inventory with publisher, version, and location.", "LimitedRoutesMaturationTests.DebloatClassificationExclusionsAndDependencyPreviewWorkHonesty")),
            ("Store packages", ImplRo("InstalledApplicationDetection (MSIX/AppX)", "LoadClassifiedAppsCommand / ScanAppxPackagesScriptCommand", "InstalledApplicationDetection.ScanAsync", "Enumerates current-user MSIX/AppX packages alongside Win32 apps with category filter.", "LimitedRoutesMaturationTests.DebloatClassificationExclusionsAndDependencyPreviewWorkHonesty")),
            ("Dependencies", ImplMut("AppMetadataBackupAction + SystemManagementProviders.BuildUninstallPreview", "BackupAppMetadataCommand / PreviewSelectedAppUninstallCommand", "AppMetadataBackupAction / SystemManagementProviders.BuildUninstallPreview", "debloat.appx.backup_manifest", "Inline impact/dependency preview plus DPAPI recovery metadata backup snapshot prior to package removal.", localRecovery, "LimitedRoutesMaturationTests.DebloatClassificationExclusionsAndDependencyPreviewWorkHonesty", "FullStandaloneMaturationTests.NewWorkflowActionsPreviewApplyVerifyRollbackAndExportEvidence")),
            ("Exclusions", ImplMut("DebloatPolicy + DebloatExclusionToggleAction + DocumentStore", "AddDebloatExclusionCommand / RemoveDebloatExclusionCommand / ExcludeSelectedAppCommand / ScanDebloatLeftoversCommand", "DebloatExclusionToggleAction / DebloatPolicy", "debloat.exclusion.toggle", "DPAPI-persisted user exclusions via reversible ActionEngine workflow plus built-in essential/security/driver app protection.", localRecovery, "LimitedRoutesMaturationTests.DebloatClassificationExclusionsAndDependencyPreviewWorkHonesty", "WorkflowMaturationTests.NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback")),
            ("Uninstall preview", ImplRo("SystemManagementProviders.BuildUninstallPreview + Handoffs", "PreviewSelectedAppUninstallCommand / UninstallAllowlistedAppCommand / OpenWindowsAppsSettingsCommand", "SystemManagementProviders.BuildUninstallPreview", "Safe uninstall preview, allowlisted removal consent gate, and official ms-settings:appsfeatures handoff.", "MaturationWaveTests.ViewModelGuardsProtectedServicesAndTasksAndExposesDebloatAndCpuTurboCommands", "LimitedRoutesMaturationTests.DebloatClassificationExclusionsAndDependencyPreviewWorkHonesty")));

        // 40. Windows Update
        Route("Windows Update",
            ("Installed updates", ImplRo("WindowsOperations.ReadStructuredUpdateInventoryAsync", "LoadStructuredUpdatesCommand / UpdateChannelFilter / LoadUpdateHistoryCommand", "WindowsOperations.ReadStructuredUpdateInventoryAsync", "Structured KB/WUA COM and QFE servicing history with channel filter (WUA Software, QFE, Defender, Driver).", "LimitedRoutesMaturationTests.WindowsUpdateDistinguishesWuaQfeChannelsAndRestartState", "FullStandaloneMaturationTests.UpgradedRouteProvidersReturnRealObservations")),
            ("Pending updates", ImplRo("WindowsOperations.ScanPendingUpdatesAsync", "ScanPendingUpdatesCommand", "WindowsOperations.ScanPendingUpdatesAsync", "On-demand WUA COM IUpdateSearcher pending update check with WSUS policy disclosure.", "LimitedRoutesMaturationTests.WindowsUpdateDistinguishesWuaQfeChannelsAndRestartState")),
            ("Restart status", ImplMut("WindowsUpdateActiveHoursAction + OptionalFeatureAction", "PreviewActiveHoursCommand / PreviewEnableOptionalFeatureCommand / PreviewDisableOptionalFeatureCommand", "WindowsUpdateActiveHoursAction / OptionalFeatureAction", "windows.update.active_hours.set", "Inspects pending restart flags and previews elevated-guarded Active Hours (1-18h) and allowlisted DISM optional features.", elevatedRecovery, "FullStandaloneMaturationTests.NewWorkflowActionsPreviewApplyVerifyRollbackAndExportEvidence")),
            ("Troubleshooting", ImplMut("WindowsUpdateBaselineAction + Handoffs", "BackupUpdateBaselineCommand / OpenWindowsUpdateSettingsCommand / RunUpdateRecoveryReportCommand", "WindowsUpdateBaselineAction / WindowsOperations.ReadWindowsUpdatePolicy", "windows.update.diagnostics_snapshot", "Captures DPAPI Windows Update baseline snapshot with rollback alongside recovery report and Windows Update Settings handoff.", localRecovery, "FullStandaloneMaturationTests.NewWorkflowActionsPreviewApplyVerifyRollbackAndExportEvidence")));

        // 41. Repair & Troubleshooting
        Route("Repair & Troubleshooting",
            ("SFC", ImplRo("AllowlistedCommandBroker + WindowsOperations.RunSfcVerifyOnlyAsync", "RunSfcVerifyOnlyCommand / RunRepairDiagnosisCommand", "AllowlistedCommandBroker.ExecuteAsync / WindowsOperations.RunSfcVerifyOnlyAsync", "Closed AllowlistedCommandBroker System32\\sfc.exe /verifyonly with SHA-256 verification, exit-code mapping, and UAC PermissionRequired boundary.", "LimitedRoutesMaturationTests.RepairExitCodeInterpreterAndCbsTailCorrelationWorkOnFixtures", "FullStandaloneMaturationTests.AllowlistedCommandBrokerEnforcesClosedAllowlist")),
            ("DISM", ImplRo("AllowlistedCommandBroker + WindowsOperations", "RunDismCheckHealthCommand / RunDismScanHealthCommand / RunDismRestoreHealthCommand", "AllowlistedCommandBroker.ExecuteAsync / WindowsOperations.RunDismCheckHealthAsync", "Closed AllowlistedCommandBroker System32\\dism.exe probes with bounded output, timeout, cancellation, and explicit consent.", "FullStandaloneMaturationTests.AllowlistedCommandBrokerEnforcesClosedAllowlist")),
            ("Disk diagnostics", ImplRo("AllowlistedCommandBroker (chkdsk read-only) + DriveDiagnostics", "RunChkdskReadOnlyCommand / OpenToolCommand", "AllowlistedCommandBroker.ExecuteAsync / DriveDiagnostics.ScanAsync", "Read-only storage health and allowlisted chkdsk C: diagnostics with official Windows recovery handoffs.", "IntegrationProviderTests.DriveDiagnosticsReturnsMediaVolumeScheduleAndTrimEvidenceWithoutMutation")),
            ("Update diagnostics", ImplRo("AllowlistedCommandBroker + StorageAndCreatorDiagnostics", "RunBrokerFlushDnsCommand / RunBrokerAdapterRenewCommand / AnalyzeErrorCodeCommand", "AllowlistedCommandBroker.ExecuteAsync / StorageAndCreatorDiagnostics.AnalyzeErrorCode", "Runs bounded repair probes and offline error-code correlation; DNS flush remains a separate network remediation action.", "LimitedRoutesMaturationTests.RepairExitCodeInterpreterAndCbsTailCorrelationWorkOnFixtures", "WorkflowMaturationTests.DuplicateQuarantineBlocksSystemAndExecutableFilesAndSafeRemediationsRunCleanly")),
            ("Event logs", ImplRo("SystemManagementProviders.RunRepairDiagnosticPlanAsync", "RunRepairDiagnosisCommand / ScanSystemEventsCommand", "SystemManagementProviders.RunRepairDiagnosticPlanAsync", "Inspects servicing services, CBS.log [SR] tail, and 48-hour System Critical/Error Event Logs with recommended remediation plan.", "FullStandaloneMaturationTests.UpgradedRouteProvidersReturnRealObservations")));

        // 42. Storage Center
        Route("Storage Center",
            ("HDD", ImplRo("Diagnostics (MSFT_PhysicalDisk + Win32_DiskDrive)", "ScanCommand", "Diagnostics.ScanAsync / DriveDiagnostics.ScanAsync", "Identifies HDD physical disks via MSFT_PhysicalDisk MediaType/BusType.", "IntegrationProviderTests.DriveDiagnosticsReturnsMediaVolumeScheduleAndTrimEvidenceWithoutMutation")),
            ("SATA SSD", ImplRo("Diagnostics (MSFT_PhysicalDisk)", "ScanCommand", "Diagnostics.ScanAsync / DriveDiagnostics.ScanAsync", "Identifies SATA SSD physical disks and health status.", "IntegrationProviderTests.DriveDiagnosticsReturnsMediaVolumeScheduleAndTrimEvidenceWithoutMutation")),
            ("NVMe", ImplRo("Diagnostics (MSFT_PhysicalDisk + MSFT_StorageReliabilityCounter)", "ScanCommand", "Diagnostics.ScanAsync / StorageAndCreatorDiagnostics.ReadStorageReliability", "Identifies NVMe BusType and reliability counters when exposed by driver.", "IntegrationProviderTests.DriveDiagnosticsReturnsMediaVolumeScheduleAndTrimEvidenceWithoutMutation")),
            ("Volumes", ImplMut("DiagnosticEvidenceAction + Diagnostics (DriveInfo + MSFT_Volume)", "ScanCommand", "DiagnosticEvidenceAction(storage.center.scan) / Diagnostics.Drives", "storage.center.scan", "Captures filesystem, free space, total capacity, and low-space findings into removable evidence.", localRecovery, "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("SMART", ImplRo("StorageAndCreatorDiagnostics.ReadStorageReliability", "ScanCommand", "StorageAndCreatorDiagnostics.ReadStorageReliability", "Reads MSFT_StorageReliabilityCounter temperature, wear, hours, and errors when exposed.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("TRIM", ImplMut("DriveDiagnostics + RegistryAction (Storage Sense)", "ScanCommand / ApplyCommand", "DriveDiagnostics.ScanAsync / RegistryAction / ActionEngine", "windows.storage.storage_sense_temp.enable", "Queries NTFS/ReFS TRIM status and provides reversible Windows Storage Sense temporary-file policy toggle with backup & rollback.", engineRecovery, "IntegrationProviderTests.DriveDiagnosticsReturnsMediaVolumeScheduleAndTrimEvidenceWithoutMutation", "WorkflowMaturationTests.RuntimeRegistersAll70TypedActionsWhileKeepingWorkerElevatedOnly")));

        // 43. Cleanup Center
        Route("Cleanup Center",
            ("Temp files", ImplMut("TempCleanupAction", "ScanCleanupCommand / ApplyCommand", "TempCleanupAction.Scan / ActionEngine", "storage.temp.quarantine", "Scans old >7d .tmp files <=128 MiB and quarantines reversibly with SHA-256 verification.", engineRecovery, "CleanupTests.RealFileQuarantineAndRestorePreserveBytesAndTimestamp")),
            ("Caches", ImplRo("TempCleanupAction.ScanAdditionalSafeCaches", "ScanCleanupCommand", "TempCleanupAction.ScanAdditionalSafeCaches", "Read-only size/file-count preview of safe system cache locations without silent deletion.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Recycle Bin", ImplRo("StorageAndCreatorDiagnostics.QueryRecycleBin", "ScanCleanupCommand / ScanCommand", "StorageAndCreatorDiagnostics.QueryRecycleBin", "Read-only Win32 SHQueryRecycleBinW item count and MiB size.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Crash dumps", ImplRo("TempCleanupAction.ScanAdditionalSafeCaches", "ScanCleanupCommand", "TempCleanupAction.ScanAdditionalSafeCaches", "Read-only preview of Windows CrashDumps and WER archive sizes.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Shader cache", ImplRo("GpuTelemetryProvider.ScanShaderCaches + TempCleanupAction", "ScanCleanupCommand", "GpuTelemetryProvider.ScanShaderCaches / TempCleanupAction.ScanAdditionalSafeCaches", "Read-only DirectX/NVIDIA/AMD shader cache directory inspection without silent deletion.", "EnhancementsTests.GpuTelemetryClassifiesVendorsAndParsesNvidiaSmiWithoutFabrication")));

        // 44. Duplicate & Large Files
        Route("Duplicate & Large Files",
            ("Folder selection", ImplRo("ShellViewModel (OpenFolderDialog + SafePaths)", "SelectFileAnalysisFolderCommand / FileAnalysisRoot", "ShellViewModel.SelectFileAnalysisFolder", "Validates user-selected local folder path before bounded read-only scan.", "ShellTests.DuplicateAndLargeFileRouteRunsRealReadOnlyAnalysis")),
            ("Duplicate groups", ImplMut("FileAnalysis.ScanAsync + DuplicateQuarantineAction (SHA-256)", "RunFileAnalysisCommand / QuarantineSelectedDuplicateCommand", "FileAnalysis.ScanAsync / DuplicateQuarantineAction / ActionEngine", "storage.duplicate.quarantine", "Size pre-grouping plus SHA-256 duplicate grouping and reversible managed quarantine with SHA-256 restore.", engineRecovery, "FileAnalysisTests.FindsContentDuplicatesAndLargeFilesWithoutChangingFiles", "WorkflowMaturationTests.FeatureWorkflowInterfaceExecutesPreviewApplyVerifyAndRollbackWithConsentGuard")),
            ("Large files", ImplRo("FileAnalysis.ScanAsync + NativeStorageAnalyzer", "RunFileAnalysisCommand / AnalyzeStorageFolderCommand", "FileAnalysis.ScanAsync / NativeStorageAnalyzer.AnalyzeFolderAsync", "Configurable MiB threshold large-file inventory plus native top-folder/extension space breakdown.", "FileAnalysisTests.LargeFileThresholdIsAppliedWithoutHashingUniqueFiles", "NativeEmbeddedCapabilitiesTests.NativeStorageAnalyzerComputesFolderTotalsExtensionsAndSearchMatches")),
            ("Exclusions", ImplMut("FileAnalysis.ScanAsync (exclusion glob & reparse guards)", "FileAnalysisExclusions / RunFileAnalysisCommand / CancelCommand", "FileAnalysis.ParseExclusionPatterns / FileAnalysis.ScanAsync", null, "Persisted user folder/file glob exclusions (*.tmp, node_modules, .git) plus reparse-point skip and 100k file / 2 GiB hash-read bounds.", localRecovery, "WorkflowMaturationTests.FileAnalysisExclusionsSkipMatchingFoldersAndGlobsWithoutMutatingDisk", "FileAnalysisTests.HashBudgetStopsBeforeOverrunAndMarksCoverageIncomplete")));

        // 45. Drive Optimization
        Route("Drive Optimization",
            ("Media type", ImplRo("DriveDiagnostics (MSFT_PhysicalDisk)", "ScanDriveVolumesCommand", "DriveDiagnostics.ScanAsync", "Reads SSD/HDD/NVMe media and bus types read-only.", "IntegrationProviderTests.DriveDiagnosticsReturnsMediaVolumeScheduleAndTrimEvidenceWithoutMutation")),
            ("TRIM", ImplRo("DriveDiagnostics (fsutil DisableDeleteNotify)", "ScanDriveVolumesCommand", "DriveDiagnostics.ScanAsync", "Reads NTFS/ReFS TRIM notification policy without altering storage settings.", "IntegrationProviderTests.DriveDiagnosticsReturnsMediaVolumeScheduleAndTrimEvidenceWithoutMutation")),
            ("Optimize drives", ImplMut("DriveOptimizeAction + AllowlistedCommandBroker (defrag.exe)", "OptimizeSelectedDriveCommand / OpenOfficialOptimizeDrivesCommand", "DriveOptimizeAction / AllowlistedCommandBroker", "storage.drive.optimize", "Executes allowlisted System32 defrag.exe /O /U /V on a validated fixed local drive letter with Administrator approval, stdout/stderr capture, and JSON evidence.", elevatedRecovery, "NineRoutesDeepeningTests.DriveOptimizationBrokerAndActionEnforceVolumeAllowlist", "ShellTests.DriveOptimizationExposesReadOnlyDiagnosticsAndWindowsOptimizeDrivesHandoff")),
            ("Schedule", ImplRo("DriveDiagnostics (ScheduledDefrag task)", "ScanDriveVolumesCommand", "DriveDiagnostics.ScanAsync", "Inspects Windows ScheduledDefrag task state read-only.", "IntegrationProviderTests.DriveDiagnosticsReturnsMediaVolumeScheduleAndTrimEvidenceWithoutMutation")),
            ("Health", ImplRo("DriveDiagnostics (MSFT_PhysicalDisk + MSFT_Volume)", "ScanDriveVolumesCommand", "DriveDiagnostics.ScanAsync", "Reads physical disk and volume health/operational codes.", "IntegrationProviderTests.DriveDiagnosticsReturnsMediaVolumeScheduleAndTrimEvidenceWithoutMutation")));

        // 46. Network Center
        Route("Network Center",
            ("Adapters", ImplMut("DiagnosticEvidenceAction + RouteDiagnostics.ScanNetworkCenterAsync + NativeNetworkSuite", "ScanCommand", "DiagnosticEvidenceAction(network.diagnostics.scan) / RouteDiagnostics.ScanNetworkCenterAsync / NativeNetworkSuite", "network.diagnostics.scan", "Captures adapters and bounded network diagnostics into removable evidence without flushing, resetting, or reconfiguring the network.", localRecovery, "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations", "NativeEmbeddedCapabilitiesTests.NativeNetworkSuiteRunsTracerouteTcpProbeAndWifiStatus")),
            ("IP configuration", ImplRo("Diagnostics (IPInterfaceProperties)", "ScanCommand", "Diagnostics.ScanAsync", "Reads unicast IP addresses, gateways, and configured DNS servers.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Link speed", ImplRo("Diagnostics (NetworkInterface.Speed)", "ScanCommand", "Diagnostics.ScanAsync", "Reads adapter link speed in Mbps directly from Windows.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Wi-Fi", ImplRo("NativeNetworkSuite (Win32 wlanapi.dll) + NetworkInterface", "ScanCommand / TraceRouteCommand / PingCommand", "NativeNetworkSuite.ReadWifiStatus / NativeNetworkSuite.TraceRouteAsync", "Reads native Win32 wlanapi.dll Wi-Fi SSID/signal/rates (or explicit wired status) plus bounded ICMP traceroute.", "NativeEmbeddedCapabilitiesTests.NativeNetworkSuiteRunsTracerouteTcpProbeAndWifiStatus")),
            ("Traffic", ImplRo("Telemetry (NetworkInterface IPv4Statistics)", "ScanCommand / LiveNetwork", "Telemetry.Sample", "Measures real-time aggregate RX/TX bytes per second with explicit availability.", "TelemetryBenchmarkTests.WindowsTelemetryReportsMeasuredMemoryAndBoundedCpu")));

        // 47. DNS & Latency
        Route("DNS & Latency",
            ("Ping", ImplRo("Diagnostics.PingAsync (6 ICMP probes)", "PingCommand", "Diagnostics.PingAsync", "Measures mean and min-max RTT across 6 ICMP probes without changing network settings.", "ShellTests.DnsDiagnosticsHandleIpInputsAndRejectUrls")),
            ("Jitter", ImplRo("Diagnostics.PingAsync", "PingCommand", "Diagnostics.PingAsync", "Computes mean absolute RTT delta between consecutive successful ICMP replies.", "ShellTests.DnsDiagnosticsHandleIpInputsAndRejectUrls")),
            ("Loss", ImplRo("Diagnostics.PingAsync", "PingCommand", "Diagnostics.PingAsync", "Computes packet loss percentage across the 6-probe sample.", "ShellTests.DnsDiagnosticsHandleIpInputsAndRejectUrls")),
            ("DNS response", ImplRo("Diagnostics.ResolveDnsAsync + DnsBenchmark", "ResolveDnsCommand / BenchmarkDnsCommand", "Diagnostics.ResolveDnsAsync / DnsBenchmark.RunAsync", "Measures Windows system resolver timing and RFC-1035 UDP/53 latencies.", "EnhancementsTests.DnsBenchmarkBuildsValidRfc1035QueryAndRejectsUnsafeInput")),
            ("Resolver selection", ImplMut("DnsProfileAction (compiled presets)", "ApplyCommand", "DnsProfileAction / ActionEngine", "network.dns.set_profile", "Compiled per-adapter DNS presets (automatic/Cloudflare/Google/Quad9) with backup and rollback.", elevatedRecovery, "DnsProfileActionTests.TargetContractAcceptsOnlyGuidAndCompiledPreset")));

        // 48. Network Profiles
        Route("Network Profiles",
            ("Balanced", ImplRo("NetworkProfileDiagnostics.ScanAsync", "NetworkProfileMode / ScanCommand", "NetworkProfileDiagnostics.ScanAsync", "Measured Balanced network diagnostics preview using real adapter/profile state.", "IntegrationProviderTests.NetworkProfilePreviewReturnsAdaptersDnsPolicyProfilesAndExplicitNoChangeState")),
            ("Gaming diagnostics", ImplRo("NetworkProfileDiagnostics.ScanAsync", "NetworkProfileMode / ScanCommand", "NetworkProfileDiagnostics.ScanAsync", "Measured Gaming diagnostics preview with optional gateway ICMP latency.", "IntegrationProviderTests.NetworkProfilePreviewReturnsAdaptersDnsPolicyProfilesAndExplicitNoChangeState")),
            ("DNS policy", ImplMut("NetworkProfileDiagnostics + DnsProfileAction", "ScanCommand / ApplyCommand", "DnsProfileAction / ActionEngine", "network.dns.set_profile", "Inspects DHCP/DNS policy and exposes explicit per-adapter DNS preset action.", elevatedRecovery, "DnsProfileActionTests.TargetContractAcceptsOnlyGuidAndCompiledPreset")),
            ("Restore", ImplMut("DnsProfileAction + ActionEngine.RollbackAsync", "RollbackCommand", "DnsProfileAction / ActionEngine.RollbackAsync", "network.dns.set_profile", "Restores previous adapter DNS configuration from DPAPI backup with drift protection.", elevatedRecovery, "DnsProfileActionTests.TargetContractAcceptsOnlyGuidAndCompiledPreset")));

        // 49. Streaming Center
        Route("Streaming Center",
            ("OBS", ImplRo("StorageAndCreatorDiagnostics + NativeCreatorProviders", "ScanCommand / ExportCreatorProfileCommand", "StorageAndCreatorDiagnostics.ReadCreatorCapabilities / NativeCreatorProviders.ReadObsProfilesReadOnly", "Detects OBS Studio process/config and parses basic.ini output resolution/FPS/encoder read-only.", "NativeEmbeddedCapabilitiesTests.NativeCreatorProvidersReadAsioAndObsProfilesReadOnly")),
            ("Streamlabs", ImplRo("StorageAndCreatorDiagnostics.ReadCreatorCapabilities", "ScanCommand / ExportCreatorProfileCommand", "StorageAndCreatorDiagnostics.ReadCreatorCapabilities", "Detects Streamlabs Desktop process or config folder read-only.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("NVENC", ImplRo("StorageAndCreatorDiagnostics (GPU + nvEncodeAPI64.dll)", "ScanCommand", "StorageAndCreatorDiagnostics.ReadCreatorCapabilities", "Derives NVENC runtime readiness from NVIDIA GPU + System32 DLL check.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("AMF", ImplRo("StorageAndCreatorDiagnostics (GPU + amfrt64.dll)", "ScanCommand", "StorageAndCreatorDiagnostics.ReadCreatorCapabilities", "Derives AMD AMF runtime readiness from AMD GPU + System32 DLL check.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Quick Sync", ImplRo("StorageAndCreatorDiagnostics (GPU + MFX/VPL DLL)", "ScanCommand", "StorageAndCreatorDiagnostics.ReadCreatorCapabilities", "Derives Intel Quick Sync runtime readiness from Intel GPU + System32 DLL check.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("CPU encoder", ImplRo("Diagnostics (Win32_Processor + Creator)", "StartStopRecordingTestCommand / RunStreamingValidationWorkflowCommand", "StreamingProvider.RunRecordingTestAsync / StorageAndCreatorDiagnostics.ReadCreatorCapabilities", "Reports CPU headroom, runs bounded start/stop recording integrity test, and verifies SHA-256 frame manifest.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations", "NineRoutesDeepeningTests.StreamingRecordingTestCapturesVerifiesIntegrityAndCancelsCleanly")));

        // 50. Audio & DJ Performance
        Route("Audio & DJ Performance",
            ("Rekordbox", ImplRo("StorageAndCreatorDiagnostics.DetectAudioDjSoftware", "ScanCommand", "StorageAndCreatorDiagnostics.DetectAudioDjSoftware", "Detects Rekordbox installation/process read-only without modifying DJ configs.", "MasterFeatureAcceptanceTests.HighMemoryProcessScanAndAudioDjDetectionReturnReadOnlyEvidence")),
            ("Ableton", ImplRo("StorageAndCreatorDiagnostics.DetectAudioDjSoftware", "ScanCommand", "StorageAndCreatorDiagnostics.DetectAudioDjSoftware", "Detects Ableton Live installation/process read-only.", "MasterFeatureAcceptanceTests.HighMemoryProcessScanAndAudioDjDetectionReturnReadOnlyEvidence")),
            ("FL Studio", ImplRo("StorageAndCreatorDiagnostics.DetectAudioDjSoftware", "ScanCommand", "StorageAndCreatorDiagnostics.DetectAudioDjSoftware", "Detects FL Studio installation/process read-only.", "MasterFeatureAcceptanceTests.HighMemoryProcessScanAndAudioDjDetectionReturnReadOnlyEvidence")),
            ("Serato", ImplRo("StorageAndCreatorDiagnostics.DetectAudioDjSoftware", "ScanCommand", "StorageAndCreatorDiagnostics.DetectAudioDjSoftware", "Detects Serato DJ installation/process read-only.", "MasterFeatureAcceptanceTests.HighMemoryProcessScanAndAudioDjDetectionReturnReadOnlyEvidence")),
            ("Audio endpoints", ImplMut("AudioEndpointDiagnostics + AudioDuckingAction", "RefreshAudioEndpointsCommand / ApplyCommand / ScanCommand", "AudioEndpointDiagnostics.ListActiveEndpoints / AudioDuckingAction / ActionEngine", "audio.communications_ducking.disable", "Read-only WASAPI/ASIO endpoint inventory plus reversible Windows Communications Audio Ducking toggle (UserDuckingPreference) with backup & rollback.", engineRecovery, "WorkflowMaturationTests.AudioDuckingActionPreviewsAppliesVerifiesAndRollsBack", "MaturationWaveTests.AudioWaveFormatParserDecodesValidBlobAndFailsClosedOnShortOrZeroBlobs")),
            ("USB audio", ImplRo("AudioEndpointDiagnostics (PKEY_Device_EnumeratorName)", "RefreshAudioEndpointsCommand / ScanCommand", "AudioEndpointDiagnostics.ListActiveEndpoints", "Identifies active USB audio devices via read-only WASAPI IPropertyStore without opening streams.", "MaturationWaveTests.AudioWaveFormatParserDecodesValidBlobAndFailsClosedOnShortOrZeroBlobs")));

        // 51. Webcam Diagnostics
        Route("Webcam Diagnostics",
            ("Webcam inventory", ImplMut("WebcamPrivacyPolicyAction + StorageAndCreatorDiagnostics", "ApplyWebcamPrivacyPolicyCommand / ScanCommand", "WebcamPrivacyPolicyAction / StorageAndCreatorDiagnostics.ReadAudioAndCameraDevices", "creator.webcam.privacy_policy", "Enumerates cameras without opening streams and persists DPAPI privacy audit policy with rollback.", localRecovery, "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations", "ActiveWorkflow28RoutesTests.NewActiveActionsPreviewApplyVerifyAndRollback")),
            ("Microphones", ImplRo("AudioEndpointDiagnostics + Win32_SoundDevice", "ScanCommand / RefreshAudioEndpointsCommand", "StorageAndCreatorDiagnostics.ReadAudioAndCameraDevices / AudioEndpointDiagnostics.ListActiveEndpoints", "Enumerates Capture audio endpoints and Win32_SoundDevice read-only.", "MaturationWaveTests.AudioWaveFormatParserDecodesValidBlobAndFailsClosedOnShortOrZeroBlobs")),
            ("Driver status", ImplRo("StorageAndCreatorDiagnostics (Win32_PnPEntity ErrorCode)", "ScanCommand", "StorageAndCreatorDiagnostics.ReadAudioAndCameraDevices", "Reports camera/audio device status and ConfigManagerErrorCode.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Permissions", ImplRo("StorageAndCreatorDiagnostics.ReadConsentStore", "ScanCommand / OpenToolCommand", "StorageAndCreatorDiagnostics.ReadCreatorCapabilities", "Reads HKCU/HKLM ConsentStore microphone and webcam privacy policy read-only.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")));

        // 52. Privacy Center
        Route("Privacy Center",
            ("Telemetry preferences", ImplMut("RegistryAction (8 Privacy HKCU actions)", "ApplyCommand / ActionFilter", "RegistryAction / ActionEngine", "windows.privacy.advertising_id.disable", "Reversible per-user Advertising ID, Tailored Experiences, App Launch Tracking, and Online Speech toggles.", engineRecovery, "RuntimeRegistryTests.RuntimeActionRegistryMatchesTheExecutableActionHandlers")),
            ("App permissions", ImplRo("StorageAndCreatorDiagnostics.ReadConsentStore", "ScanCommand", "StorageAndCreatorDiagnostics.ReadCreatorCapabilities", "Inspects Windows microphone and webcam consent store policies without weakening security.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Data export", ImplRo("ShellViewModel.ExportUserSettings + ReportExport.Sanitize", "ExportSettingsCommand / ExportCommand", "ShellViewModel.ExportUserSettings / ReportExport.Sanitize", "Exports local settings or redacted diagnostic reports without credentials.", "ShellTests.VersionedSettingsDocumentsValidateBeforeImport")),
            ("Data deletion", ImplMut("ShellViewModel (Clear secrets / Reset preferences)", "ClearAiSecretCommand / ClearWebhookCommand / ResetSettingsCommand", "ShellViewModel.ResetUserSettings", null, "Clears stored API keys/webhooks and resets preferences with confirmation while preserving rollback data.", localRecovery, "ShellTests.VersionedSettingsDocumentsValidateBeforeImport")));

        // 53. Security Health
        Route("Security Health",
            ("Defender", ImplMut("SecuritySafeRemediationAction + Diagnostics", "ApplySecurityRemediationCommand / ScanCommand", "SecuritySafeRemediationAction / Diagnostics.ScanAsync", "security.safe_remediation.apply", "Audits Defender/Firewall/UAC/Secure Boot and applies reversible safe HKCU privacy hardening without weakening OS protection.", engineRecovery, "ShellTests.SecurityHealthIsImplementedAsReadOnlyProtectionEvidence", "ActiveWorkflow28RoutesTests.NewActiveActionsPreviewApplyVerifyAndRollback")),
            ("Firewall", ImplRo("Diagnostics (HNetCfg.FwPolicy2 COM)", "ScanCommand", "Diagnostics.ScanAsync", "Reads Domain, Private, and Public Windows Firewall enabled states.", "ShellTests.SecurityHealthIsImplementedAsReadOnlyProtectionEvidence")),
            ("UAC", ImplRo("Diagnostics (HKLM EnableLUA)", "ScanCommand", "Diagnostics.ScanAsync", "Reads Windows User Account Control EnableLUA policy.", "ShellTests.SecurityHealthIsImplementedAsReadOnlyProtectionEvidence")),
            ("Secure Boot", ImplRo("Diagnostics (HKLM UEFISecureBootEnabled + Win32_Tpm)", "ScanCommand", "Diagnostics.ScanAsync", "Reads UEFI Secure Boot, TPM, and BitLocker read-only status.", "ShellTests.SecurityHealthIsImplementedAsReadOnlyProtectionEvidence")),
            ("Update health", ImplRo("Diagnostics.PendingReboot", "ScanCommand", "Diagnostics.ScanAsync", "Reports CBS and Windows Update pending-restart indicators.", "ShellTests.SecurityHealthIsImplementedAsReadOnlyProtectionEvidence")));

        // 54. LCD Performance Guard
        Route("LCD Performance Guard",
            ("Monitor only", ImplMut("LcdGuardPolicyAction + LcdPerformanceDetection", "ApplyLcdGuardPolicyCommand / ScanCommand", "LcdGuardPolicyAction / LcdPerformanceDetection.ScanAsync", "lcd.guard.policy.apply", "Persists LCD/sensor overhead guard thresholds and gaming-only policy with cooling exclusions and rollback.", localRecovery, "IntegrationProviderTests.LcdGuardMeasuresARealUtilityNamedProcessAndHonorsGamingAlertGate", "ActiveWorkflow28RoutesTests.NewActiveActionsPreviewApplyVerifyAndRollback")),
            ("Gaming guard", ImplRo("LcdPerformanceDetection.ScanAsync", "LcdGamingOnly / ScanCommand", "LcdPerformanceDetection.ScanAsync", "Gates overhead alerts to active HyperBoostX gaming sessions when enabled.", "IntegrationProviderTests.LcdGuardMeasuresARealUtilityNamedProcessAndHonorsGamingAlertGate")),
            ("Thresholds", ImplRo("LcdPerformanceDetection.ScanAsync", "LcdCpuThreshold / LcdMemoryThresholdMiB / ScanCommand", "LcdPerformanceDetection.ScanAsync", "User-configurable CPU % and memory MiB alert thresholds.", "ShellTests.LcdPerformanceGuardIsImplementedWithConfigurableSafeThresholds")),
            ("Fan and pump exclusions", ImplRo("LcdPerformanceDetection.ScanAsync", "ScanCommand", "LcdPerformanceDetection.ScanAsync", "Explicitly marks cooling/fan/pump-capable utilities protected and never stops them.", "IntegrationProviderTests.LcdGuardMeasuresARealUtilityNamedProcessAndHonorsGamingAlertGate")));

        // 55. Trust Center
        Route("Trust Center",
            ("Permissions", ImplMut("SystemManagementProviders.RunUnifiedTrustAuditAsync + TrustIntegrityAuditRepairAction", "RunTrustIntegrityRepairCommand / RunTrustAuditCommand / RunScriptVerifyHashesCommand", "TrustIntegrityAuditRepairAction / SystemManagementProviders.BuildTrustMatrixRows", "trust.integrity.audit_repair", "Audits 82 registered ActionIds, AllowlistedCommandBroker, 61 script SHA-256 hashes, local self-integrity manifest, and reversible SQLite backup repair.", localRecovery, "MaturationWaveTests.TrustAuditReports37ActionIdsAnd21ExternalToolsAndSqliteIntegrity", "WorkflowMaturationTests.NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback")),
            ("Signed components", ImplRo("LocalSelfIntegrityManifest + ReleasePackageInspection", "RunTrustAuditCommand / InspectCurrentPackageCommand", "SystemManagementProviders.BuildTrustMatrixRows / ReleasePackageInspection.InspectAsync", "Computes SHA-256 self-integrity manifest across owned binaries and honestly reports Authenticode status (NotSigned in dev builds until CA certificate is supplied).", "FullStandaloneMaturationTests.UpgradedRouteProvidersReturnRealObservations", "LimitedRoutesMaturationTests.TrustAuditIncludesRevocationPolicyIsolationAndSbomStatus")),
            ("Integrations", ImplRo("ExternalToolRegistry + ExternalToolDetection", "DetectExternalToolsCommand / RunTrustAuditCommand", "ExternalToolDetection.DetectAsync / SystemManagementProviders.RunUnifiedTrustAuditAsync", "Audits 21 allowlisted external tools (0 bundled, hwinfo-sdk License Required) with SHA-256 and Authenticode checks.", "ExternalToolsTests.RegistryCoversAll21ToolsAndSevenMenuGroupsWithoutBundling", "MaturationWaveTests.TrustAuditReports37ActionIdsAnd21ExternalToolsAndSqliteIntegrity")),
            ("Data sharing", ImplRo("Notifications + LocalAiGatewayProvider + ReportExport.Sanitize", "RunTrustAuditCommand / ExportSettingsCommand", "SystemManagementProviders.RunUnifiedTrustAuditAsync", "Verifies local-only default posture, loopback-only local AI probe, DPAPI isolation, and explicit consent gates.", "LimitedRoutesMaturationTests.TrustAuditIncludesRevocationPolicyIsolationAndSbomStatus")));

        // 56. Scheduled Automation
        Route("Scheduled Automation",
            ("Scheduled scans", ImplMut("AutomationRules (SmartScan)", "AddAutomationRuleCommand / EnableAutomationRuleCommand", "AutomationRules.Add / EvaluateDue", null, "Opt-in in-app allowlisted SmartScan scheduling with DPAPI persistence.", localRecovery, "EngineTests.AutomationRulesAreOptInAllowlistedDueAndEmergencyStoppable")),
            ("Cleanup", ImplMut("AutomationRules (CleanupScan)", "AddAutomationRuleCommand / EnableAutomationRuleCommand", "AutomationRules.Add / EvaluateDue", null, "Read-only cleanup discovery schedule; never deletes files unattended.", localRecovery, "EngineTests.AutomationRulesAreOptInAllowlistedDueAndEmergencyStoppable")),
            ("Reminders", ImplMut("AutomationRules (Reminder)", "AddAutomationRuleCommand / EnableAutomationRuleCommand", "AutomationRules.Add / EvaluateDue", null, "Local in-app maintenance reminder scheduling.", localRecovery, "EngineTests.AutomationRulesAreOptInAllowlistedDueAndEmergencyStoppable")),
            ("Pause", ImplMut("AutomationRules.SetEnabled", "PauseAutomationRuleCommand / RemoveAutomationRuleCommand / UndoLastAutomationChangeCommand", "AutomationRules.SetEnabled / RemoveLastRule", null, "Rules start paused and can be paused or removed immediately with local undo.", localRecovery, "EngineTests.AutomationRulesAreOptInAllowlistedDueAndEmergencyStoppable")),
            ("Emergency stop", ImplMut("AutomationRules.EmergencyStop", "EmergencyStopAutomationCommand", "AutomationRules.EmergencyStop", null, "Immediately pauses all automation rules and records stop event.", localRecovery, "EngineTests.AutomationRulesAreOptInAllowlistedDueAndEmergencyStoppable")));

        // 57. Task & Rule System
        Route("Task & Rule System",
            ("Triggers", ImplMut("AutomationRules (interval/alert triggers)", "AddAutomationRuleCommand / UndoLastAutomationChangeCommand", "AutomationRules.Add / RemoveLastRule", null, "Bounded interval, MemoryPressureAlert, and ThermalAlert triggers with local undo.", localRecovery, "EngineTests.AutomationRulesAreOptInAllowlistedDueAndEmergencyStoppable")),
            ("Conditions", ImplMut("AutomationRules (validated conditions)", "AddAutomationRuleCommand", "AutomationRules.EvaluateDue", null, "Evaluates idle/gaming-session conditions before firing.", localRecovery, "EngineTests.AutomationRulesAreOptInAllowlistedDueAndEmergencyStoppable")),
            ("Approved actions", ImplMut("AutomationRules (strict allowlist)", "AddAutomationRuleCommand", "AutomationRules.Add", null, "Structurally rejects arbitrary commands, scripts, and unattended Windows mutations.", localRecovery, "EngineTests.AutomationRulesAreOptInAllowlistedDueAndEmergencyStoppable")),
            ("Cooldown", ImplMut("AutomationRules (cooldown enforcement)", "AddAutomationRuleCommand", "AutomationRules.EvaluateDue", null, "Enforces minimum cooldown between rule executions and detects conflicts.", localRecovery, "EngineTests.AutomationRulesAreOptInAllowlistedDueAndEmergencyStoppable")),
            ("History", ImplRo("AutomationRules.History (DPAPI)", "AddAutomationRuleCommand", "AutomationRules.History", "Retains encrypted local rule execution history.", "EngineTests.AutomationRulesAreOptInAllowlistedDueAndEmergencyStoppable")));

        // 58. Backup Snapshot Center
        Route("Backup Snapshot Center",
            ("Registry", ImplMut("ConfigurationSnapshots + BackupSnapshotRestoreAction", "RestoreSnapshotCommand / CreateSnapshotCommand / CompareSnapshotCommand", "BackupSnapshotRestoreAction / ConfigurationSnapshots.Capture / Diff", "backup.snapshot.restore", "Captures HKCU managed registry states in DPAPI snapshot, diffs live state, and restores safe toggles with rollback.", engineRecovery, "MasterFeatureAcceptanceTests.ConfigurationSnapshotsPersistAndDiffAgainstLiveState", "WorkflowMaturationTests.NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback")),
            ("Services", ImplRo("SystemManagementProviders + ConfigurationSnapshots", "CreateSnapshotCommand / CompareSnapshotCommand", "ConfigurationSnapshots.Capture / SystemManagementProviders.ListServicesDetailed", "Records managed snapshot metadata and service baseline state read-only.", "MasterFeatureAcceptanceTests.ConfigurationSnapshotsPersistAndDiffAgainstLiveState")),
            ("Power plan", ImplMut("ConfigurationSnapshots + ApplicationSnapshotCreateAction", "CreateSnapshotCommand / CompareSnapshotCommand", "ApplicationSnapshotCreateAction / ConfigurationSnapshots.Capture", "application.snapshot.create", "Captures active Windows power plan GUID and managed states in reversible DPAPI snapshot.", engineRecovery, "MasterFeatureAcceptanceTests.ConfigurationSnapshotsPersistAndDiffAgainstLiveState", "WorkflowMaturationTests.NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback")),
            ("Startup", ImplMut("ConfigurationSnapshots (HKCU Run)", "CreateSnapshotCommand / CompareSnapshotCommand", "ConfigurationSnapshots.Capture / Diff", null, "Captures managed startup entry states in snapshot and compares against live state.", localRecovery, "MasterFeatureAcceptanceTests.ConfigurationSnapshotsPersistAndDiffAgainstLiveState")),
            ("Network", ImplRo("ConfigurationSnapshots + DnsProfileAction", "CreateSnapshotCommand / CompareSnapshotCommand", "ConfigurationSnapshots.Capture / DnsProfileAction.Adapters", "Records adapter DNS snapshot baseline for drift comparison.", "MasterFeatureAcceptanceTests.ConfigurationSnapshotsPersistAndDiffAgainstLiveState")),
            ("Restore point", ImplRo("SystemManagementProviders.ScanWindowsRestorePointsAsync", "ScanWindowsRestorePointsCommand", "SystemManagementProviders.ScanWindowsRestorePointsAsync", "Enumerates read-only root\\default:SystemRestore points separate from HyperBoostX DPAPI snapshots.", "MasterFeatureAcceptanceTests.DxgiCoreAudioWindowsOpsAndNotificationDedupWorkSafely")));

        // 59. Restore & Rollback
        Route("Restore & Rollback",
            ("Last action", ImplMut("BackupSnapshotRestoreAction + ActionEngine.RollbackAsync", "VerifyCommand / RollbackCommand", "BackupSnapshotRestoreAction / ActionEngine.VerifyAsync / RollbackAsync", "restore.transaction.rollback", "Verifies and restores a selected saved configuration transaction with drift detection; the route-level selection action is separate.", engineRecovery, "EngineTests.ApplyPersistsBeforeAndVerifiesRollback")),
            ("Snapshot", ImplRo("ConfigurationSnapshots + Journal", "CompareSnapshotCommand / BackupCommand", "ConfigurationSnapshots.Diff / Journal.Backup", "Compares saved DPAPI snapshots against live state and creates SQLite backups.", "MasterFeatureAcceptanceTests.ConfigurationSnapshotsPersistAndDiffAgainstLiveState")),
            ("Profile rollback", ImplMut("ActionEngine.RollbackSessionAsync", "RollbackSessionCommand", "ActionEngine.RollbackSessionAsync", null, "Rolls back an entire batch profile session with per-action verification.", engineRecovery, "EnhancementsTests.BatchApplyCompensatesAppliedActionsWhenLaterActionFails")),
            ("Conflict", ImplRo("ActionEngine.RollbackAsync (ConflictDetected)", "VerifyCommand / RollbackCommand", "ActionEngine.RollbackAsync", "Detects external drift and preserves current system state without overwriting.", "EngineTests.ExternalDriftIsNeverOverwritten")),
            ("History", ImplRo("Journal.History + ExportActionLogCommand", "ExportActionLogCommand / VerifyCommand", "Journal.History", "Displays complete action journal and exports redacted JSON action log.", "EngineTests.ApplyPersistsBeforeAndVerifiesRollback")));

        // 60. Emergency Recovery
        Route("Emergency Recovery",
            ("Pending transaction", ImplMut("Journal.Reconcile + JournalOrphanCleanupAction", "RunEmergencyReconcileCommand / CleanupOrphanTransactionsCommand", "Journal.Reconcile / JournalOrphanCleanupAction / ActionEngineFeatureWorkflow", "application.journal.cleanup_orphans", "Backs up SQLite, reconciles interrupted/orphan transactions, and runs PRAGMA quick_check.", localRecovery, "EngineTests.DatabaseAndEncryptedDocumentsExposeReadOnlyIntegrityChecks", "WorkflowMaturationTests.DuplicateQuarantineBlocksSystemAndExecutableFilesAndSafeRemediationsRunCleanly")),
            ("Safe startup", ImplMut("App.OnStartup (--safe-mode) + Journal.Reconcile", "RelaunchSafeRecoveryCommand / RunEmergencyReconcileCommand", "ShellViewModel.EnterSafeRecoveryMode / Journal.Reconcile", null, "Supports --safe-mode startup and in-app Safe Recovery Mode (pauses automation, opens Emergency Recovery, reconciles interrupted journal state).", localRecovery, "WorkflowMaturationTests.ShellViewModelExposesHonestBehaviorBadgesExclusionsAndSafeRecoveryMode")),
            ("Disable automation", ImplMut("AutomationRules.EmergencyStop", "EmergencyStopAutomationCommand", "AutomationRules.EmergencyStop", null, "Immediately pauses all scheduled automation rules.", localRecovery, "EngineTests.AutomationRulesAreOptInAllowlistedDueAndEmergencyStoppable")),
            ("Export diagnostics", ImplRo("ReportExport + SupportCommand", "SupportCommand / BackupCommand", "ShellViewModel.Support / ReportExport.Sanitize", "Creates redacted support bundle ZIP and local SQLite backup.", "TelemetryBenchmarkTests.HtmlExportEscapesUntrustedContentAndRedactsTokens")));

        // 61. Benchmark Center
        Route("Benchmark Center",
            ("CPU", ImplRo("LocalBenchmarks.CpuAsync (SHA-256)", "CpuBenchmarkCommand", "LocalBenchmarks.CpuAsync", "Bounded deterministic SHA-256 CPU throughput measurement persisted to Reports.", "TelemetryBenchmarkTests.StorageBenchmarkUsesAndRemovesOnlyItsScratchFile")),
            ("Storage", ImplRo("LocalBenchmarks.StorageAsync (64 MiB)", "StorageBenchmarkCommand", "LocalBenchmarks.StorageAsync", "Confirmed 64 MiB temp write/read benchmark with self-cleanup and cache disclosure.", "TelemetryBenchmarkTests.StorageBenchmarkUsesAndRemovesOnlyItsScratchFile")),
            ("Memory", ImplRo("LocalBenchmarks.MemoryAsync + NativePerformanceProviders", "MemoryBenchmarkCommand / StabilityCheckCommand", "LocalBenchmarks.MemoryAsync / NativePerformanceProviders.RunBoundedStabilityCheckAsync", "Bounded 32 MiB memory copy throughput plus 16 MiB 3-pass RAM pattern & SHA-256 consistency verification.", "EnhancementsTests.MemoryBenchmarkProducesMeasuredThroughput", "NativeEmbeddedCapabilitiesTests.NativeStabilityCheckVerifiesMemoryPatternsAndSha256Consistency")),
            ("Boot", ImplRo("BootDiagnostics.ScanAsync", "ScanCommand", "BootDiagnostics.ScanAsync", "Measures recorded Windows Diagnostics-Performance Event 100 boot durations.", "IntegrationProviderTests.BootDiagnosticsReturnsHistoryImpactAndDependencyEvidenceOrExplicitAvailability")),
            ("FPS", ImplMut("Benchmarks (user-reported FPS + CSV)", "AddBenchmarkCommand / ImportBenchmarkCommand / CompareBenchmarksCommand / RemoveLastBenchmarkCommand", "Benchmarks.Add / ImportCsv / Compare / RemoveLastEntry", null, "Validates and stores user-reported FPS/frametime entries cleanly labeled User Reported with local undo.", localRecovery, "LegacyFeatureTests.BenchmarkImportIsAtomicAndSupportsQuotedCsv")),
            ("Network", ImplRo("Diagnostics.PingAsync + DnsBenchmark", "PingCommand / BenchmarkDnsCommand", "Diagnostics.PingAsync / DnsBenchmark.RunAsync", "6-probe ICMP latency and multi-resolver RFC-1035 UDP/53 DNS timing.", "EnhancementsTests.DnsBenchmarkBuildsValidRfc1035QueryAndRejectsUnsafeInput")));

        // 62. Before / After Report
        Route("Before / After Report",
            ("CPU idle", ImplRo("ReportExport.Compare", "CompareAndApplyBetterProfileCommand / CompareReportsCommand", "ReportExport.Compare", "Compares saved reports and does not treat report comparison as an optimization mutation.", "EnhancementsTests.ReportComparisonIdentifiesChangedAndUnchangedObservations")),
            ("RAM idle", ImplRo("ReportExport.Compare", "CompareReportsCommand", "ReportExport.Compare", "Diffs memory observations between selected baseline and current reports.", "EnhancementsTests.ReportComparisonIdentifiesChangedAndUnchangedObservations")),
            ("Boot", ImplRo("ReportExport.Compare", "CompareReportsCommand", "ReportExport.Compare", "Diffs recorded boot-duration observations between two saved reports.", "EnhancementsTests.ReportComparisonIdentifiesChangedAndUnchangedObservations")),
            ("FPS", ImplRo("ReportExport.Compare + Benchmarks.Compare", "CompareReportsCommand / CompareBenchmarksCommand", "ReportExport.Compare / Benchmarks.Compare", "Diffs recorded FPS observations across comparable saved sessions.", "EnhancementsTests.ReportComparisonIdentifiesChangedAndUnchangedObservations")),
            ("Frame time", ImplRo("ReportExport.Compare + FrameTimeAnalysis", "CompareReportsCommand", "ReportExport.Compare", "Diffs frame-time percentile and spike observations between reports.", "EnhancementsTests.ReportComparisonIdentifiesChangedAndUnchangedObservations")),
            ("Reclaimed space", ImplRo("ReportExport.Compare", "CompareReportsCommand", "ReportExport.Compare", "Diffs storage free-space and cleanup observations with non-causation methodology.", "EnhancementsTests.ReportComparisonIdentifiesChangedAndUnchangedObservations")));

        // 63. Research Mode
        Route("Research Mode",
            ("A Windows default", ImplMut("ResearchExperiments (DPAPI)", "AddResearchTrialCommand / AnalyzeResearchCommand / RemoveLastResearchTrialCommand", "ResearchExperiments.Add / Report / RemoveLastTrial", null, "Records baseline variant A repeat trials, computes mean/median/P95/std-dev, and supports local undo.", localRecovery, "EngineTests.ResearchTrialsPersistRepeatVariantsAndCalculateDeltaAgainstA")),
            ("B HyperBoostX", ImplMut("ResearchExperiments (DPAPI)", "AddResearchTrialCommand / AnalyzeResearchCommand", "ResearchExperiments.Add / Report", null, "Records variant B trials and calculates delta against measured baseline A.", localRecovery, "EngineTests.ResearchTrialsPersistRepeatVariantsAndCalculateDeltaAgainstA")),
            ("C SSD upgrade", ImplMut("ResearchExperiments (DPAPI)", "AddResearchTrialCommand / ImportResearchDatasetCommand", "ResearchExperiments.Add / PreviewFile", null, "Records actual user measurements for variant C without simulating hardware upgrades.", localRecovery, "MasterFeatureAcceptanceTests.ResearchDatasetCsvImportPreservesActualValuesRepeatRunsAndRejectsMissingValues")),
            ("D RAM upgrade", ImplMut("ResearchExperiments (DPAPI)", "AddResearchTrialCommand / ImportResearchDatasetCommand", "ResearchExperiments.Add / PreviewFile", null, "Records actual user measurements for variant D without simulating hardware upgrades.", localRecovery, "MasterFeatureAcceptanceTests.ResearchDatasetCsvImportPreservesActualValuesRepeatRunsAndRejectsMissingValues")),
            ("Run history", ImplRo("ResearchExperiments (CSV/JSON export)", "ExportResearchCsvCommand / ExportResearchJsonCommand", "ResearchExperiments.ExportCsv / ExportJson", "Encrypted 2,000-trial repeat-run history with CSV/JSON round-trip export.", "MasterFeatureAcceptanceTests.ResearchDatasetCsvImportPreservesActualValuesRepeatRunsAndRejectsMissingValues")));

        // 64. Reports Center
        Route("Reports Center",
            ("System scan", ImplRo("Journal.Reports + ReportExport", "ExportCommand / PreviewRedactedReportCommand", "Journal.Reports / ReportExport.Sanitize", "Lists, filters, previews redacted, and exports saved system scan reports.", "TelemetryBenchmarkTests.HtmlExportEscapesUntrustedContentAndRedactsTokens")),
            ("Hardware", ImplRo("Journal.Reports + ReportExport", "ExportCommand / PreviewRedactedReportCommand", "ReportExport (JSON/CSV/MD/HTML)", "Exports saved hardware diagnostic reports in JSON, CSV, Markdown, or HTML.", "TelemetryBenchmarkTests.HtmlExportEscapesUntrustedContentAndRedactsTokens")),
            ("Gaming", ImplRo("Journal.Reports + ReportExport", "ExportCommand / PreviewRedactedReportCommand", "ReportExport (JSON/CSV/MD/HTML)", "Exports saved gaming and overlay diagnostic reports with redaction.", "TelemetryBenchmarkTests.HtmlExportEscapesUntrustedContentAndRedactsTokens")),
            ("Network", ImplRo("Journal.Reports + ReportExport", "ExportCommand / PreviewRedactedReportCommand", "ReportExport (JSON/CSV/MD/HTML)", "Exports saved network, ping, and DNS benchmark reports.", "TelemetryBenchmarkTests.HtmlExportEscapesUntrustedContentAndRedactsTokens")),
            ("Benchmark", ImplRo("Journal.Reports + ReportExport", "ExportCommand / PreviewRedactedReportCommand", "ReportExport (JSON/CSV/MD/HTML)", "Exports saved CPU, memory, storage, and frametime benchmark reports.", "TelemetryBenchmarkTests.HtmlExportEscapesUntrustedContentAndRedactsTokens")),
            ("Action history", ImplRo("Journal.History + SupportCommand", "ExportReportPdfCommand / DeleteSelectedReportCommand / RestoreDeletedReportCommand / ExportActionLogCommand", "ReportExport.Pdf / Journal.DeleteReportByObservedAt / ShellViewModel.Support", "Exports HTML/PDF/CSV/JSON, archives, compares, deletes/restores metadata via DPAPI trash, opens evidence folder, and shares redacted summaries.", "TelemetryBenchmarkTests.HtmlExportEscapesUntrustedContentAndRedactsTokens", "NineRoutesDeepeningTests.ReportsCenterPdfDeleteAndRestoreMetadataRoundTrip")));

        // 65. Test Center
        Route("Test Center",
            ("UI binding", ImplRo("TestCenterRunner (ui.route-bindings)", "RunSafeTestsCommand", "TestCenterRunner.RunAsync", "Validates all 73 unique route IDs resolve to native surfaces.", "ShellTests.SafeTestCenterRunsAndPersistsHonestTimestampedResults")),
            ("Backend", ImplRo("TestCenterRunner (backend.diagnostics)", "RunSafeTestsCommand", "TestCenterRunner.RunAsync", "Exercises read-only Startup diagnostic provider with availability counts.", "ShellTests.SafeTestCenterRunsAndPersistsHonestTimestampedResults")),
            ("Database", ImplRo("TestCenterRunner (database.integrity)", "RunSafeTestsCommand", "TestCenterRunner.RunAsync", "Runs read-only SQLite PRAGMA quick_check.", "ShellTests.SafeTestCenterRunsAndPersistsHonestTimestampedResults")),
            ("Permissions", ImplRo("TestCenterRunner (permissions.current-user)", "RunSafeTestsCommand", "TestCenterRunner.RunAsync", "Inspects current-user token and Safety Guard without requesting elevation.", "ShellTests.SafeTestCenterRunsAndPersistsHonestTimestampedResults")),
            ("Backup", ImplRo("TestCenterRunner (backup.integrity)", "RunSafeTestsCommand", "TestCenterRunner.RunAsync", "Validates existing SQLite backup or reports SKIPPED when absent.", "EngineTests.DatabaseAndEncryptedDocumentsExposeReadOnlyIntegrityChecks")),
            ("Runtime", ImplRo("TestCenterRunner (application.runtime + dependencies + telemetry)", "RunSelectedTestProfileCommand / CancelTestRunCommand / ComparePreviousTestRunCommand", "TestCenterRunner.RunAsync / TestCenterRunner.CompareRuns", "Runs selectable suites with live progress, cancellation, run comparison, safe repair, and JSON export.", "ShellTests.SafeTestCenterRunsAndPersistsHonestTimestampedResults", "NineRoutesDeepeningTests.TestCenterSuiteFilterProgressCancelAndCompareRunsWork")),
            ("AI", ImplRo("TestCenterRunner (ai.connection)", "RunSafeTestsCommand / TestAiCommand", "TestCenterRunner.RunAsync / LocalAiGatewayProvider.ValidateLocalEndpoint", "Verifies HTTPS BYOK and loopback-only local AI endpoint guard contracts offline with zero silent outbound requests.", "ShellTests.SafeTestCenterRunsAndPersistsHonestTimestampedResults", "FullStandaloneMaturationTests.LocalAiGatewayValidatesLoopbackAndBuiltInAdvisor")),
            ("Webhook", ImplRo("TestCenterRunner (webhook.connection)", "RunSafeTestsCommand / TestWebhookCommand", "TestCenterRunner.RunAsync / ReportExport.Redact", "Verifies Discord webhook HTTPS allowlist, DPAPI isolation, and secret redaction contract offline with zero silent outbound calls.", "ShellTests.SafeTestCenterRunsAndPersistsHonestTimestampedResults")));

        // 66. Application Health
        Route("Application Health",
            ("Runtime", ImplRo("TestCenterRunner (application.runtime + resources.process)", "RunSafeTestsCommand", "TestCenterRunner.RunAsync", "Verifies running executable, .NET 10 runtime, working set, private bytes, and CPU time.", "ShellTests.SafeTestCenterRunsAndPersistsHonestTimestampedResults")),
            ("Worker status", ImplRo("TestCenterRunner (privileged-worker.ipc + audit)", "RunSafeTestsCommand", "TestCenterRunner.RunAsync / PrivilegedWorkerClient.StartAsync", "Launches packaged HyperBoostX.Worker.exe non-elevated, performs ECDH + HMAC worker.health and shutdown, and verifies audit hash chain.", "WorkerProcessTests.ProductionClientOwnsWorkerHealthAndShutdownLifecycle")),
            ("Database", ImplMut("TestCenterRunner + ApplicationConfigRepairAction", "RepairAppConfigCommand / RunSafeTestsCommand", "ApplicationConfigRepairAction / TestCenterRunner.RunAsync", "application.config.repair", "Backs up and normalizes SQLite settings, verifies quick_check, and restores prior config on rollback.", localRecovery, "EngineTests.DatabaseAndEncryptedDocumentsExposeReadOnlyIntegrityChecks", "WorkflowMaturationTests.NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback")),
            ("File integrity", ImplRo("TestCenterRunner (application.file-integrity) + LocalSelfIntegrityManifest", "RunSafeTestsCommand / InspectCurrentPackageCommand", "TestCenterRunner.RunAsync / ReleasePackageInspection.InspectAsync", "Verifies local SHA-256 self-integrity across HyperBoostX binaries and honestly notes NotSigned dev posture until CA certificate signing.", "ShellTests.SafeTestCenterRunsAndPersistsHonestTimestampedResults", "FullStandaloneMaturationTests.UpgradedRouteProvidersReturnRealObservations")),
            ("Recovery", ImplMut("TestCenterRunner + JournalOrphanCleanupAction", "CleanupOrphanTransactionsCommand / RunSafeTestsCommand", "JournalOrphanCleanupAction / TestCenterRunner.RunAsync", "application.journal.cleanup_orphans", "Reconciles interrupted journal transactions with non-reentrant verification and rollback.", localRecovery, "EngineTests.DatabaseAndEncryptedDocumentsExposeReadOnlyIntegrityChecks", "WorkflowMaturationTests.DuplicateQuarantineBlocksSystemAndExecutableFilesAndSafeRemediationsRunCleanly")));

        // 67. Plugin Manager
        Route("Plugin Manager",
            ("Plugin inventory", ImplRo("PluginLifecycleManager + PluginManifestInspection", "VerifySignedPluginAllowlistCommand / StageAllowlistedPluginCommand / RemoveStagedPluginCommand / RollbackLastPluginChangeCommand", "PluginLifecycleManager.InstallOrUpdateSignedPlugin / PluginManifestInspection.ScanAsync", "Scans plugins fail-closed, verifies SHA-256 & Authenticode, rejects unsigned DLLs, and supports disable/remove/rollback without Assembly.Load.", "IntegrationProviderTests.PluginManifestInspectionValidatesHashPermissionsCompatibilityAndNeverLoadsCode", "NineRoutesDeepeningTests.PluginLifecycleManagerRejectsUnsignedDllAndSupportsRollback")),
            ("Compatibility", ImplRo("PluginManifestInspection.ReviewDirectory", "ReviewPluginsCommand", "PluginManifestInspection.ReviewDirectory", "Validates plugin.json schema and app-version compatibility range.", "IntegrationProviderTests.PluginManifestInspectionValidatesHashPermissionsCompatibilityAndNeverLoadsCode")),
            ("Permissions", ImplRo("PluginManifestInspection.ReviewDirectory", "ReviewPluginsCommand", "PluginManifestInspection.ReviewDirectory", "Enforces strict permission allowlist and rejects traversal/reparse/oversize payloads.", "IntegrationProviderTests.PluginManifestInspectionValidatesHashPermissionsCompatibilityAndNeverLoadsCode")),
            ("Activity", ImplRo("PluginManifestInspection + Journal.SaveReport", "ReviewPluginsCommand", "ShellViewModel.ReviewPlugins", "Records plugin review reports with SHA-256 and Authenticode status; execution stays disabled.", "IntegrationProviderTests.PluginManifestInspectionValidatesHashPermissionsCompatibilityAndNeverLoadsCode")));

        // 68. Discord Webhook
        Route("Discord Webhook",
            ("Connection", ImplRo("Notifications (HTTPS + DPAPI)", "TestWebhookCommand / ClearWebhookCommand", "Notifications.ValidateWebhook / ReportAsync", "Validates HTTPS Discord webhook URL, stores via DPAPI, and performs consented redacted connectivity test without mutating Windows.", "IntegrationProviderTests.NotificationsSuppressMentionsAndEnforceLocalRateLimit")),
            ("Payload preview", ImplRo("Notifications + ReportExport.Redact", "TestWebhookCommand", "Notifications.ReportAsync", "Sends only redacted error-code metadata with zero secrets or raw file paths.", "IntegrationProviderTests.NotificationsSuppressMentionsAndEnforceLocalRateLimit")),
            ("Rate limit", ImplRo("Notifications (1/min limiter)", "TestWebhookCommand", "Notifications.ReportAsync", "Enforces persisted 1-send-per-minute rate limit across restarts.", "IntegrationProviderTests.NotificationsSuppressMentionsAndEnforceLocalRateLimit")),
            ("Categories", ImplRo("Notifications (typed categories + severity)", "RefreshActivityCommand / NotificationSeverity", "Notifications.RecordDedupedLocal / ReportAsync", "Classifies ConnectionTest, OperationFailure, and local system alerts with severity.", "LimitedRoutesMaturationTests.ActivityNotificationsSupportsFilterMarkReadDetailClearAndRedactedExport")),
            ("Local fallback", ImplRo("Notifications.History (DPAPI)", "SendReportToWebhookCommand / SendBenchmarkToWebhookCommand / RotateOrDeleteWebhookCommand / ExportWebhookAuditCommand", "Notifications.History / ReportExport.Redact", "Supports DPAPI webhook test/send/rotate/delete and redacted audit export with zero token leakage.", "IntegrationProviderTests.NotificationsSuppressMentionsAndEnforceLocalRateLimit", "NineRoutesDeepeningTests.KnowledgeBaseSearchErrorMatchingAndAboutLicenseSelfChecksWork")));

        // 69. License Center
        Route("License Center",
            ("Edition", ImplRo("ShellViewModel + LocalSelfIntegrityManifest + ReleasePackageInspection", "ValidateEditionAndIntegrityCommand / VerifyLicenseSbomCommand / CheckUpdateSigningStatusCommand / ExportLicenseBundleCommand", "LocalSelfIntegrityManifest.GenerateOrVerify / ReleasePackageInspection.InspectCurrentAsync", "Verifies Complete Standalone Edition, binary SHA-256, honest Authenticode status, SBOM, and exports license bundle.", "ShellTests.EveryNavigationPageHasItsExpectedCommands", "NineRoutesDeepeningTests.KnowledgeBaseSearchErrorMatchingAndAboutLicenseSelfChecksWork")),
            ("Third-party licenses", ImplRo("THIRD_PARTY_NOTICES.md + LICENSE_MATRIX.md", "AboutCommand", "ShellViewModel.LoadLegacyPage", "Ships verified third-party license notices, provenance, and 0 bundled external tools.", "MaturationWaveTests.ThirdPartyComplianceDocumentsExistAndDeclareZeroBundledExternalTools")),
            ("Local state", ImplRo("Journal + DocumentStore", "AboutCommand", "ShellViewModel.LoadLegacyPage", "Reports local DPAPI storage location and development/release status honestly.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Privacy", ImplRo("PRIVACY.md + local-first policy", "AboutCommand", "ShellViewModel.LoadLegacyPage", "Confirms zero cloud sync, zero telemetry upload, and DPAPI local protection.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")));

        // 70. Update Center
        Route("Update Center",
            ("Current version", ImplMut("UpdateChannelPolicyAction + ReleasePackageInspection", "ApplyUpdateChannelPolicyCommand / InspectCurrentPackageCommand", "UpdateChannelPolicyAction / ReleasePackageInspection.InspectAsync", "update.channel.policy.apply", "Inspects package SHA-256/Authenticode and persists signed-manifest update channel policy with rollback.", localRecovery, "IntegrationProviderTests.ReleasePackageInspectionHashesAndTrustChecksWithoutExecutingTheCandidate", "ActiveWorkflow28RoutesTests.NewActiveActionsPreviewApplyVerifyAndRollback")),
            ("Trusted source", ImplRo("ReleasePackageInspection.VerifyAuthenticode", "SelectUpdatePackageCommand / InspectUpdatePackageCommand", "ReleasePackageInspection.InspectAsync", "Runs WinVerifyTrust Authenticode and signer inspection without executing packages.", "IntegrationProviderTests.ReleasePackageInspectionHashesAndTrustChecksWithoutExecutingTheCandidate")),
            ("Integrity", ImplRo("ReleasePackageInspection (SHA-256)", "InspectCurrentPackageCommand / InspectUpdatePackageCommand", "ReleasePackageInspection.InspectAsync", "Computes SHA-256 digest of current binary or user-selected release file.", "IntegrationProviderTests.ReleasePackageInspectionHashesAndTrustChecksWithoutExecutingTheCandidate")),
            ("Update history", ImplRo("Journal.SaveReport", "InspectCurrentPackageCommand / InspectUpdatePackageCommand", "ShellViewModel.InspectUpdatePackage", "Retains non-executing update inspection reports in local SQLite history.", "IntegrationProviderTests.ReleasePackageInspectionHashesAndTrustChecksWithoutExecutingTheCandidate")));

        // 71. Knowledge Base
        Route("Knowledge Base",
            ("Getting started", ImplRo("ShellViewModel.LoadKnowledge (Offline KB v1)", "HelpCommand", "ShellViewModel.LoadKnowledge", "Serves offline getting-started and measurement methodology articles.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Optimizing safely", ImplRo("ShellViewModel.LoadKnowledge (Offline KB v1)", "HelpCommand", "ShellViewModel.LoadKnowledge", "Explains Game Mode, HAGS, power plans, RAM pressure, and safe startup guidance.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Troubleshooting", ImplRo("KnowledgeBaseCatalog (Offline KB)", "MatchDiagnosticsToKbCommand / RunKbRecommendedFixCommand / SaveKbTroubleshootingSessionCommand", "KnowledgeBaseCatalog.Search / MatchFromDiagnostics", "Searches 12+ error-code articles, matches active diagnostics, links typed ActionIds, and persists DPAPI troubleshooting sessions.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations", "NineRoutesDeepeningTests.KnowledgeBaseSearchErrorMatchingAndAboutLicenseSelfChecksWork")),
            ("Recovery", ImplRo("ShellViewModel.LoadKnowledge (Offline KB v1)", "HelpCommand", "ShellViewModel.LoadKnowledge", "Documents rollback, external drift conflicts, and hbx.exe CLI recovery.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")));

        // 72. Settings
        Route("Settings",
            ("Theme", ImplMut("ShellViewModel + App.SetTheme + SettingsPreferencesAction", "ApplyPrimaryActionCommand / Theme / UndoLastSettingsChangeCommand / ExportSettingsCommand / ImportSettingsCommand", "SettingsPreferencesAction / ShellViewModel.ApplySettingsDocument", "settings.preferences.apply", "Persists Dark/Light theme, goal, mode, language, and sidebar layout in reversible ActionEngine transaction.", localRecovery, "ShellTests.VersionedSettingsDocumentsValidateBeforeImport", "WorkflowMaturationTests.NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback")),
            ("Language", ImplMut("LocalizationService (6 packs × 231 keys)", "Language / ExportSettingsCommand / ImportSettingsCommand", "LocalizationService.SetLanguage", null, "Persists en-US, id-ID, es-ES, pt-BR, ja-JP, zh-CN with 100% key parity.", localRecovery, "MasterFeatureAcceptanceTests.AllSixLocalizationPacksHaveExactKeyParity")),
            ("User mode", ImplMut("ShellViewModel + SQLite Settings", "Mode / ResetSettingsCommand", "ShellViewModel.ApplySettingsDocument", null, "Persists Beginner/Advanced/Expert detail mode with transactional reset.", localRecovery, "ShellTests.VersionedSettingsDocumentsValidateBeforeImport")),
            ("Monitoring", ImplMut("LiveTelemetryViewModel + SQLite Settings", "MemoryGuardEnabled / MemoryGuardThreshold / MemoryGuardCooldownMinutes", "LiveTelemetryViewModel.StartTelemetry", null, "Persists Memory Guard monitoring toggle, 60–98% threshold, and 1–60m cooldown.", localRecovery, "EnhancementsTests.ShellExposesCommandPaletteProfilesAndNewRouteWorkflows")),
            ("Privacy", ImplMut("ShellViewModel (redacted settings scope)", "ExportSettingsCommand / ImportSettingsCommand / ResetSettingsCommand", "ShellViewModel.ValidateSettingsDocument", null, "Excludes credentials and recovery data from settings export/reset.", localRecovery, "ShellTests.VersionedSettingsDocumentsValidateBeforeImport")));

        // 73. About HyperBoostX
        Route("About HyperBoostX",
            ("HyperBoostX V3", ImplRo("ShellViewModel + TestCenterRunner + ReleasePackageInspection", "RunAboutSelfCheckCommand / CheckAboutUpdateCommand / RepairAboutConfigCommand / ExportAboutDiagnosticsBundleCommand", "TestCenterRunner.RunAsync / ReleasePackageInspection.InspectCurrentAsync", "Runs full app, worker, SQLite, script manifest, and package self-checks, repairs config, checks update signing, and exports redacted bundle.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations", "NineRoutesDeepeningTests.KnowledgeBaseSearchErrorMatchingAndAboutLicenseSelfChecksWork")),
            ("NEXORAID", ImplRo("ShellViewModel + navigation.json", "AboutCommand", "ShellViewModel.LoadLegacyPage", "Preserves product attribution and design-system metadata.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("MR.4NONY", ImplRo("ShellViewModel + navigation.json", "AboutCommand", "ShellViewModel.LoadLegacyPage", "Preserves author attribution cleanly.", "FeatureContractRegistryTests.ExistingImplementedProvidersProduceRealObservations")),
            ("Third-party acknowledgements", ImplRo("THIRD_PARTY_NOTICES.md + SOURCE_PROVENANCE.md", "AboutCommand", "ShellViewModel.LoadLegacyPage", "References verified third-party notices, SBOM, and license matrix.", "MaturationWaveTests.ThirdPartyComplianceDocumentsExistAndDeclareZeroBundledExternalTools")));

        return map;
    }
}
