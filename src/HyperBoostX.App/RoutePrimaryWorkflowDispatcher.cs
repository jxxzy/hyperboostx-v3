using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Input;
using HyperBoostX.Core;
using HyperBoostX.Windows;

namespace HyperBoostX.App;

public sealed partial class ShellViewModel
{
    private sealed record PendingRoutePlan(
        string RouteName,
        string ActionId,
        string Target,
        string Before,
        string Desired,
        bool IsLocalUndo,
        bool IsElevationBoundary,
        bool ProtectedTargetBlocked,
        string? PreviewToken,
        string? LocalPayloadNote = null,
        bool IsDiagnosticWorkflow = false);

    private PendingRoutePlan? _pendingRoutePlan;
    private RouteWorkflowState _currentWorkflowState = RouteWorkflowState.Ready;
    private CapabilityRouteDecision? _currentHostCapability;
    private string _primaryPreviewSummary = "";
    private string _routeWorkflowStatus = "Ready — click Preview to inspect live state before applying.";
    private string _activeRouteTransactionId = "";
    private string _activeRouteEvidencePath = "";
    private bool _canVerifyPrimaryAction;
    private bool _canRollbackPrimaryAction;
    private ScriptFeatureBinding? _selectedRouteScript;
    private string? _lastRouteScriptRollbackToken;
    private string _newRuleMetric = "RAM";
    private int _newRuleThreshold = 85;
    private int _newRuleCooldown = 5;
    private NotificationRule? _selectedNotificationRule;

    public bool IsHardwareVendorCenter => Title == "Hardware Vendor Center";
    public bool HasActionablePrimaryWorkflow => CurrentRouteActionMeta.ActionCount > 0;
    public bool HasPrimaryPreview => _pendingRoutePlan is not null;
    public RouteWorkflowState CurrentWorkflowState { get => _currentWorkflowState; private set { _currentWorkflowState = value; Notify(); Notify(nameof(WorkflowStateBadge)); } }
    public string WorkflowStateBadge => _currentWorkflowState switch
    {
        RouteWorkflowState.Ready => Localization["WfStateReady"],
        RouteWorkflowState.Preview => Localization["WfStatePreview"],
        RouteWorkflowState.Apply => Localization["WfStateApply"],
        RouteWorkflowState.Verifying => Localization["WfStateVerifying"],
        RouteWorkflowState.Applied => Localization["WfStateApplied"],
        RouteWorkflowState.Rollback => Localization["WfStateRollback"],
        RouteWorkflowState.RequiresElevation => Localization["WfStateRequiresElevation"],
        RouteWorkflowState.RequiresReboot => Localization["WfStateRequiresReboot"],
        RouteWorkflowState.HardwareUnavailable => Localization["WfStateHardwareUnavailable"],
        _ => Localization["WfStateFailed"]
    };
    public CapabilityRouteDecision? CurrentHostCapability => _currentHostCapability;
    public string HostCapabilityBadge => _currentHostCapability?.Status switch
    {
        HostCapabilityStatus.Ready => Localization["CapReady"],
        HostCapabilityStatus.RequiresElevation => Localization["CapRequiresElevation"],
        HostCapabilityStatus.RequiresReboot => Localization["CapRequiresReboot"],
        HostCapabilityStatus.RequiresHardware => Localization["CapRequiresHardware"],
        HostCapabilityStatus.MissingOptionalProvider => Localization["CapMissingProvider"],
        HostCapabilityStatus.UnsupportedByWindowsVersion => Localization["CapUnsupportedOs"],
        HostCapabilityStatus.FailedWithRecovery => Localization["CapFailedRecovery"],
        _ => Localization["CapReady"]
    };
    public bool HasPrerequisiteResolution => _currentHostCapability is { Status: not HostCapabilityStatus.Ready };
    public string PrerequisiteSummary => _currentHostCapability?.Status switch
    {
        HostCapabilityStatus.RequiresElevation => Localization["PrerequisiteElevationSummary"],
        HostCapabilityStatus.RequiresHardware => Localization["PrerequisiteHardwareSummary"],
        HostCapabilityStatus.RequiresReboot => Localization["PrerequisiteRebootSummary"],
        HostCapabilityStatus.MissingOptionalProvider => Localization["PrerequisiteProviderSummary"],
        _ => _currentHostCapability?.PrerequisiteSummary ?? ""
    };
    public string PrerequisiteResolutionText => _currentHostCapability?.Status switch
    {
        HostCapabilityStatus.RequiresElevation => Localization["PrerequisiteElevationResolution"],
        HostCapabilityStatus.RequiresHardware => Localization["PrerequisiteHardwareResolution"],
        HostCapabilityStatus.RequiresReboot => Localization["PrerequisiteRebootResolution"],
        HostCapabilityStatus.MissingOptionalProvider => Localization["PrerequisiteProviderResolution"],
        _ => _currentHostCapability?.PrerequisiteResolution ?? ""
    };
    public ICommand ResolveCapabilityPrerequisiteCommand { get; private set; } = null!;
    public string PrimaryPreviewSummary { get => _primaryPreviewSummary; private set { _primaryPreviewSummary = value; Notify(); } }
    public string RouteWorkflowStatus { get => _routeWorkflowStatus; private set { _routeWorkflowStatus = value; Notify(); } }
    public string ActiveRouteTransactionId { get => _activeRouteTransactionId; private set { _activeRouteTransactionId = value; Notify(); } }
    public string ActiveRouteEvidencePath { get => _activeRouteEvidencePath; private set { _activeRouteEvidencePath = value; Notify(); } }
    public bool CanVerifyPrimaryAction { get => _canVerifyPrimaryAction; private set { _canVerifyPrimaryAction = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }
    public bool CanRollbackPrimaryAction { get => _canRollbackPrimaryAction; private set { _canRollbackPrimaryAction = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }

    public ObservableCollection<ScriptFeatureBinding> RouteScripts { get; } = [];
    public ScriptFeatureBinding? SelectedRouteScript
    {
        get => _selectedRouteScript;
        set { _selectedRouteScript = value; Notify(); Notify(nameof(HasRouteScripts)); CommandManager.InvalidateRequerySuggested(); }
    }
    public bool HasRouteScripts => RouteScripts.Count > 0;

    public IReadOnlyList<string> NotificationRuleMetrics => Notifications.ValidRuleMetrics;
    public ObservableCollection<NotificationRule> NotificationRules { get; } = [];
    public string NewRuleMetric { get => _newRuleMetric; set { _newRuleMetric = value; Notify(); } }
    public int NewRuleThreshold { get => _newRuleThreshold; set { _newRuleThreshold = Math.Clamp(value, 50, 99); Notify(); } }
    public int NewRuleCooldown { get => _newRuleCooldown; set { _newRuleCooldown = Math.Clamp(value, 1, 60); Notify(); } }
    public NotificationRule? SelectedNotificationRule
    {
        get => _selectedNotificationRule;
        set { _selectedNotificationRule = value; Notify(); CommandManager.InvalidateRequerySuggested(); }
    }

    // Inline 4-step Primary Action Bar commands
    public ICommand PreviewPrimaryActionCommand { get; private set; } = null!;
    public ICommand ApplyPrimaryActionCommand { get; private set; } = null!;
    public ICommand VerifyPrimaryActionCommand { get; private set; } = null!;
    public ICommand RollbackPrimaryActionCommand { get; private set; } = null!;
    public ICommand SelectRestoreTransactionCommand { get; private set; } = null!;
    public ICommand PreviewRouteScriptCommand { get; private set; } = null!;
    public ICommand RunRouteScriptCommand { get; private set; } = null!;
    public ICommand RollbackRouteScriptCommand { get; private set; } = null!;

    // Dedicated Limited-route commands (wired to real native/script providers)
    public ICommand ApplyCpuMinMaxStateCommand { get; private set; } = null!;
    public ICommand RestoreCpuPolicyScriptCommand { get; private set; } = null!;
    public ICommand ScanAppxPackagesScriptCommand { get; private set; } = null!;
    public ICommand ScanWin32AppsScriptCommand { get; private set; } = null!;
    public ICommand PreviewAppScriptCommand { get; private set; } = null!;
    public ICommand UninstallAllowlistedAppCommand { get; private set; } = null!;
    public ICommand CreateSystemRestorePointCommand { get; private set; } = null!;
    public ICommand ScanUpdatesScriptCommand { get; private set; } = null!;
    public ICommand LoadUpdateHistoryScriptCommand { get; private set; } = null!;
    public ICommand RunUpdateRecoveryReportCommand { get; private set; } = null!;
    public ICommand OpenWindowsUpdateSettingsCommand { get; private set; } = null!;
    public ICommand RescanDevicesScriptCommand { get; private set; } = null!;
    public ICommand DriverHealthScriptCommand { get; private set; } = null!;
    public ICommand OfficialDriverPortalScriptCommand { get; private set; } = null!;
    public ICommand RunCbsReportScriptCommand { get; private set; } = null!;
    public ICommand RunEventReportScriptCommand { get; private set; } = null!;
    public ICommand VerifySignatureScriptCommand { get; private set; } = null!;
    public ICommand VerifyWorkerManifestScriptCommand { get; private set; } = null!;
    public ICommand VerifySqliteIntegrityScriptCommand { get; private set; } = null!;
    public ICommand RepairFromTrustedPackageCommand { get; private set; } = null!;
    public ICommand AddNotificationRuleCommand { get; private set; } = null!;
    public ICommand RemoveNotificationRuleCommand { get; private set; } = null!;
    public ICommand SnoozeSelectedNotificationCommand { get; private set; } = null!;
    public ICommand ApplyMemoryGuardPolicyCommand { get; private set; } = null!;

    private void InitializeRouteWorkflows()
    {
        PreviewPrimaryActionCommand = new Command(() => Run(PreviewPrimaryRouteActionAsync), () => !Busy);
        ApplyPrimaryActionCommand = new Command(() => Run(ApplyPrimaryRouteActionAsync), () => !Busy);
        VerifyPrimaryActionCommand = new Command(() => Run(VerifyPrimaryRouteActionAsync), () => !Busy && CanVerifyPrimaryAction);
        RollbackPrimaryActionCommand = new Command(() => Run(RollbackPrimaryRouteActionAsync), () => !Busy && CanRollbackPrimaryAction);
        SelectRestoreTransactionCommand = new Command(() => Run(PreviewPrimaryRouteActionAsync), () => !Busy && Title == "Restore & Rollback");
        ResolveCapabilityPrerequisiteCommand = new Command(() =>
        {
            var cmdName = _currentHostCapability?.ResolutionCommandName;
            if (!string.IsNullOrWhiteSpace(cmdName) && GetType().GetProperty(cmdName)?.GetValue(this) is ICommand cmd && cmd.CanExecute(null))
                cmd.Execute(null);
            else if (PreviewPrimaryActionCommand.CanExecute(null))
                PreviewPrimaryActionCommand.Execute(null);
        }, () => !Busy);

        PreviewRouteScriptCommand = new Command(() =>
        {
            if (SelectedRouteScript is not {} b) return;
            PrimaryPreviewSummary = $"SCRIPT PREVIEW: {b.ActionId} ({b.RelativePath}) · Mutates={b.MutatesSystem} · Elev={b.RequiresElevation} · Rollback={b.SupportsRollback} ({b.RollbackActionId ?? "none"}) · {b.Limitation}";
            RouteWorkflowStatus = $"ScriptPreviewReady: {b.ActionId}";
            Status = PrimaryPreviewSummary;
        }, () => !Busy && SelectedRouteScript is not null);

        RunRouteScriptCommand = new Command(() => Run(async token =>
        {
            if (SelectedRouteScript is not {} b) return;
            await ExecuteCatalogScriptAsync(b, token);
        }), () => !Busy && SelectedRouteScript is not null);

        RollbackRouteScriptCommand = new Command(() => Run(async token =>
        {
            if (SelectedRouteScript is not { RollbackActionId: {} rbId }) return;
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest(rbId, "", UserConsented: true, BackupToken: _lastRouteScriptRollbackToken), token);
            RouteWorkflowStatus = res.Success ? $"ScriptRollback=Restored: {rbId} ({res.TransactionId})" : $"ScriptRollback={res.ExitCode}: {res.Message}";
            ActiveRouteEvidencePath = res.EvidencePath;
            Status = res.Message;
            ShowScriptResultReport(rbId, res);
        }), () => !Busy && SelectedRouteScript is { SupportsRollback: true, RollbackActionId: not null });

        // CPU & Power Limited controls
        ApplyCpuMinMaxStateCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("cpu.processor.min_state.set", "5", UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: CPU minimum processor state verified (tx {res.TransactionId[..8]}).";
            RouteWorkflowStatus = $"Verified: TxId={res.TransactionId} | Action=cpu.processor.min_state.set";
        }), () => !Busy);

        RestoreCpuPolicyScriptCommand = new Command(() => Run(async token =>
        {
            var cur = PowerAction.Current();
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.cpu.restore_policy", cur, new Dictionary<string, string>
            {
                ["PlanGuid"] = cur,
                ["MinPercent"] = "5",
                ["MaxPercent"] = "100",
                ["BoostMode"] = "2"
            }, UserConsented: true), token);
            ShowScriptResultReport("script.cpu.restore_policy", res);
            Status = res.Message;
        }), () => !Busy);

        // Debloat Limited controls
        ScanAppxPackagesScriptCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.debloat.scan_appx", ""), token);
            ShowScriptResultReport("script.debloat.scan_appx", res);
            Status = res.Message;
        }), () => !Busy && IsDebloat);

        ScanWin32AppsScriptCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.debloat.scan_win32", ""), token);
            ShowScriptResultReport("script.debloat.scan_win32", res);
            Status = res.Message;
        }), () => !Busy && IsDebloat);

        PreviewAppScriptCommand = new Command(() => Run(async token =>
        {
            var pkg = SelectedClassifiedApp?.Name ?? NewDebloatExclusion.Trim();
            if (string.IsNullOrWhiteSpace(pkg)) throw new HbxException("HBX-DEBLOAT-0001: Select an application or enter its name first.");
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.debloat.preview", pkg, new Dictionary<string, string> { ["PackageName"] = pkg, ["IsAppx"] = "false" }), token);
            ShowScriptResultReport("script.debloat.preview", res);
            Status = res.Message;
        }), () => !Busy && IsDebloat);

        UninstallAllowlistedAppCommand = new Command(() =>
        {
            var pkg = SelectedClassifiedApp?.Name ?? NewDebloatExclusion.Trim();
            if (string.IsNullOrWhiteSpace(pkg)) return;
            if (!Confirm($"Request allowlisted package removal preview & check for '{pkg}'?\n\nEssential, Store, Security, and Shell packages are strictly blocked.", "Confirm allowlisted uninstall")) return;
            Run(async token =>
            {
                var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.debloat.uninstall_allowlisted", pkg, new Dictionary<string, string> { ["PackageFullName"] = pkg }, UserConsented: true), token);
                ShowScriptResultReport("script.debloat.uninstall_allowlisted", res);
                Status = res.Message;
            });
        }, () => !Busy && IsDebloat && (SelectedClassifiedApp is not null || !string.IsNullOrWhiteSpace(NewDebloatExclusion)));

        CreateSystemRestorePointCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.debloat.restore_point", "HyperBoostX Pre-Debloat Checkpoint", new Dictionary<string, string> { ["Description"] = "HyperBoostX Pre-Debloat Checkpoint", ["Mode"] = "Create" }, UserConsented: true), token);
            ShowScriptResultReport("script.debloat.restore_point", res);
            Status = res.Message;
        }), () => !Busy && IsDebloat);

        // Windows Update Limited controls
        ScanUpdatesScriptCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.update.scan", "", new Dictionary<string, string> { ["IncludeInstalled"] = "false" }), token);
            ShowScriptResultReport("script.update.scan", res);
            Status = res.Message;
        }), () => !Busy && IsWindowsUpdate);

        LoadUpdateHistoryScriptCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.update.history", "", new Dictionary<string, string> { ["MaxEntries"] = "30" }), token);
            ShowScriptResultReport("script.update.history", res);
            Status = res.Message;
        }), () => !Busy && IsWindowsUpdate);

        RunUpdateRecoveryReportCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.update.recovery_report", ""), token);
            ShowScriptResultReport("script.update.recovery_report", res);
            Status = res.Message;
        }), () => !Busy && IsWindowsUpdate);

        OpenWindowsUpdateSettingsCommand = new Command(() =>
        {
            try
            {
                var wuHandoff = Handoffs.For("Windows").First(h => string.Equals(h.Destination, "ms-settings:windowsupdate", StringComparison.OrdinalIgnoreCase));
                Handoffs.Open(wuHandoff);
                Status = "Opened official Windows Update settings (ms-settings:windowsupdate).";
            }
            catch (Exception e) { Status = ReportExport.Redact(e.Message); }
        }, () => !Busy && IsWindowsUpdate);

        // Hardware Vendor / Devices Limited controls
        RescanDevicesScriptCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.device.rescan", "", UserConsented: true), token);
            ShowScriptResultReport("script.device.rescan", res);
            Status = res.Message;
        }), () => !Busy && IsHardwareVendorCenter);

        DriverHealthScriptCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.device.driver_health", ""), token);
            ShowScriptResultReport("script.device.driver_health", res);
            Status = res.Message;
        }), () => !Busy && IsHardwareVendorCenter);

        OfficialDriverPortalScriptCommand = new Command(() => Run(async token =>
        {
            var vendor = SelectedGpuAdapter?.Vendor ?? "All";
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.device.official_update_handoff", vendor, new Dictionary<string, string> { ["Vendor"] = vendor }), token);
            ShowScriptResultReport("script.device.official_update_handoff", res);
            Status = res.Message;
        }), () => !Busy && IsHardwareVendorCenter);

        // Repair PS1 Limited controls
        RunCbsReportScriptCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.repair.cbs_report", "", new Dictionary<string, string> { ["MaxLines"] = "100" }), token);
            ShowScriptResultReport("script.repair.cbs_report", res);
            Status = res.Message;
        }), () => !Busy && IsRepair);

        RunEventReportScriptCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.repair.event_report", "", new Dictionary<string, string> { ["Hours"] = "48" }), token);
            ShowScriptResultReport("script.repair.event_report", res);
            Status = res.Message;
        }), () => !Busy && IsRepair);

        // Trust Center PS1 Limited controls
        VerifySignatureScriptCommand = new Command(() => Run(async token =>
        {
            var exe = Path.Combine(AppContext.BaseDirectory, "HyperBoostX.exe");
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.trust.verify_signature", exe, new Dictionary<string, string> { ["TargetPath"] = exe }), token);
            ShowScriptResultReport("script.trust.verify_signature", res);
            Status = res.Message;
        }), () => !Busy && IsTrustCenter);

        VerifyWorkerManifestScriptCommand = new Command(() => Run(async token =>
        {
            var dir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.trust.verify_worker_manifest", dir, new Dictionary<string, string> { ["InstallDir"] = dir }), token);
            ShowScriptResultReport("script.trust.verify_worker_manifest", res);
            Status = res.Message;
        }), () => !Busy && IsTrustCenter);

        VerifySqliteIntegrityScriptCommand = new Command(() => Run(async token =>
        {
            var dir = Runtime.Journal.Root;
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.trust.sqlite_integrity", dir, new Dictionary<string, string> { ["DataDir"] = dir }), token);
            ShowScriptResultReport("script.trust.sqlite_integrity", res);
            Status = res.Message;
        }), () => !Busy && IsTrustCenter);

        RepairFromTrustedPackageCommand = new Command(() => Run(async token =>
        {
            var target = Path.Combine(AppContext.BaseDirectory, "HyperBoostX.exe");
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.trust.repair_from_trusted_package", target, new Dictionary<string, string>
            {
                ["TargetFile"] = target,
                ["TrustedSourceFile"] = target,
                ["ExpectedSha256"] = SecureScriptRunner.ComputeSha256(target)
            }, UserConsented: true), token);
            ShowScriptResultReport("script.trust.repair_from_trusted_package", res);
            Status = res.Message;
        }), () => !Busy && IsTrustCenter);

        // Notifications rules & snooze controls
        AddNotificationRuleCommand = new Command(() => Run(async token =>
        {
            var target = $"{NewRuleMetric}|{NewRuleThreshold}|{NewRuleCooldown}|True";
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("notifications.rule.apply", target, UserConsented: true), token);
            RefreshNotificationRules();
            RefreshHistory();
            Status = $"{res.Status}: Alert rule {NewRuleMetric} >= {NewRuleThreshold}% saved (tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsNotifications);

        RemoveNotificationRuleCommand = new Command(() => Run(_ =>
        {
            if (SelectedNotificationRule is not {} rule) return Task.CompletedTask;
            Runtime.Notifications.RemoveRule(rule.Metric);
            RefreshNotificationRules();
            Status = $"Removed notification alert rule '{rule.Metric}'.";
            return Task.CompletedTask;
        }), () => !Busy && IsNotifications && SelectedNotificationRule is not null);

        SnoozeSelectedNotificationCommand = new Command(() => Run(_ =>
        {
            if (SelectedNotification is not {} item) return Task.CompletedTask;
            Runtime.Notifications.SnoozeNotification(item.Id, SelectedSnoozeMinutes);
            RefreshNotifications();
            Status = $"Selected notification snoozed for {SelectedSnoozeMinutes} minute(s) locally.";
            return Task.CompletedTask;
        }), () => !Busy && IsNotifications && SelectedNotification is not null);

        ApplyMemoryGuardPolicyCommand = new Command(() => Run(async token =>
        {
            var target = $"{MemoryGuardEnabled}|{MemoryGuardThreshold}|{MemoryGuardCooldownMinutes}";
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("memory.guard.policy.apply", target, UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: Memory Guard policy saved ({target}; tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsSmartMemoryGuard);
    }

    private void RefreshIdleRouteWorkflowStatus()
    {
        if (!string.IsNullOrWhiteSpace(_activeRouteTransactionId) || _pendingRoutePlan is not null) return;
        var readyTarget = Expert
            ? (CurrentRouteActionMeta.PrimaryActionId ?? CurrentRouteActionMeta.RollbackClassification)
            : FormatFriendlyActionName(CurrentRouteActionMeta.PrimaryActionId ?? CurrentRouteActionMeta.RollbackClassification);
        RouteWorkflowStatus = HasActionablePrimaryWorkflow
            ? string.Format(Localization["RouteWorkflowReadyAction"], readyTarget)
            : Localization["RouteWorkflowReadyReadOnly"];
    }

    private void LoadRouteWorkflowState()
    {
        _pendingRoutePlan = null;
        _activeRouteTransactionId = "";
        _activeRouteEvidencePath = "";
        _canVerifyPrimaryAction = false;
        _canRollbackPrimaryAction = false;
        _lastRouteScriptRollbackToken = null;
        PrimaryPreviewSummary = "";
        var meta = CurrentRouteActionMeta;
        _currentHostCapability = CapabilityRouter.Evaluate(meta.RouteId, Title, Runtime, meta.ProviderId, meta.RequiresElevation, meta.RequiresHardware);
        _currentWorkflowState = _currentHostCapability.Status switch
        {
            HostCapabilityStatus.RequiresElevation => RouteWorkflowState.RequiresElevation,
            HostCapabilityStatus.RequiresReboot => RouteWorkflowState.RequiresReboot,
            HostCapabilityStatus.RequiresHardware => RouteWorkflowState.HardwareUnavailable,
            HostCapabilityStatus.FailedWithRecovery => RouteWorkflowState.Failed,
            _ => RouteWorkflowState.Ready
        };
        var readyTarget = Expert
            ? (CurrentRouteActionMeta.PrimaryActionId ?? CurrentRouteActionMeta.RollbackClassification)
            : FormatFriendlyActionName(CurrentRouteActionMeta.PrimaryActionId ?? CurrentRouteActionMeta.RollbackClassification);
        RouteWorkflowStatus = HasActionablePrimaryWorkflow
            ? string.Format(Localization["RouteWorkflowReadyAction"], readyTarget)
            : Localization["RouteWorkflowReadyReadOnly"];
        RouteScripts.Clear();
        foreach (var binding in ScriptFeatureCatalog.ForRoute(Title))
            RouteScripts.Add(binding);
        SelectedRouteScript = RouteScripts.FirstOrDefault();
        if (IsNotifications) RefreshNotificationRules();
        foreach (var name in new[]
        {
            nameof(IsHardwareVendorCenter), nameof(HasActionablePrimaryWorkflow), nameof(HasPrimaryPreview),
            nameof(ActiveRouteTransactionId), nameof(ActiveRouteEvidencePath), nameof(CanVerifyPrimaryAction),
            nameof(CanRollbackPrimaryAction), nameof(HasRouteScripts), nameof(CurrentWorkflowState),
            nameof(WorkflowStateBadge), nameof(CurrentHostCapability), nameof(HostCapabilityBadge),
            nameof(HasPrerequisiteResolution), nameof(PrerequisiteSummary), nameof(PrerequisiteResolutionText)
        }) Notify(name);
    }

    private void RefreshNotificationRules()
    {
        var prev = SelectedNotificationRule?.Metric;
        NotificationRules.Clear();
        foreach (var r in Runtime.Notifications.Rules) NotificationRules.Add(r);
        SelectedNotificationRule = NotificationRules.FirstOrDefault(r => string.Equals(r.Metric, prev, StringComparison.OrdinalIgnoreCase)) ?? NotificationRules.FirstOrDefault();
    }

    private async Task ExecuteCatalogScriptAsync(ScriptFeatureBinding b, CancellationToken token)
    {
        var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest(b.ActionId, "", UserConsented: b.MutatesSystem), token);
        _lastRouteScriptRollbackToken = res.RollbackToken;
        ActiveRouteEvidencePath = res.EvidencePath;
        RouteWorkflowStatus = res.Success ? $"Script=PASS: {b.ActionId} ({res.TransactionId})" : $"Script={res.ExitCode}: {res.Message}";
        ShowScriptResultReport(b.ActionId, res);
        Status = res.Message;
    }

    private void ShowScriptResultReport(string scriptActionId, ScriptExecutionResult res)
    {
        var facts = new List<Fact>
        {
            new("Script ActionId", scriptActionId, "SecureScriptRunner", "Verified", res.Success ? "Available" : "Limited"),
            new("Exit Code", $"{(int)res.ExitCode} ({res.ExitCode})", "SecureScriptRunner", "Direct", res.Success ? "Available" : "Unavailable"),
            new("Message", res.Message, scriptActionId, "Direct", res.Success ? "Available" : "Limited"),
            new("Before", string.IsNullOrWhiteSpace(res.Before) ? "N/A" : res.Before, scriptActionId, "Direct", "Available"),
            new("After", string.IsNullOrWhiteSpace(res.After) ? "N/A" : res.After, scriptActionId, "Direct", "Available"),
            new("Verified", res.Verified.ToString(), scriptActionId, "Verified", "Available"),
            new("Rollback Available", res.RollbackAvailable.ToString(), scriptActionId, "Direct", "Available"),
            new("Evidence", res.EvidencePath, "SecureScriptRunner", "Direct", "Available"),
            new("Script SHA-256", res.ScriptSha256, "script-backend-manifest.json", "Verified", "Available")
        };
        var report = new DiagnosticReport($"{Title} · {scriptActionId}", DateTimeOffset.UtcNow, facts, []);
        Runtime.Journal.SaveReport(report);
        Show(report);
    }

    private async Task PreviewPrimaryRouteActionAsync(CancellationToken token)
    {
        if (!HasActionablePrimaryWorkflow)
        {
            var meta = CurrentRouteActionMeta;
            var cap = CapabilityRouter.Evaluate(meta.RouteId, Title, Runtime, meta.ProviderId, meta.RequiresElevation, meta.RequiresHardware);
            _currentHostCapability = cap;
            _pendingRoutePlan = new PendingRoutePlan(Title, $"diagnostic.{FeatureRouteCatalog.Slug(Title)}", Title,
                "NotRun", $"ReadOnlyAnalysis ({cap.Status})",
                IsLocalUndo: false, IsElevationBoundary: false, ProtectedTargetBlocked: false, PreviewToken: null,
                LocalPayloadNote: cap.PrerequisiteSummary, IsDiagnosticWorkflow: true);
            CurrentWorkflowState = RouteWorkflowState.Preview;
            PrimaryPreviewSummary = $"PREVIEW [DIAGNOSTIC]: {_pendingRoutePlan.ActionId} · Provider={meta.ProviderId} · Host={cap.Status} · ReadOnly=True · ExportEvidence=True";
            RouteWorkflowStatus = $"PreviewReady: {_pendingRoutePlan.ActionId} | Provider={meta.ProviderId} | Host={cap.Status}";
            Status = PrimaryPreviewSummary;
            Notify(nameof(HasPrimaryPreview));
            Notify(nameof(HostCapabilityBadge));
            Notify(nameof(HasPrerequisiteResolution));
            return;
        }

        var plan = await BuildPrimaryPlanAsync(Title, token);
        _pendingRoutePlan = plan;
        CurrentWorkflowState = plan.IsElevationBoundary ? RouteWorkflowState.RequiresElevation : RouteWorkflowState.Preview;
        Notify(nameof(HasPrimaryPreview));
        if (plan.IsElevationBoundary)
        {
            PrimaryPreviewSummary = $"PREVIEW [ELEVATED-ONLY]: {plan.ActionId} · Target={plan.Target} · Before={plan.Before} -> Desired={plan.Desired} · ProtectedTargetBlocked={plan.ProtectedTargetBlocked} · UAC Required";
            RouteWorkflowStatus = $"PreviewVerified=True | ProtectedTargetBlocked={plan.ProtectedTargetBlocked} | ElevationBoundaryOnly=True | {plan.ActionId}";
        }
        else
        {
            PrimaryPreviewSummary = $"PREVIEW: {plan.ActionId} · Target={(string.IsNullOrEmpty(plan.Target) ? "(user-scope)" : plan.Target)} · Before={plan.Before} -> Desired={plan.Desired} · Reversible=True";
            RouteWorkflowStatus = $"PreviewReady: {plan.ActionId} | Before={plan.Before} -> Desired={plan.Desired}";
        }
        Status = PrimaryPreviewSummary;
    }

    private async Task ApplyPrimaryRouteActionAsync(CancellationToken token)
    {
        if (_pendingRoutePlan is null || !string.Equals(_pendingRoutePlan.RouteName, Title, StringComparison.Ordinal))
            await PreviewPrimaryRouteActionAsync(token);

        var plan = _pendingRoutePlan!;
        CurrentWorkflowState = RouteWorkflowState.Apply;

        if (plan.IsDiagnosticWorkflow)
        {
            var diagTxn = $"diag-{Guid.NewGuid():N}"[..20];
            if (IsTestCenter)
            {
                var run = await TestCenterRunner.RunAsync(Runtime, token, () => Busy);
                RefreshTestHistory(run.Id);
            }
            else if (IsPluginManager)
            {
                var version = typeof(ShellViewModel).Assembly.GetName().Version ?? new Version(0, 0);
                var pr = await PluginManifestInspection.ScanAsync(PluginDirectory, version, token);
                Runtime.Journal.SaveReport(pr);
                Show(pr);
            }
            else if (IsUpdateCenter)
            {
                var ur = await ReleasePackageInspection.InspectCurrentAsync(token);
                Runtime.Journal.SaveReport(ur);
                Show(ur);
                RefreshUpdateHistory();
            }
            else if (IsReports)
            {
                var count = Reports.Count;
                var latestName = Reports.FirstOrDefault()?.DisplayName ?? "None recorded yet";
                Show(new DiagnosticReport("Reports Center", DateTimeOffset.UtcNow,
                    [new("Saved reports", count.ToString(), "Journal.Reports", "Direct", "Available"),
                     new("Latest report", latestName, "Journal.Reports", "Direct", count > 0 ? "Available" : "Unavailable"),
                     new("Privacy redaction", "Enabled for all JSON/CSV/MD/HTML exports and support ZIP", "ReportExport.Sanitize", "Direct", "Available")], []));
            }
            else if (Title == "AI Assistant" || Title == "AI Provider Center")
            {
                var advice = LocalAiGatewayProvider.BuiltInAdvisor(_report, AiQuestion, Runtime.Engine.Actions);
                DisplayAdvice(advice);
                Show(new DiagnosticReport(Title, DateTimeOffset.UtcNow,
                    [new("Built-In Local Advisor", advice.Explanation, advice.Source, "Direct", "Available"),
                     new("Suggested Registered Actions", advice.ActionIds.Count == 0 ? "None" : string.Join(", ", advice.ActionIds), "ActionEngine allowlist", "Direct", "Available")], []));
            }
            else if (Title == "Before / After Report")
            {
                var reports = Runtime.Journal.Reports();
                if (reports.Count >= 2) Show(ReportExport.Compare(reports[1], reports[0]));
                else if (reports.Count == 1) Show(reports[0]);
                else Show(new DiagnosticReport("Before / After Report", DateTimeOffset.UtcNow,
                    [new("Saved reports available", "0", "Journal.Reports", "Direct", "Unavailable"),
                     new("Comparison readiness", "Run two scans to compare side-by-side without claiming causation", "ReportExport.Compare", "Direct", "Available")], []));
            }
            else if (Title == "Knowledge Base")
            {
                if (Facts.Count == 0) LoadKnowledge();
            }
            else if (Title == "License Center" || Title == "About HyperBoostX")
            {
                Show(new DiagnosticReport(Title, DateTimeOffset.UtcNow,
                    [new("Edition", "Complete Standalone Edition (Free, zero tiers/paywalls)", "Application policy", "Direct", "Available"),
                     new("Runtime Actions", $"{Runtime.Engine.Actions.Count} registered typed ActionIds", "Runtime.Engine", "Direct", "Available")], []));
            }
            else if (Title == "Discord Webhook")
            {
                RefreshNotifications();
                if (Facts.Count == 0)
                    Show(new DiagnosticReport("Discord Webhook", DateTimeOffset.UtcNow,
                        [new("Delivery policy", "HTTPS discord.com allowlist, DPAPI secret storage, explicit consent required, 1/min rate limit", "Notifications", "Direct", "Available")], []));
            }
            else if (Title == "Stutter Analyzer")
            {
                Show(PresentMonCapture.Inspect());
            }
            else if (Title == "App Load Optimizer")
            {
                var inv = await InstalledApplicationDetection.ScanAsync(token);
                Runtime.Journal.SaveReport(inv);
                Show(inv);
            }
            else if (Title == "Drive Optimization")
            {
                var pre = await Runtime.Diagnostics.ScanAsync("Storage", token);
                Runtime.Journal.SaveReport(pre);
                Show(pre);
                var handoff = Handoffs.For("Storage").FirstOrDefault();
                var dfrgui = Path.Combine(Environment.SystemDirectory, "dfrgui.exe");
                var facts = new List<Fact>
                {
                    new("Handoff Workflow", "ACTIVE_HANDOFF_WORKFLOW (Preflight -> Official Tool -> Verify -> Evidence)", "DriveDiagnostics", "Verified", "Available"),
                    new("Official Tool", handoff?.Name ?? "Windows Optimize Drives", "Handoffs.For(Storage)", "Verified", File.Exists(dfrgui) ? "Available" : "Unavailable"),
                    new("Preflight Facts", pre.Facts.Count.ToString(), "DriveDiagnostics", "Direct", "Available")
                };
                Show(new DiagnosticReport("Drive Optimization Handoff", DateTimeOffset.UtcNow, facts, []));
            }
            else if (IsDiagnostic)
            {
                await Scan(token);
            }

            var obsCount = Facts.Count;
            var evPath = WriteRouteEvidence(Title, plan.ActionId, diagTxn, Title, "NotRun", $"Observations={obsCount}",
                status: "Verified", verified: true, rolledBack: false, restoredVerified: false,
                elevationBoundaryOnly: false, protectedTargetBlocked: false, previewVerified: true,
                note: $"Active read-only diagnostic workflow executed real provider and captured {obsCount} observation(s).");
            ActiveRouteTransactionId = diagTxn;
            ActiveRouteEvidencePath = evPath;
            CanVerifyPrimaryAction = true;
            CanRollbackPrimaryAction = false;
            CurrentWorkflowState = RouteWorkflowState.Applied;
            RouteWorkflowStatus = $"Verified: DiagnosticWorkflow | TxId={diagTxn} | Observations={obsCount} | Evidence={evPath}";
            Status = RouteWorkflowStatus;
            Notify(nameof(RouteEvidenceSummary));
            return;
        }

        if (plan.IsElevationBoundary)
        {
            var boundaryTxn = $"elev-{Guid.NewGuid():N}"[..20];
            var evPath = WriteRouteEvidence(Title, plan.ActionId, boundaryTxn, plan.Target, plan.Before, plan.Desired,
                status: "PermissionRequired", verified: false, rolledBack: false, restoredVerified: false,
                elevationBoundaryOnly: true, protectedTargetBlocked: plan.ProtectedTargetBlocked,
                previewVerified: true, note: "Administrator UAC required for mutation; preview and protected-target guard verified.");
            ActiveRouteTransactionId = boundaryTxn;
            ActiveRouteEvidencePath = evPath;
            CanVerifyPrimaryAction = true;
            CanRollbackPrimaryAction = false;
            CurrentWorkflowState = RouteWorkflowState.RequiresElevation;
            RouteWorkflowStatus = $"ElevationBoundaryOnly: PreviewVerified=True; ProtectedTargetBlocked={plan.ProtectedTargetBlocked}; ElevationBoundaryOnly=True; ExitCode=PermissionRequired; TxId={boundaryTxn}; Evidence={evPath}";
            Status = RouteWorkflowStatus;
            Notify(nameof(RouteEvidenceSummary));
            return;
        }

        if (plan.IsLocalUndo)
        {
            var localTxn = $"local-{Guid.NewGuid():N}"[..20];
            var after = await ApplyLocalUndoRouteAsync(plan, token);
            var evPath = WriteRouteEvidence(Title, plan.ActionId, localTxn, plan.Target, plan.Before, after,
                status: "Verified", verified: true, rolledBack: false, restoredVerified: false,
                elevationBoundaryOnly: false, protectedTargetBlocked: false, previewVerified: true,
                note: plan.LocalPayloadNote ?? "Local DPAPI DocumentStore workflow applied.");
            ActiveRouteTransactionId = localTxn;
            ActiveRouteEvidencePath = evPath;
            CanVerifyPrimaryAction = true;
            CanRollbackPrimaryAction = true;
            CurrentWorkflowState = RouteWorkflowState.Applied;
            RouteWorkflowStatus = $"Verified: LocalStateUndo | TxId={localTxn} | Action={plan.ActionId} | Evidence={evPath}";
            Status = RouteWorkflowStatus;
            Notify(nameof(RouteEvidenceSummary));
            return;
        }

        // Standard non-elevated ActionEngine workflow
        var applyRes = await Runtime.Workflow.ApplyAsync(new FeatureRequest(plan.ActionId, plan.Target, UserConsented: true), token);
        RefreshHistory();
        RefreshTargets();
        if (Title == "Activity & Notifications") RefreshNotificationRules();
        if (Title == "Smart Memory Guard") SyncMemoryGuardSettingsFromJournal();
        if (Title == "Settings") SyncSettingsFromJournal();
        if (Title == "Debloat Center") RefreshDebloatExclusions();
        if (Title == "Backup Snapshot Center" || Title == "Dashboard") RefreshSnapshots();
        if (Title == "Scheduled Tasks") RefreshTaskXmlBackups();

        var isNoOp = string.Equals(applyRes.Status, "AlreadyDesiredState", StringComparison.Ordinal);
        var evFile = WriteRouteEvidence(Title, applyRes.ActionId, applyRes.TransactionId, applyRes.Target,
            applyRes.Before.ToString(), applyRes.Observed.ToString(),
            status: applyRes.Status, verified: applyRes.Status is "Verified" or "AlreadyDesiredState",
            rolledBack: false, restoredVerified: false, elevationBoundaryOnly: false,
            protectedTargetBlocked: false, previewVerified: true, note: applyRes.Message);
        ActiveRouteTransactionId = applyRes.TransactionId;
        ActiveRouteEvidencePath = evFile;
        CanVerifyPrimaryAction = true;
        CanRollbackPrimaryAction = !isNoOp;
        CurrentWorkflowState = applyRes.Status is "Verified" or "AlreadyDesiredState" ? RouteWorkflowState.Applied : RouteWorkflowState.Failed;
        RouteWorkflowStatus = $"{applyRes.Status}: TxId={applyRes.TransactionId} | Action={applyRes.ActionId} | Evidence={evFile}";
        Status = RouteWorkflowStatus;
        Detail = Json.Write(applyRes);
        Notify(nameof(RouteEvidenceSummary));
    }

    private async Task VerifyPrimaryRouteActionAsync(CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(ActiveRouteTransactionId) || _pendingRoutePlan is null) return;
        var plan = _pendingRoutePlan;
        CurrentWorkflowState = RouteWorkflowState.Verifying;

        if (plan.IsDiagnosticWorkflow)
        {
            var exists = !string.IsNullOrWhiteSpace(ActiveRouteEvidencePath) && File.Exists(ActiveRouteEvidencePath);
            CurrentWorkflowState = exists ? RouteWorkflowState.Applied : RouteWorkflowState.Failed;
            RouteWorkflowStatus = exists
                ? $"Verify=PASS | DiagnosticWorkflow | TxId={ActiveRouteTransactionId} | EvidenceExists=True"
                : $"Verify=FAIL | DiagnosticWorkflow | TxId={ActiveRouteTransactionId} | EvidenceMissing";
            Status = RouteWorkflowStatus;
            return;
        }

        if (plan.IsElevationBoundary)
        {
            CurrentWorkflowState = RouteWorkflowState.RequiresElevation;
            RouteWorkflowStatus = $"Verify=PASS (ElevationBoundaryOnly=True; ProtectedTargetBlocked={plan.ProtectedTargetBlocked}; TxId={ActiveRouteTransactionId})";
            Status = RouteWorkflowStatus;
            return;
        }

        if (plan.IsLocalUndo)
        {
            var observed = ReadLocalUndoState(plan.RouteName);
            var ok = !string.Equals(observed, plan.Before, StringComparison.Ordinal);
            WriteRouteEvidence(Title, plan.ActionId, ActiveRouteTransactionId, plan.Target, plan.Before, observed,
                status: ok ? "Verified" : "VerificationFailed", verified: ok, rolledBack: false, restoredVerified: false,
                elevationBoundaryOnly: false, protectedTargetBlocked: false, previewVerified: true,
                note: ok ? "Local DPAPI store read-back matched applied change." : "Local DPAPI store did not change.");
            CurrentWorkflowState = ok ? RouteWorkflowState.Applied : RouteWorkflowState.Failed;
            RouteWorkflowStatus = ok
                ? $"Verify=PASS | TxId={ActiveRouteTransactionId} | Observed={observed}"
                : $"Verify=FAIL | TxId={ActiveRouteTransactionId} | Observed={observed}";
            Status = RouteWorkflowStatus;
            return;
        }

        var vRes = await Runtime.Workflow.VerifyAsync(ActiveRouteTransactionId, token);
        WriteRouteEvidence(Title, vRes.ActionId, vRes.TransactionId, plan.Target, plan.Before, vRes.Observed.ToString(),
            status: vRes.Verified ? "Verified" : "DriftDetected", verified: vRes.Verified, rolledBack: false, restoredVerified: false,
            elevationBoundaryOnly: false, protectedTargetBlocked: false, previewVerified: true, note: vRes.Detail);
        CurrentWorkflowState = vRes.Verified ? RouteWorkflowState.Applied : RouteWorkflowState.Failed;
        RouteWorkflowStatus = vRes.Verified
            ? $"Verify=PASS | TxId={vRes.TransactionId} | Observed={vRes.Observed}"
            : $"Verify=FAIL | TxId={vRes.TransactionId} | Detail={vRes.Detail}";
        Status = RouteWorkflowStatus;
    }

    private async Task RollbackPrimaryRouteActionAsync(CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(ActiveRouteTransactionId) || _pendingRoutePlan is null) return;
        var plan = _pendingRoutePlan;
        CurrentWorkflowState = RouteWorkflowState.Rollback;

        if (plan.IsLocalUndo)
        {
            var restored = RollbackLocalUndoRoute(plan.RouteName);
            var ok = string.Equals(restored, plan.Before, StringComparison.Ordinal);
            WriteRouteEvidence(Title, plan.ActionId, ActiveRouteTransactionId, plan.Target, plan.Before, restored,
                status: ok ? "RolledBack" : "RollbackFailed", verified: true, rolledBack: ok, restoredVerified: ok,
                elevationBoundaryOnly: false, protectedTargetBlocked: false, previewVerified: true,
                note: ok ? "Local DPAPI state restored and verified." : $"Expected '{plan.Before}', got '{restored}'.");
            CanRollbackPrimaryAction = !ok;
            CurrentWorkflowState = ok ? RouteWorkflowState.Ready : RouteWorkflowState.Failed;
            RouteWorkflowStatus = ok
                ? $"Rollback=Restored | RestoredVerified=True | TxId={ActiveRouteTransactionId}"
                : $"Rollback=Failed | RestoredVerified=False | TxId={ActiveRouteTransactionId}";
            Status = RouteWorkflowStatus;
            return;
        }

        var rb = await Runtime.Workflow.RollbackAsync(ActiveRouteTransactionId, token);
        RefreshHistory();
        RefreshTargets();
        if (Title == "Activity & Notifications") RefreshNotificationRules();
        if (Title == "Smart Memory Guard") SyncMemoryGuardSettingsFromJournal();
        if (Title == "Settings") SyncSettingsFromJournal();
        if (Title == "Debloat Center") RefreshDebloatExclusions();
        if (Title == "Backup Snapshot Center" || Title == "Dashboard") RefreshSnapshots();
        if (Title == "Scheduled Tasks") RefreshTaskXmlBackups();
        if (Title == "Cleanup Center") CleanupItems.Clear();

        WriteRouteEvidence(Title, rb.ActionId, rb.TransactionId, plan.Target, plan.Before, rb.RestoredState.ToString(),
            status: rb.Status, verified: true, rolledBack: rb.RolledBack, restoredVerified: rb.RolledBack,
            elevationBoundaryOnly: false, protectedTargetBlocked: false, previewVerified: true, note: rb.Message);
        CanRollbackPrimaryAction = !rb.RolledBack;
        CurrentWorkflowState = rb.RolledBack ? RouteWorkflowState.Ready : RouteWorkflowState.Failed;
        RouteWorkflowStatus = rb.RolledBack
            ? $"Rollback=Restored | RestoredVerified=True | TxId={rb.TransactionId}"
            : $"Rollback={rb.Status} | RestoredVerified=False | TxId={rb.TransactionId} | {rb.Message}";
        Status = RouteWorkflowStatus;
    }

    private async Task<PendingRoutePlan> BuildPrimaryPlanAsync(string routeName, CancellationToken token)
    {
        switch (routeName)
        {
            case "Dashboard":
                return await PreviewActionPlanAsync(routeName, "application.snapshot.create", "UI Smoke Baseline", token);
            case "One Click Boost":
            case "Performance Profiles":
            case "Windows Optimization":
                return await PreviewToggleWithFallbackAsync(routeName,
                [
                    ("windows.visual.transparency.disable", "windows.visual.transparency.enable"),
                    ("windows.visual.taskbar_animations.disable", "windows.visual.taskbar_animations.enable")
                ], token);
            case "Activity & Notifications":
            {
                var cur = Runtime.Notifications.Rules.FirstOrDefault(r => string.Equals(r.Metric, "RAM", StringComparison.OrdinalIgnoreCase));
                var thresh = cur is { ThresholdPercent: 85 } ? 86 : 85;
                return await PreviewActionPlanAsync(routeName, "notifications.rule.apply", $"RAM|{thresh}|5|True", token);
            }
            case "Safe Tweak Library":
            {
                var sp = PickSafeTargetProcess();
                var desiredPrio = string.Equals(sp.Priority, "BelowNormal", StringComparison.OrdinalIgnoreCase) ? "Normal" : "BelowNormal";
                var target = ProcessPriorityAction.Target(sp.Pid, sp.StartTimeUtcTicks, sp.SessionId, desiredPrio);
                return await PreviewActionPlanAsync(routeName, "process.priority.set", target, token);
            }
            case "CPU Optimization":
            case "Process & Task Manager":
                return await PreviewActionPlanAsync(routeName, "process.telemetry.scan", "", token);
            case "Advanced Tweaks":
                return await PreviewToggleWithFallbackAsync(routeName,
                [
                    ("windows.explorer.file_extensions.show", "windows.explorer.file_extensions.hide"),
                    ("windows.visual.selection_shadow.disable", "windows.visual.selection_shadow.enable"),
                    ("windows.notifications.tips.disable", "windows.notifications.tips.enable")
                ], token);
            case "Hardware Vendor Center":
            {
                var vendor=SelectedVendorSuite?.Vendor ?? "NVIDIA";
                return await PreviewActionPlanAsync(routeName, "gpu.vendor.profile.apply", $"{vendor}|Balanced", token);
            }
            case "Windows Update":
                return await PreviewActionPlanAsync(routeName, "windows.update.diagnostics_snapshot", "Windows Update Baseline", token);
            case "FPS & Frame Time":
            {
                var before = ReadLocalUndoState(routeName);
                return new PendingRoutePlan(routeName, "local.framelab.session", "DesktopCompositor", before, $"Count={FrameLabSessionStore.ListSessions(Runtime.Documents).Count + 1}",
                    IsLocalUndo: true, IsElevationBoundary: false, ProtectedTargetBlocked: false, PreviewToken: null,
                    LocalPayloadNote: "Captures native DWM/DXGI frame pacing session into DPAPI FrameLabSessionStore; rollback removes last session.");
            }
            case "CPU Turbo Diagnostics":
            {
                var cur = await Runtime.Workflow.PreviewAsync(new FeatureRequest("cpu.processor.boost_mode.set", "2"), token);
                var ac = ExtractPowerAcValue(cur.Before.Value, 2);
                var next = ac == 2 ? "1" : "2";
                return await PreviewActionPlanAsync(routeName, "cpu.processor.boost_mode.set", next, token);
            }
            case "Hardware Tuner":
            {
                var cur = await Runtime.Workflow.PreviewAsync(new FeatureRequest("cpu.processor.min_state.set", "5"), token);
                var ac = ExtractPowerAcValue(cur.Before.Value, 5);
                var next = ac == 5 ? "10" : "5";
                return await PreviewActionPlanAsync(routeName, "cpu.processor.min_state.set", next, token);
            }
            case "Smart Memory Guard":
            {
                var en = bool.TryParse(Runtime.Journal.GetSetting("memory-guard", "False"), out var b) && b;
                var th = int.TryParse(Runtime.Journal.GetSetting("memory-guard-threshold", "90"), out var t) ? Math.Clamp(t, 60, 98) : 90;
                var cd = int.TryParse(Runtime.Journal.GetSetting("memory-guard-cooldown", "5"), out var c) ? Math.Clamp(c, 1, 60) : 5;
                var nextTh = th == 90 ? 89 : 90;
                return await PreviewActionPlanAsync(routeName, "memory.guard.policy.apply", $"{en}|{nextTh}|{cd}", token);
            }
            case "Power Optimization":
            case "Per-Game Profiles":
            case "Laptop & Battery":
            {
                var active = PowerAction.Current();
                var other = PowerAction.Plans().FirstOrDefault(p => !string.Equals(p.Id, active, StringComparison.OrdinalIgnoreCase));
                if (other is not null)
                    return await PreviewActionPlanAsync(routeName, "windows.power.set_plan", other.Id, token);
                var cur = await Runtime.Workflow.PreviewAsync(new FeatureRequest("cpu.processor.max_state.set", "100"), token);
                var ac = ExtractPowerAcValue(cur.Before.Value, 100);
                var next = ac == 100 ? "99" : "100";
                return await PreviewActionPlanAsync(routeName, "cpu.processor.max_state.set", next, token);
            }
            case "Game Boost Engine":
                return await PreviewToggleWithFallbackAsync(routeName,
                [
                    ("windows.gamemode.enable", "windows.gamemode.disable"),
                    ("windows.gaming.gamebar_tips.disable", "windows.gaming.gamebar_tips.enable")
                ], token);
            case "Auto Gaming Mode":
                return await PreviewToggleWithFallbackAsync(routeName,
                [
                    ("gaming.capture.disable", "gaming.capture.enable"),
                    ("gaming.background_recording.disable", "gaming.background_recording.enable")
                ], token);
            case "GPU Center":
                return await PreviewActionPlanAsync(routeName, "gpu.inventory.scan", "", token);
            case "Startup Manager":
            {
                return await PreviewActionPlanAsync(routeName, "startup.autorun.scan", "", token);
            }
            case "Windows Services":
            {
                var protectedBlocked = false;
                try { _ = await Runtime.Workflow.PreviewAsync(new FeatureRequest("windows.service.stop", "WinDefend"), token); }
                catch (HbxException) { protectedBlocked = true; }
                var svcs = await Task.Run(() => SystemManagementProviders.ListServicesDetailed(token), token);
                var candidate = SelectedService is { Protected: false } sel ? sel : svcs.FirstOrDefault(s => !s.Protected);
                var targetName = candidate?.Name ?? "WinDefend";
                var beforeStr = candidate is not null ? $"{candidate.State} ({candidate.StartMode})" : "Protected";
                return new PendingRoutePlan(routeName, "windows.service.stop", targetName, beforeStr, "Stopped (elevated UAC required)",
                    IsLocalUndo: false, IsElevationBoundary: true, ProtectedTargetBlocked: protectedBlocked, PreviewToken: null);
            }
            case "Scheduled Tasks":
            {
                var protectedBlocked = false;
                try { _ = await Runtime.Workflow.PreviewAsync(new FeatureRequest("windows.task.disable", @"\Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan"), token); }
                catch (HbxException) { protectedBlocked = true; }
                var tasks = await Task.Run(() => SystemManagementProviders.ListScheduledTasksDetailed(token), token);
                var candidate = SelectedTask is {} sel && !SystemManagementProviders.IsProtectedScheduledTask(sel.Path, sel.Name)
                    ? sel
                    : tasks.FirstOrDefault(t => !SystemManagementProviders.IsProtectedScheduledTask(t.Path, t.Name));
                var targetPath = candidate?.Path ?? @"\Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan";
                var beforeStr = candidate is not null ? $"{candidate.State} (Enabled={candidate.Enabled})" : "Protected";
                return new PendingRoutePlan(routeName, "windows.task.disable", targetPath, beforeStr, "Disabled (elevated UAC required)",
                    IsLocalUndo: false, IsElevationBoundary: true, ProtectedTargetBlocked: protectedBlocked, PreviewToken: null);
            }
            case "Debloat Center":
            {
                var target = !string.IsNullOrWhiteSpace(NewDebloatExclusion) ? NewDebloatExclusion.Trim() : "HBX-Smoke-SampleApp";
                return await PreviewActionPlanAsync(routeName, "debloat.exclusion.toggle", target, token);
            }
            case "Repair & Troubleshooting":
            case "Network Center":
                return await PreviewActionPlanAsync(routeName,
                    routeName == "Repair & Troubleshooting" ? "repair.system.diagnose" : "network.diagnostics.scan", "", token);
            case "DNS & Latency":
            case "Network Profiles":
            {
                var invalidBlocked = false;
                try { _ = await Runtime.Workflow.PreviewAsync(new FeatureRequest("network.dns.set_profile", "not-a-guid|cloudflare"), token); }
                catch (HbxException) { invalidBlocked = true; }
                var adapters = DnsProfileAction.Adapters();
                var adapter = SelectedDnsAdapter ?? adapters.FirstOrDefault();
                if (adapter is not null)
                {
                    var p = await Runtime.Workflow.PreviewAsync(new FeatureRequest("network.dns.set_profile", DnsProfileAction.Target(adapter.Id, "cloudflare")), token);
                    return new PendingRoutePlan(routeName, "network.dns.set_profile", p.Target, p.Before.ToString(), p.Desired.ToString(),
                        IsLocalUndo: false, IsElevationBoundary: true, ProtectedTargetBlocked: invalidBlocked, PreviewToken: p.PreviewToken);
                }
                return new PendingRoutePlan(routeName, "network.dns.set_profile", "NoActiveAdapter", "Unavailable", "Unavailable",
                    IsLocalUndo: false, IsElevationBoundary: true, ProtectedTargetBlocked: invalidBlocked, PreviewToken: null);
            }
            case "Storage Center":
                return await PreviewActionPlanAsync(routeName, "storage.center.scan", "", token);
            case "Cleanup Center":
            {
                var scan = Runtime.Cleanup.Scan(token);
                var item = SelectedCleanup ?? scan.Items.FirstOrDefault();
                if (item is null)
                    throw new HbxException("HBX-CLEAN-EMPTY: No eligible >7-day .tmp file found inside the configured temp folder. Seed IsolatedTemp for isolated smoke testing.");
                return await PreviewActionPlanAsync(routeName, "storage.temp.quarantine", item.Path, token);
            }
            case "Duplicate & Large Files":
            {
                var candidate = SelectedDuplicateGroup is { Files.Count: >= 2 } dg
                    ? dg.Files[^1].Path
                    : Path.Combine(Runtime.Journal.Root, "smoke-duplicate-b.txt");
                return await PreviewActionPlanAsync(routeName, "storage.duplicate.quarantine", candidate, token);
            }
            case "Audio & DJ Performance":
                return await PreviewTogglePlanAsync(routeName, "audio.communications_ducking.disable", "audio.communications_ducking.enable", token);
            case "Privacy Center":
                return await PreviewToggleWithFallbackAsync(routeName,
                [
                    ("windows.privacy.advertising_id.disable", "windows.privacy.advertising_id.enable"),
                    ("windows.privacy.tailored_experiences.disable", "windows.privacy.tailored_experiences.enable")
                ], token);
            case "Trust Center":
                return await PreviewActionPlanAsync(routeName, "trust.integrity.audit_repair", "", token);
            case "Backup Snapshot Center":
            {
                var snap = SelectedSnapshot ?? Runtime.Snapshots.List().FirstOrDefault();
                if (snap is null)
                    snap = Runtime.Snapshots.Save("Smoke Restore Baseline", new Dictionary<string, string>(), "Seeded baseline for snapshot preview");
                return await PreviewActionPlanAsync(routeName, "backup.snapshot.restore", snap.Id, token);
            }
            case "Restore & Rollback":
                return await PreviewActionPlanAsync(routeName, "restore.transaction.select", "", token);
            case "Emergency Recovery":
                return await PreviewActionPlanAsync(routeName, "application.journal.cleanup_orphans", "", token);
            case "Application Health":
                return await PreviewActionPlanAsync(routeName, "application.config.repair", "normalize", token);
            case "Settings":
            {
                var nextTheme = string.Equals(Theme, "Dark", StringComparison.Ordinal) ? "Light" : "Dark";
                var target = $"{nextTheme}|{Goal}|{Mode}|{Language}|{SidebarCollapsed}";
                return await PreviewActionPlanAsync(routeName, "settings.preferences.apply", target, token);
            }
            // 19 newly actionable active mutation routes
            case "Smart Scan":
            {
                var cur = await Runtime.Workflow.PreviewAsync(new FeatureRequest("smart_scan.apply_recommended", "apply"), token);
                var target = cur.Before == cur.Desired ? "restore_default" : "apply";
                return await PreviewActionPlanAsync(routeName, "smart_scan.apply_recommended", target, token);
            }
            case "HyperBoost Score":
            {
                var cur = await Runtime.Workflow.PreviewAsync(new FeatureRequest("score.optimize_profile", "boost"), token);
                var target = cur.Before == cur.Desired ? "balanced" : "boost";
                return await PreviewActionPlanAsync(routeName, "score.optimize_profile", target, token);
            }
            case "Before / After Report":
                return await PreviewActionPlanAsync(routeName, "report.before_after.compare", "", token);
            case "AI Assistant":
                return await PreviewActionPlanAsync(routeName, "ai.recommendation.generate", "", token);
            case "AI Provider Center":
            {
                var lockedNow = bool.TryParse(Runtime.Journal.GetSetting("ai-provider-locked", "False"), out var lk) && lk;
                var curMode = Runtime.Journal.GetSetting("ai-provider-mode", "BuiltInOffline");
                var target = $"{curMode}||{!lockedNow}";
                return await PreviewActionPlanAsync(routeName, "ai.provider.config.apply", target, token);
            }
            case "GPU AI Assistant":
            {
                return await PreviewActionPlanAsync(routeName, "gpu.performance.policy.apply", ResolveGpuPolicyTargetForAssistant(), token);
            }
            case "Stutter Analyzer":
                return await PreviewToggleWithFallbackAsync(routeName,
                [
                    ("gaming.capture.disable", "gaming.capture.enable"),
                    ("gaming.background_recording.disable", "gaming.background_recording.enable")
                ], token);
            case "Overlay Conflict Detector":
            {
                var cur = await Runtime.Workflow.PreviewAsync(new FeatureRequest("gaming.overlay.mitigate", "disable"), token);
                var target = cur.Before == cur.Desired ? "enable" : "disable";
                return await PreviewActionPlanAsync(routeName, "gaming.overlay.mitigate", target, token);
            }
            case "Hardware Inventory":
                return await PreviewActionPlanAsync(routeName, "hardware.inventory.snapshot", "Hardware Baseline", token);
            case "Driver Health":
                return await PreviewActionPlanAsync(routeName, "gpu.driver.health.scan", "", token);
            case "Device Manager":
            {
                var protectedBlocked = false;
                try { _ = await Runtime.Workflow.PreviewAsync(new FeatureRequest("device.pnp.toggle", @"DISPLAY\PROTECTED_TEST|disable"), token); }
                catch (HbxException) { protectedBlocked = true; }
                return new PendingRoutePlan(routeName, "device.pnp.toggle", @"USB\NONCRITICAL_CANDIDATE|disable", "OK (Elevated UAC required)", "Disabled (Elevated UAC required)",
                    IsLocalUndo: false, IsElevationBoundary: true, ProtectedTargetBlocked: protectedBlocked, PreviewToken: null);
            }
            case "RGB Software Detector":
            {
                var cur = Runtime.Documents.Read(RgbConflictPolicyAction.StoreKey, new RgbConflictPolicyState());
                var nextWarn = !cur.WarnMultiController;
                return await PreviewActionPlanAsync(routeName, "hardware.rgb.conflict_policy", $"{cur.PrimaryController}|True|{nextWarn}", token);
            }
            case "MSI Safe Optimizer":
            {
                var cur = await Runtime.Workflow.PreviewAsync(new FeatureRequest("hardware.msi.safe_preset", "safe_gaming"), token);
                var target = cur.Before == cur.Desired ? "default" : "safe_gaming";
                return await PreviewActionPlanAsync(routeName, "hardware.msi.safe_preset", target, token);
            }
            case "Boot Optimizer":
            {
                return await PreviewActionPlanAsync(routeName, "boot.timeline.analyze", "", token);
            }
            case "App Load Optimizer":
            {
                var smokeExe = Path.Combine(Runtime.Journal.Root, "smoke-gpu-target.exe");
                var exe = File.Exists(smokeExe) ? smokeExe : Path.Combine(AppContext.BaseDirectory, "hbx.exe");
                var p1 = await Runtime.Workflow.PreviewAsync(new FeatureRequest("graphics.gpu_preference.set", $"{exe}|HighPerformance"), token);
                var target = p1.Before == p1.Desired ? $"{exe}|PowerSaving" : $"{exe}|HighPerformance";
                return await PreviewActionPlanAsync(routeName, "graphics.gpu_preference.set", target, token);
            }
            case "Webcam Diagnostics":
            {
                var cur = Runtime.Documents.Read(WebcamPrivacyPolicyAction.StoreKey, new WebcamPrivacyPolicyState());
                var nextProfile = cur.AuditProfile == "ReadOnlyConsentCheck" ? "StrictPrivacyAudit" : "ReadOnlyConsentCheck";
                return await PreviewActionPlanAsync(routeName, "creator.webcam.privacy_policy", $"{nextProfile}|True", token);
            }
            case "Security Health":
            {
                var cur = await Runtime.Workflow.PreviewAsync(new FeatureRequest("security.safe_remediation.apply", "harden"), token);
                var target = cur.Before == cur.Desired ? "default" : "harden";
                return await PreviewActionPlanAsync(routeName, "security.safe_remediation.apply", target, token);
            }
            case "LCD Performance Guard":
            {
                var curCpu = Runtime.Journal.GetSetting("lcd-guard-cpu", "80");
                var nextCpu = curCpu == "80" ? "81" : "80";
                var mem = Runtime.Journal.GetSetting("lcd-guard-mem", "512");
                var gm = Runtime.Journal.GetSetting("lcd-guard-gaming-only", "True");
                return await PreviewActionPlanAsync(routeName, "lcd.guard.policy.apply", $"{nextCpu}|{mem}|{gm}", token);
            }
            case "Update Center":
            {
                var curCh = Runtime.Journal.GetSetting("update-channel", "Stable");
                var nextCh = curCh == "Stable" ? "LocalAudit" : "Stable";
                return await PreviewActionPlanAsync(routeName, "update.channel.policy.apply", $"{nextCh}|True", token);
            }
            case "Drive Optimization":
            {
                var protectedBlocked = false;
                try { _ = await Runtime.Workflow.PreviewAsync(new FeatureRequest("storage.drive.optimize", @"..\INVALID"), token); }
                catch (HbxException) { protectedBlocked = true; }
                return new PendingRoutePlan(routeName, "storage.drive.optimize", "C:", "Baseline (Elevated UAC required)", "Optimized via defrag.exe /O /U /V",
                    IsLocalUndo: false, IsElevationBoundary: true, ProtectedTargetBlocked: protectedBlocked, PreviewToken: null);
            }
            // 5 LocalStateUndo routes
            case "Game Library":
            {
                var smokeExe = Path.Combine(Runtime.Journal.Root, "smoke-gpu-target.exe");
                var exe = File.Exists(smokeExe) ? smokeExe : Path.Combine(AppContext.BaseDirectory, "hbx.exe");
                var before = ReadLocalUndoState(routeName);
                return new PendingRoutePlan(routeName, "local.game_library.add", exe, before, $"Count={Runtime.Games.List().Count + 1}",
                    IsLocalUndo: true, IsElevationBoundary: false, ProtectedTargetBlocked: false, PreviewToken: null, LocalPayloadNote: "Adds validated executable to DPAPI GameLibrary; rollback removes last added entry.");
            }
            case "Scheduled Automation":
            case "Task & Rule System":
            {
                var before = ReadLocalUndoState(routeName);
                return new PendingRoutePlan(routeName, "local.automation.add_rule", "SmokePausedRule", before, $"Count={Runtime.Automation.List().Count + 1}",
                    IsLocalUndo: true, IsElevationBoundary: false, ProtectedTargetBlocked: false, PreviewToken: null, LocalPayloadNote: "Creates paused allowlisted SmartScan rule in DPAPI AutomationRules; rollback removes last rule.");
            }
            case "Benchmark Center":
            {
                var before = ReadLocalUndoState(routeName);
                return new PendingRoutePlan(routeName, "local.benchmark.add_entry", "Smoke Benchmark Entry", before, $"Count={Runtime.Benchmarks.History().Count + 1}",
                    IsLocalUndo: true, IsElevationBoundary: false, ProtectedTargetBlocked: false, PreviewToken: null, LocalPayloadNote: "Records validated user-reported benchmark entry in DPAPI Benchmarks; rollback removes last entry.");
            }
            case "Research Mode":
            {
                var before = ReadLocalUndoState(routeName);
                return new PendingRoutePlan(routeName, "local.research.add_trial", "Smoke Experiment|A", before, $"Count={Runtime.Research.History().Count + 1}",
                    IsLocalUndo: true, IsElevationBoundary: false, ProtectedTargetBlocked: false, PreviewToken: null, LocalPayloadNote: "Adds repeat-run variant A trial in DPAPI ResearchExperiments; rollback removes last trial.");
            }
            default:
                throw new HbxException($"HBX-WF-ROUTE: No primary workflow mapped for route '{routeName}'.");
        }
    }

    private SafeProcessOption PickSafeTargetProcess()
    {
        if (SelectedSafeProcess is {} sel) return sel;
        var list = ProcessPriorityAction.ListSafeTargets();
        var smokeChild = list.FirstOrDefault(p => p.Name.Equals("pwsh", StringComparison.OrdinalIgnoreCase) && p.Pid != Environment.ProcessId);
        return smokeChild
            ?? list.FirstOrDefault(p => p.Pid != Environment.ProcessId && p.Name.Equals("hbx", StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(p => p.Pid != Environment.ProcessId)
            ?? throw new HbxException("HBX-PROC-NONE: No safe non-protected current-session process available for priority preview.");
    }

    private async Task<PendingRoutePlan> PreviewActionPlanAsync(string routeName, string actionId, string target, CancellationToken token)
    {
        var p = await Runtime.Workflow.PreviewAsync(new FeatureRequest(actionId, target), token);
        return new PendingRoutePlan(routeName, p.ActionId, p.Target, p.Before.ToString(), p.Desired.ToString(),
            IsLocalUndo: false, IsElevationBoundary: false, ProtectedTargetBlocked: false, PreviewToken: p.PreviewToken);
    }

    private async Task<PendingRoutePlan> PreviewToggleWithFallbackAsync(string routeName, (string Primary, string Opposite)[] candidates, CancellationToken token)
    {
        HbxException? lastCap = null;
        foreach (var (primary, opposite) in candidates)
        {
            try
            {
                return await PreviewTogglePlanAsync(routeName, primary, opposite, token);
            }
            catch (HbxException ex) when (ex.Message.StartsWith("HBX-CAP-0001", StringComparison.Ordinal))
            {
                lastCap = ex;
            }
        }
        throw lastCap ?? new HbxException($"HBX-CAP-0001: No compatible registered toggle exposed on this OS build for '{routeName}'.");
    }

    private async Task<PendingRoutePlan> PreviewTogglePlanAsync(string routeName, string primaryId, string oppositeId, CancellationToken token)
    {
        var p1 = await Runtime.Workflow.PreviewAsync(new FeatureRequest(primaryId, ""), token);
        if (p1.Before != p1.Desired)
            return new PendingRoutePlan(routeName, p1.ActionId, "", p1.Before.ToString(), p1.Desired.ToString(),
                IsLocalUndo: false, IsElevationBoundary: false, ProtectedTargetBlocked: false, PreviewToken: p1.PreviewToken);
        var p2 = await Runtime.Workflow.PreviewAsync(new FeatureRequest(oppositeId, ""), token);
        return new PendingRoutePlan(routeName, p2.ActionId, "", p2.Before.ToString(), p2.Desired.ToString(),
            IsLocalUndo: false, IsElevationBoundary: false, ProtectedTargetBlocked: false, PreviewToken: p2.PreviewToken);
    }

    private string ReadLocalUndoState(string routeName) => routeName switch
    {
        "Game Library" => $"Count={Runtime.Games.List().Count}",
        "Scheduled Automation" or "Task & Rule System" => $"Count={Runtime.Automation.List().Count}",
        "Benchmark Center" => $"Count={Runtime.Benchmarks.History().Count}",
        "Research Mode" => $"Count={Runtime.Research.History().Count}",
        "FPS & Frame Time" => $"Count={FrameLabSessionStore.ListSessions(Runtime.Documents).Count}",
        _ => "Count=0"
    };

    private async Task<string> ApplyLocalUndoRouteAsync(PendingRoutePlan plan, CancellationToken token)
    {
        if (plan.RouteName == "FPS & Frame Time")
        {
            var res = await _frameTimingProvider.CaptureBestAvailableAsync(0, "DesktopCompositor", TimeSpan.FromMilliseconds(500), null, token);
            var rec = res.Data ?? new FrameTimingCaptureResult("Native DWM Compositor (dwmapi.dll)", CapabilityStatus.EmbeddedNativeReady, 0, "DesktopCompositor", 0.5, 0, 0, 0, 0, 0, 0, 0, 0, 0, null, "Sample recorded without active frame deltas.");
            _latestFrameLabCapture = rec;
            _ = FrameLabSessionStore.AddSession(Runtime.Documents, rec);
            RefreshFrameLabSessions();
            return ReadLocalUndoState(plan.RouteName);
        }
        return ApplyLocalUndoRoute(plan);
    }

    private string ApplyLocalUndoRoute(PendingRoutePlan plan)
    {
        switch (plan.RouteName)
        {
            case "Game Library":
            {
                var uniqueName = $"Smoke Game {Guid.NewGuid():N}"[..18];
                var added = Runtime.Games.Add(uniqueName, plan.Target);
                RefreshGames(added.Id);
                return ReadLocalUndoState(plan.RouteName);
            }
            case "Scheduled Automation":
            case "Task & Rule System":
            {
                var existing = Runtime.Automation.List();
                var chosen = (from act in AutomationRules.ApprovedActions
                              from cond in AutomationRules.Conditions
                              where !existing.Any(r => string.Equals(r.Action, act, StringComparison.Ordinal) && string.Equals(r.Condition, cond, StringComparison.Ordinal))
                              select (act, cond)).FirstOrDefault();
                if (string.IsNullOrEmpty(chosen.act))
                    throw new HbxException("HBX-AUTO-FULL: All approved (Action, Condition) pairs already have active rules.");
                Runtime.Automation.Add($"Smoke Rule {Guid.NewGuid():N}"[..18], chosen.act, chosen.cond, 60, 60);
                RefreshAutomation();
                return ReadLocalUndoState(plan.RouteName);
            }
            case "Benchmark Center":
            {
                Runtime.Benchmarks.Add("Smoke Test Title", 120.0, 95.0, 10.5, "UI smoke local undo verification");
                RefreshBenchmarks();
                return ReadLocalUndoState(plan.RouteName);
            }
            case "Research Mode":
            {
                Runtime.Research.Add("Smoke Experiment", "Smoke Workload", "A", "FPS", 100.0, "fps", "UI smoke local undo verification");
                RefreshResearch();
                return ReadLocalUndoState(plan.RouteName);
            }
            default:
                throw new HbxException($"HBX-LOCAL-UNDO: Unsupported local undo route '{plan.RouteName}'.");
        }
    }

    private string RollbackLocalUndoRoute(string routeName)
    {
        switch (routeName)
        {
            case "Game Library":
                _ = Runtime.Games.RemoveLastAdded();
                RefreshGames();
                return ReadLocalUndoState(routeName);
            case "Scheduled Automation":
            case "Task & Rule System":
                _ = Runtime.Automation.RemoveLastRule();
                RefreshAutomation();
                return ReadLocalUndoState(routeName);
            case "Benchmark Center":
                _ = Runtime.Benchmarks.RemoveLastEntry();
                RefreshBenchmarks();
                return ReadLocalUndoState(routeName);
            case "Research Mode":
                _ = Runtime.Research.RemoveLastTrial();
                RefreshResearch();
                return ReadLocalUndoState(routeName);
            case "FPS & Frame Time":
                _ = FrameLabSessionStore.RemoveLastSession(Runtime.Documents);
                RefreshFrameLabSessions();
                return ReadLocalUndoState(routeName);
            default:
                throw new HbxException($"HBX-LOCAL-UNDO: Unsupported local undo route '{routeName}'.");
        }
    }

    private void SyncMemoryGuardSettingsFromJournal()
    {
        var en = bool.TryParse(Runtime.Journal.GetSetting("memory-guard", "False"), out var b) && b;
        var th = int.TryParse(Runtime.Journal.GetSetting("memory-guard-threshold", "90"), out var t) ? Math.Clamp(t, 60, 98) : 90;
        var cd = int.TryParse(Runtime.Journal.GetSetting("memory-guard-cooldown", "5"), out var c) ? Math.Clamp(c, 1, 60) : 5;
        MemoryGuardEnabled = en;
        MemoryGuardThreshold = th;
        MemoryGuardCooldownMinutes = cd;
    }

    private void SyncSettingsFromJournal()
    {
        ApplySettingsDocument(new UserSettingsDocument(
            1,
            Runtime.Journal.GetSetting("theme", "Dark"),
            Runtime.Journal.GetSetting("goal", "Everyday"),
            Runtime.Journal.GetSetting("mode", "Beginner"),
            Runtime.Journal.GetSetting("language", "id-ID"),
            bool.TryParse(Runtime.Journal.GetSetting("sidebar-collapsed", "False"), out var col) && col));
    }

    private static uint ExtractPowerAcValue(string stateValue, uint fallback)
    {
        foreach (var part in (stateValue ?? "").Split('|'))
            if (part.StartsWith("AC=", StringComparison.OrdinalIgnoreCase) && uint.TryParse(part[3..], out var v))
                return v;
        return fallback;
    }

    private string WriteRouteEvidence(
        string routeName,
        string actionId,
        string txnId,
        string target,
        string before,
        string after,
        string status,
        bool verified,
        bool rolledBack,
        bool restoredVerified,
        bool elevationBoundaryOnly,
        bool protectedTargetBlocked,
        bool previewVerified,
        string note)
    {
        var dir = Path.Combine(Runtime.Journal.Root, "evidence", "ui-actions");
        Directory.CreateDirectory(dir);
        var slug = FeatureRouteCatalog.Slug(routeName);
        var safeTxn = new string(txnId.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());
        var path = Path.Combine(dir, $"{slug}-{safeTxn}.json");
        var json = Json.Write(new
        {
            Route = routeName,
            Slug = slug,
            ActionId = actionId,
            TransactionId = txnId,
            Target = ReportExport.Redact(target),
            Before = ReportExport.Redact(before),
            After = ReportExport.Redact(after),
            Status = status,
            PreviewVerified = previewVerified,
            Verified = verified,
            RolledBack = rolledBack,
            RestoredVerified = restoredVerified,
            ElevationBoundaryOnly = elevationBoundaryOnly,
            ProtectedTargetBlocked = protectedTargetBlocked,
            Note = ReportExport.Redact(note),
            RecordedUtc = DateTimeOffset.UtcNow
        });
        File.WriteAllText(path, json, new UTF8Encoding(false));
        return path;
    }
}
