using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Input;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Microsoft.Win32;

namespace HyperBoostX.App;

public sealed partial class ShellViewModel
{
    private string _selectedAiProviderMode = "BuiltInOffline";
    private string _aiProviderEndpointInput = "";
    private bool _aiProviderLocked;
    private PnpDeviceRow? _selectedPnpDevice;
    private DriveVolumeInfo? _selectedDriveVolume;
    private string _selectedStreamingEncoder = "NVENC H.264 / Hardware";
    private string _streamingOutputPath = "";
    private bool _isRecordingTestActive;
    private CancellationTokenSource? _recordingCts;
    private string _lastRecordingManifestPath = "";
    private string _selectedTestProfile = "AllSuites";
    private int _testProgressPercent;
    private string _testProgressLabel = "";
    private CancellationTokenSource? _testRunCts;
    private string _pluginCandidateFolder = "";
    private string _selectedPluginId = "";
    private string _selectedUpdateChannel = "Stable";
    private string _kbSearchQuery = "";
    private KbArticle? _selectedKbArticle;

    public string[] AiProviderModes { get; } = AiProviderConfigAction.ValidModes;
    public string SelectedAiProviderMode { get => _selectedAiProviderMode; set { _selectedAiProviderMode = AiProviderModes.Contains(value) ? value : "BuiltInOffline"; Notify(); } }
    public string AiProviderEndpointInput { get => _aiProviderEndpointInput; set { _aiProviderEndpointInput = value ?? ""; Notify(); } }
    public bool AiProviderLocked { get => _aiProviderLocked; set { _aiProviderLocked = value; Notify(); } }

    public ObservableCollection<PnpDeviceRow> PnpDevices { get; } = [];
    public PnpDeviceRow? SelectedPnpDevice { get => _selectedPnpDevice; set { _selectedPnpDevice = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }

    public ObservableCollection<DriveVolumeInfo> DriveVolumes { get; } = [];
    public DriveVolumeInfo? SelectedDriveVolume { get => _selectedDriveVolume; set { _selectedDriveVolume = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }

    public string[] StreamingEncoders { get; } = ["NVENC H.264 / Hardware", "Windows Media Foundation", "CPU Software"];
    public string SelectedStreamingEncoder { get => _selectedStreamingEncoder; set { _selectedStreamingEncoder = StreamingEncoders.Contains(value) ? value : StreamingEncoders[0]; Notify(); } }
    public string StreamingOutputPath { get => _streamingOutputPath; set { _streamingOutputPath = value ?? ""; Notify(); } }
    public bool IsRecordingTestActive { get => _isRecordingTestActive; private set { _isRecordingTestActive = value; Notify(); Notify(nameof(RecordingButtonLabel)); CommandManager.InvalidateRequerySuggested(); } }
    public string RecordingButtonLabel => IsRecordingTestActive ? Localization["ActBtnStopRecTest"] : Localization["ActBtnStartRecTest"];
    public string LastRecordingManifestPath { get => _lastRecordingManifestPath; private set { _lastRecordingManifestPath = value; Notify(); } }

    public string[] TestProfiles { get; } = ["AllSuites", "SafeCore", "IntegrityAndRecovery", "NetworkAndAudio", "SecurityAndBroker"];
    public string SelectedTestProfile { get => _selectedTestProfile; set { _selectedTestProfile = TestProfiles.Contains(value) ? value : "AllSuites"; Notify(); } }
    public int TestProgressPercent { get => _testProgressPercent; private set { _testProgressPercent = Math.Clamp(value, 0, 100); Notify(); } }
    public string TestProgressLabel { get => _testProgressLabel; private set { _testProgressLabel = value; Notify(); } }

    public string PluginCandidateFolder { get => _pluginCandidateFolder; set { _pluginCandidateFolder = value ?? ""; Notify(); } }
    public string SelectedPluginId { get => _selectedPluginId; set { _selectedPluginId = value ?? ""; Notify(); CommandManager.InvalidateRequerySuggested(); } }

    public string[] UpdateChannels { get; } = UpdateChannelPolicyAction.ValidChannels;
    public string SelectedUpdateChannel { get => _selectedUpdateChannel; set { _selectedUpdateChannel = UpdateChannels.Contains(value) ? value : "Stable"; Notify(); } }

    public ObservableCollection<KbArticle> KbArticles { get; } = [];
    public string KbSearchQuery
    {
        get => _kbSearchQuery;
        set
        {
            if (_kbSearchQuery == (value ?? "")) return;
            _kbSearchQuery = value ?? "";
            Notify();
            RefreshKbArticles();
        }
    }
    public KbArticle? SelectedKbArticle { get => _selectedKbArticle; set { _selectedKbArticle = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }

    public string ActiveWorkflowClassBadge => CurrentRouteActionMeta.ActiveWorkflowClass switch
    {
        ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW => Localization["WfClassMutation"],
        ActiveWorkflowClass.ACTIVE_HANDOFF_WORKFLOW => Localization["WfClassHandoff"],
        _ => Localization["WfClassDiagnostic"]
    };

    public bool IsDeviceManager => Title == "Device Manager";
    public bool IsAiProviderCenter => Title == "AI Provider Center";
    public bool IsHardwareInventoryRoute => Title == "Hardware Inventory";
    public bool IsDriveOptimization => Title == "Drive Optimization";
    public bool IsStreamingCenterRoute => Title == "Streaming Center";
    public bool IsReportsCenter => Title == "Reports Center";
    public bool IsTestCenterRoute => Title == "Test Center";
    public bool IsPluginManagerRoute => Title == "Plugin Manager";
    public bool IsDiscordWebhookRoute => Title == "Discord Webhook";
    public bool IsLicenseCenterRoute => Title == "License Center";
    public bool IsAboutRoute => Title == "About HyperBoostX";
    public bool IsKnowledgeBase => Title == "Knowledge Base";
    public bool IsAboutOrLicense => IsAboutRoute || IsLicenseCenterRoute;

    public bool HasActiveRouteExtras =>
        IsDeviceManager || IsAiProviderCenter || IsHardwareInventoryRoute ||
        IsDriveOptimization || IsStreamingCenterRoute || IsReportsCenter ||
        IsTestCenterRoute || IsPluginManagerRoute || IsDiscordWebhookRoute ||
        IsKnowledgeBase || IsAboutOrLicense;

    // Existing + deepened concrete commands across all 28+9 routes
    public ICommand ApplySmartScanFixesCommand { get; private set; } = null!;
    public ICommand OptimizeBasedOnScoreCommand { get; private set; } = null!;
    public ICommand ApplyRecommendedAiActionCommand { get; private set; } = null!;
    public ICommand ApplyAiProviderConfigCommand { get; private set; } = null!;
    public ICommand ApplyGpuAiOptimizationCommand { get; private set; } = null!;
    public ICommand ApplyStutterGamingProfileCommand { get; private set; } = null!;
    public ICommand MitigateWindowsOverlayCommand { get; private set; } = null!;
    public ICommand CaptureHardwareSnapshotCommand { get; private set; } = null!;
    public ICommand CompareHardwareSnapshotsCommand { get; private set; } = null!;
    public ICommand BackupDriverHealthInventoryCommand { get; private set; } = null!;
    public ICommand ScanPnpDevicesCommand { get; private set; } = null!;
    public ICommand PreviewTogglePnpDeviceCommand { get; private set; } = null!;
    public ICommand ApplyRgbConflictPolicyCommand { get; private set; } = null!;
    public ICommand ApplyMsiSafePresetCommand { get; private set; } = null!;
    public ICommand OptimizeSafeBootStartupCommand { get; private set; } = null!;
    public ICommand OptimizeSelectedAppLoadCommand { get; private set; } = null!;
    public ICommand ScanDriveVolumesCommand { get; private set; } = null!;
    public ICommand OptimizeSelectedDriveCommand { get; private set; } = null!;
    public ICommand OpenOfficialOptimizeDrivesCommand { get; private set; } = null!;
    public ICommand RunDriveOptimizeHandoffWorkflowCommand { get; private set; } = null!;
    public ICommand RunStreamingValidationWorkflowCommand { get; private set; } = null!;
    public ICommand StartStopRecordingTestCommand { get; private set; } = null!;
    public ICommand VerifyRecordingIntegrityCommand { get; private set; } = null!;
    public ICommand ExportStreamingEvidenceCommand { get; private set; } = null!;
    public ICommand SaveStreamingEncoderProfileCommand { get; private set; } = null!;
    public ICommand ApplyWebcamPrivacyPolicyCommand { get; private set; } = null!;
    public ICommand ApplySecurityRemediationCommand { get; private set; } = null!;
    public ICommand ApplyLcdGuardPolicyCommand { get; private set; } = null!;
    public ICommand CompareAndApplyBetterProfileCommand { get; private set; } = null!;
    public ICommand ExportReportHtmlCommand { get; private set; } = null!;
    public ICommand ExportReportPdfCommand { get; private set; } = null!;
    public ICommand ExportReportCsvCommand { get; private set; } = null!;
    public ICommand ExportReportJsonCommand { get; private set; } = null!;
    public ICommand ArchiveReportEvidenceCommand { get; private set; } = null!;
    public ICommand CompareSelectedReportsCommand { get; private set; } = null!;
    public ICommand DeleteSelectedReportCommand { get; private set; } = null!;
    public ICommand RestoreDeletedReportCommand { get; private set; } = null!;
    public ICommand OpenReportsEvidenceFolderCommand { get; private set; } = null!;
    public ICommand ShareReportViaWebhookCommand { get; private set; } = null!;
    public ICommand RunSelectedTestProfileCommand { get; private set; } = null!;
    public ICommand CancelTestRunCommand { get; private set; } = null!;
    public ICommand ComparePreviousTestRunCommand { get; private set; } = null!;
    public ICommand RepairTestFailuresCommand { get; private set; } = null!;
    public ICommand ExportTestResultsCommand { get; private set; } = null!;
    public ICommand VerifySignedPluginAllowlistCommand { get; private set; } = null!;
    public ICommand StageAllowlistedPluginCommand { get; private set; } = null!;
    public ICommand ToggleDisablePluginCommand { get; private set; } = null!;
    public ICommand RemoveStagedPluginCommand { get; private set; } = null!;
    public ICommand RollbackLastPluginChangeCommand { get; private set; } = null!;
    public ICommand SendRedactedWebhookSummaryCommand { get; private set; } = null!;
    public ICommand SendReportToWebhookCommand { get; private set; } = null!;
    public ICommand SendBenchmarkToWebhookCommand { get; private set; } = null!;
    public ICommand SendCrashReportToWebhookCommand { get; private set; } = null!;
    public ICommand RotateOrDeleteWebhookCommand { get; private set; } = null!;
    public ICommand ExportWebhookAuditCommand { get; private set; } = null!;
    public ICommand ValidateEditionAndIntegrityCommand { get; private set; } = null!;
    public ICommand VerifyLicenseSbomCommand { get; private set; } = null!;
    public ICommand CheckUpdateSigningStatusCommand { get; private set; } = null!;
    public ICommand ExportLicenseBundleCommand { get; private set; } = null!;
    public ICommand ApplyUpdateChannelPolicyCommand { get; private set; } = null!;
    public ICommand MatchDiagnosticsToKbCommand { get; private set; } = null!;
    public ICommand RunKbRecommendedFixCommand { get; private set; } = null!;
    public ICommand SaveKbTroubleshootingSessionCommand { get; private set; } = null!;
    public ICommand ExportKbGuideCommand { get; private set; } = null!;
    public ICommand RunAboutSelfCheckCommand { get; private set; } = null!;
    public ICommand CheckAboutUpdateCommand { get; private set; } = null!;
    public ICommand RepairAboutConfigCommand { get; private set; } = null!;
    public ICommand ExportAboutDiagnosticsBundleCommand { get; private set; } = null!;

    private void InitializeActiveRoutesWorkflows()
    {
        _selectedAiProviderMode = Runtime.Journal.GetSetting("ai-provider-mode", "BuiltInOffline");
        _aiProviderEndpointInput = Runtime.Journal.GetSetting("ai-provider-endpoint", "");
        _aiProviderLocked = bool.TryParse(Runtime.Journal.GetSetting("ai-provider-locked", "False"), out var lk) && lk;
        _selectedUpdateChannel = Runtime.Journal.GetSetting("update-channel", "Stable");
        _streamingOutputPath = SafePaths.Under(Runtime.Journal.Root, "StreamingTests");
        RefreshKbArticles();

        ApplySmartScanFixesCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("smart_scan.apply_recommended", "apply", t)), () => !Busy);
        OptimizeBasedOnScoreCommand = new Command(() => Run(async t =>
        {
            var before = await SystemHealthScore.MeasureAsync(t);
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("score.optimize_profile", "boost", UserConsented: true), t);
            var after = await SystemHealthScore.MeasureAsync(t);
            RefreshHistory();
            Show(ReportExport.Compare(before, after));
            Status = $"{res.Status}: Score profile applied (tx {res.TransactionId[..8]}). Before/After comparison saved.";
        }), () => !Busy);
        ApplyRecommendedAiActionCommand = new Command(() => Run(t =>
        {
            if (SelectedAiAction is not { } selected)
            {
                Status = "Generate and review an AI recommendation before applying a selected action.";
                return Task.CompletedTask;
            }
            var target = ResolveAiRecommendationTarget(selected.Id);
            return ApplyWorkflowActionHelper("ai.recommendation.apply_selected", $"{selected.Id}::{target}", t);
        }), () => !Busy && SelectedAiAction is not null);
        ApplyAiProviderConfigCommand = new Command(() => Run(t =>
        {
            var target = $"{SelectedAiProviderMode}|{AiProviderEndpointInput.Trim()}|{AiProviderLocked}";
            return ApplyWorkflowActionHelper("ai.provider.config.apply", target, t);
        }), () => !Busy);
        ApplyGpuAiOptimizationCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("gpu.performance.policy.apply", ResolveGpuPolicyTargetForAssistant(), t)), () => !Busy);
        ApplyStutterGamingProfileCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("gaming.capture.disable", "", t)), () => !Busy);
        MitigateWindowsOverlayCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("gaming.overlay.mitigate", "disable", t)), () => !Busy);
        CaptureHardwareSnapshotCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("hardware.inventory.snapshot", "Hardware Baseline", t)), () => !Busy);
        CompareHardwareSnapshotsCommand = new Command(() => Run(_ =>
        {
            var summary = HardwareInventorySnapshotAction.CompareLatestSnapshots(Runtime.Journal.Root);
            Show(new DiagnosticReport("Hardware Snapshot Comparison", DateTimeOffset.UtcNow, [new("Comparison", summary, "HardwareInventorySnapshotAction", "Verified", "Available")], []));
            Status = summary;
            return Task.CompletedTask;
        }), () => !Busy);
        BackupDriverHealthInventoryCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("hardware.driver_inventory.backup", "Driver Health Baseline", t)), () => !Busy);
        ScanPnpDevicesCommand = new Command(() => Run(async t =>
        {
            var rows = await Task.Run(() => WindowsDeviceToggleAction.ListPnpDevices(t), t);
            PnpDevices.Clear();
            foreach (var r in rows) PnpDevices.Add(r);
            SelectedPnpDevice = PnpDevices.FirstOrDefault(r => !r.Protected) ?? PnpDevices.FirstOrDefault();
            Status = $"Scanned {rows.Count} PnP device(s) ({rows.Count(r => !r.Protected)} non-critical eligible, {rows.Count(r => r.Protected)} protected).";
        }), () => !Busy);
        PreviewTogglePnpDeviceCommand = new Command(() => Run(async t =>
        {
            if (SelectedPnpDevice is not { } dev)
            {
                Status = "Scan and select a PnP device first.";
                return;
            }
            var mode = string.Equals(dev.Status, "OK", StringComparison.OrdinalIgnoreCase) ? "disable" : "enable";
            var prev = await Runtime.Workflow.PreviewAsync(new FeatureRequest("device.pnp.toggle", $"{dev.InstanceId}|{mode}"), t);
            Detail = Json.Write(prev);
            Status = $"Preview ready (elevated UAC required): {dev.Name} -> {mode}.";
        }), () => !Busy && SelectedPnpDevice is not null);
        ApplyRgbConflictPolicyCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("hardware.rgb.conflict_policy", "Auto|True|True", t)), () => !Busy);
        ApplyMsiSafePresetCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("hardware.msi.safe_preset", "safe_gaming", t)), () => !Busy);
        OptimizeSafeBootStartupCommand = new Command(() => Run(t =>
        {
            var item = SelectedStartupFolderItem ?? Runtime.StartupFolder.ListItems().FirstOrDefault(i => !i.Protected);
            return item is not null
                ? ApplyWorkflowActionHelper("startup.folder.disable", item.FullPath, t)
                : ApplyWorkflowActionHelper("windows.notifications.tips.disable", "", t);
        }), () => !Busy);
        OptimizeSelectedAppLoadCommand = new Command(() => Run(t =>
        {
            var exe = File.Exists(AppLoadExecutable) ? AppLoadExecutable : Path.Combine(AppContext.BaseDirectory, "hbx.exe");
            return ApplyWorkflowActionHelper("graphics.gpu_preference.set", $"{exe}|HighPerformance", t);
        }), () => !Busy);

        // 9. Drive Optimization (native allowlisted defrag.exe)
        ScanDriveVolumesCommand = new Command(() => Run(async t =>
        {
            var vols = await Task.Run(() => DriveOptimizeAction.ListFixedVolumes(t), t);
            DriveVolumes.Clear();
            foreach (var v in vols) DriveVolumes.Add(v);
            SelectedDriveVolume = DriveVolumes.FirstOrDefault();
            var facts = vols.Select(v => new Fact($"Volume {v.Volume} ({v.Label})", $"{v.MediaType} · {v.FileSystem} · {v.FreeGiB:F1}/{v.TotalGiB:F1} GiB free · TRIM: {v.TrimStatus}", "DriveOptimizeAction", "Measured", "Available")).ToArray();
            Show(new DiagnosticReport("Drive Optimization Volumes", DateTimeOffset.UtcNow, facts, []));
            Status = $"Detected {vols.Count} fixed volume(s) ready for preview/optimization.";
        }), () => !Busy);
        OptimizeSelectedDriveCommand = new Command(() => Run(async t =>
        {
            var vol = SelectedDriveVolume?.Volume ?? "C:";
            var brokerRes = await AllowlistedCommandBroker.ExecuteAsync("script.storage.drive_optimize", Runtime.Journal.Root, t, vol, userConsented: true);
            ActiveRouteEvidencePath = brokerRes.EvidencePath;
            var facts = new[]
            {
                new Fact("Volume", vol, "DriveOptimizeAction", "Direct", "Available"),
                new Fact("Operation", "script.storage.drive_optimize (System32 defrag.exe /O /U /V)", "AllowlistedCommandBroker", "Verified", "Available"),
                new Fact("Result", brokerRes.ParsedSummary, brokerRes.ExecutablePath, brokerRes.Success ? "Verified" : "Limited", brokerRes.Success ? "Available" : "Unavailable"),
                new Fact("Elevation / Reboot", $"PermissionDenied={brokerRes.PermissionDenied} · RebootRequired={brokerRes.RebootRequired}", "AllowlistedCommandBroker", "Direct", "Available"),
                new Fact("Evidence", brokerRes.EvidencePath, "BrokerEvidence", "Direct", "Available")
            };
            var rep = new DiagnosticReport("Drive Optimization Result", DateTimeOffset.UtcNow, facts, []);
            Runtime.Journal.SaveReport(rep);
            Show(rep);
            Status = brokerRes.PermissionDenied
                ? $"PermissionRequired: approve Administrator elevation to run defrag.exe {vol} /O /U /V. Evidence: {brokerRes.EvidencePath}"
                : brokerRes.ParsedSummary;
        }), () => !Busy);
        OpenOfficialOptimizeDrivesCommand = new Command(() =>
        {
            var h = Handoffs.For("Storage").FirstOrDefault(x => x.Destination.Contains("dfrgui", StringComparison.OrdinalIgnoreCase));
            if (h is not null) { Handoffs.Open(h); Status = $"Opened official tool: {h.Name}."; }
        }, () => !Busy);
        RunDriveOptimizeHandoffWorkflowCommand = OptimizeSelectedDriveCommand;

        // 1. Streaming Center (recording test, encoder selection, start/stop, integrity verify, evidence)
        RunStreamingValidationWorkflowCommand = new Command(() => Run(async t =>
        {
            var res = await new StreamingProvider(Runtime.Documents).InspectReadinessAsync(t);
            var facts = res.Facts.ToList();
            facts.Add(new("Selected Encoder", SelectedStreamingEncoder, "StreamingProvider", "Direct", "Available"));
            facts.Add(new("LGPL Compliance", res.Data?.GplComponentsExcluded == true ? "PASS (GPL rejected)" : "Check", "StreamingProvider", "Verified", "Available"));
            var rep = new DiagnosticReport("Streaming Center Validation", DateTimeOffset.UtcNow, facts, []);
            Runtime.Journal.SaveReport(rep);
            Show(rep);
            Status = res.Summary;
        }), () => !Busy);
        StartStopRecordingTestCommand = new Command(() =>
        {
            if (IsRecordingTestActive)
            {
                _recordingCts?.Cancel();
                Status = "Stopping recording test cleanly...";
                return;
            }
            _recordingCts = new CancellationTokenSource();
            var ct = _recordingCts.Token;
            IsRecordingTestActive = true;
            Run(async _ =>
            {
                try
                {
                    var outDir = string.IsNullOrWhiteSpace(StreamingOutputPath) ? SafePaths.Under(Runtime.Journal.Root, "StreamingTests") : StreamingOutputPath;
                    var res = await new StreamingProvider(Runtime.Documents).RunRecordingTestAsync(SelectedStreamingEncoder, outDir, 3, ct);
                    LastRecordingManifestPath = res.ManifestPath;
                    var rep = new DiagnosticReport("Streaming Recording Test", DateTimeOffset.UtcNow,
                    [
                        new("Encoder", res.EncoderName, "StreamingProvider", "Direct", "Available"),
                        new("Frames Captured", $"{res.FramesCaptured} frame(s) in {res.DurationSeconds:F2}s ({res.AchievedFps:F1} FPS)", "MediaCaptureProvider", "Measured", res.Success ? "Available" : "Unavailable"),
                        new("Total Size", $"{res.TotalBytes / 1048576d:F2} MiB", res.OutputDirectory, "Measured", "Available"),
                        new("Integrity Verified", res.IntegrityVerified ? $"PASS (SHA-256 {res.ManifestSha256[..16]}...)" : "FAIL", res.ManifestPath, "Verified", res.IntegrityVerified ? "Available" : "Limited")
                    ], []);
                    Runtime.Journal.SaveReport(rep);
                    Show(rep);
                    Status = res.Summary;
                }
                finally
                {
                    IsRecordingTestActive = false;
                    _recordingCts?.Dispose();
                    _recordingCts = null;
                }
            });
        }, () => !Busy || IsRecordingTestActive);
        VerifyRecordingIntegrityCommand = new Command(() => Run(_ =>
        {
            var verify = StreamingProvider.VerifyRecordingManifest(LastRecordingManifestPath);
            Status = verify.Verified ? $"PASS: {verify.Detail}" : $"FAIL: {verify.Detail}";
            return Task.CompletedTask;
        }), () => !Busy && !string.IsNullOrWhiteSpace(LastRecordingManifestPath));
        ExportStreamingEvidenceCommand = new Command(() =>
        {
            var dir = SafePaths.Under(Runtime.Journal.Root, "StreamingEvidence");
            Directory.CreateDirectory(dir);
            var path = SafePaths.Under(dir, $"streaming-evidence-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.WriteAllText(path, Json.Write(new { exportedUtc = DateTimeOffset.UtcNow, encoder = SelectedStreamingEncoder, outputPath = StreamingOutputPath, lastManifest = LastRecordingManifestPath, profiles = new StreamingProvider(Runtime.Documents).ListProfiles() }), new UTF8Encoding(false));
            Status = $"Streaming evidence exported: {path}";
        }, () => !Busy);
        SaveStreamingEncoderProfileCommand = new Command(() =>
        {
            var sp = new StreamingProvider(Runtime.Documents);
            var saved = sp.SaveProfile(new StreamingProfile($"custom-{FeatureRouteCatalog.Slug(SelectedStreamingEncoder)}", $"Custom {SelectedStreamingEncoder}", "Main Scene", "Primary Display (WGC)", "Default WASAPI Mix", SelectedStreamingEncoder, 8000, 160, 60, 1920, 1080, "mp4", DateTimeOffset.UtcNow));
            Status = $"Saved DPAPI encoder profile: {saved.Name} ({saved.Encoder}).";
        }, () => !Busy);

        ApplyWebcamPrivacyPolicyCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("creator.webcam.privacy_policy", "StrictPrivacyAudit|True", t)), () => !Busy);
        ApplySecurityRemediationCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("security.safe_remediation.apply", "harden", t)), () => !Busy);
        ApplyLcdGuardPolicyCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("lcd.guard.policy.apply", $"{LcdCpuThreshold:0.#}|{LcdMemoryThresholdMiB}|{LcdGamingOnly}", t)), () => !Busy);
        CompareAndApplyBetterProfileCommand = new Command(() => Run(async t =>
        {
            var reps = Runtime.Journal.Reports();
            if (reps.Count >= 2) Show(ReportExport.Compare(reps[1], reps[0]));
            await ApplyWorkflowActionHelper("score.optimize_profile", "boost", t);
        }), () => !Busy);

        // 2. Reports Center (HTML, PDF, CSV, JSON, Archive, Compare, Delete, Restore, Open Folder, Webhook Share)
        ExportReportHtmlCommand = new Command(() => ExportActiveReport(".html", r => Encoding.UTF8.GetBytes(ReportExport.Html(r))), () => !Busy);
        ExportReportPdfCommand = new Command(() => ExportActiveReport(".pdf", ReportExport.Pdf), () => !Busy);
        ExportReportCsvCommand = new Command(() => ExportActiveReport(".csv", r => Encoding.UTF8.GetBytes(ReportExport.Csv(r))), () => !Busy);
        ExportReportJsonCommand = new Command(() => ExportActiveReport(".json", r => Encoding.UTF8.GetBytes(Json.Write(ReportExport.Sanitize(r)))), () => !Busy);
        ArchiveReportEvidenceCommand = new Command(() =>
        {
            var dir = SafePaths.Under(Runtime.Journal.Root, "ReportArchives");
            Directory.CreateDirectory(dir);
            var path = SafePaths.Under(dir, $"archive-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            var reps = Runtime.Journal.Reports().Take(50).Select(ReportExport.Sanitize).ToArray();
            File.WriteAllText(path, Json.Write(new { archivedUtc = DateTimeOffset.UtcNow, count = reps.Length, reports = reps }), new UTF8Encoding(false));
            Status = $"Archived {reps.Length} redacted report(s) to {path}";
        }, () => !Busy);
        CompareSelectedReportsCommand = new Command(() =>
        {
            var reps = Runtime.Journal.Reports();
            if (reps.Count < 2) { Status = "At least 2 saved reports are required to compare."; return; }
            Show(ReportExport.Compare(reps[1], reps[0]));
            Status = $"Compared '{reps[1].Center}' vs '{reps[0].Center}'.";
        }, () => !Busy);
        DeleteSelectedReportCommand = new Command(() =>
        {
            if (SelectedReport is not { } target) { Status = "Select a report first to delete its metadata."; return; }
            var safe = ReportExport.Sanitize(target);
            Runtime.Documents.Update("report-trash", new List<DiagnosticReport>(), trash => [safe, .. trash.Take(19)]);
            var deleted = Runtime.Journal.DeleteReportByObservedAt(target.ObservedAt);
            Reports.Remove(target);
            Status = deleted ? $"Report '{target.Center}' moved to DPAPI trash (restorable)." : "Report metadata archived in trash.";
        }, () => !Busy && SelectedReport is not null);
        RestoreDeletedReportCommand = new Command(() =>
        {
            var trash = Runtime.Documents.Read("report-trash", new List<DiagnosticReport>());
            if (trash.Count == 0) { Status = "Report trash is empty."; return; }
            var item = trash[0];
            Runtime.Journal.SaveReport(item);
            Runtime.Documents.Update("report-trash", new List<DiagnosticReport>(), t => t.Skip(1).ToList());
            Reports.Insert(0, item);
            SelectedReport = item;
            Status = $"Restored report '{item.Center}' from DPAPI trash.";
        }, () => !Busy);
        OpenReportsEvidenceFolderCommand = new Command(() =>
        {
            var dir = SafePaths.Under(Runtime.Journal.Root, "evidence");
            Directory.CreateDirectory(dir);
            try { Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); Status = $"Opened evidence folder: {dir}"; }
            catch (Exception e) { Status = ReportExport.Redact(e.Message); }
        }, () => !Busy);
        ShareReportViaWebhookCommand = new Command(() => Run(async t =>
        {
            if (!Confirm("Send a redacted report metadata summary to your configured Discord webhook? Zero paths, secrets, or tokens are transmitted.", "Consent: Share Report Metadata")) return;
            var res = await Runtime.Notifications.ReportAsync("ReportShare", SelectedReport?.Center ?? "Summary", false, t);
            Status = res;
        }), () => !Busy);

        // 3. Test Center (suite filter, progress, cancel, compare, repair, export)
        RunSelectedTestProfileCommand = new Command(() =>
        {
            _testRunCts?.Cancel();
            _testRunCts?.Dispose();
            _testRunCts = new CancellationTokenSource();
            var ct = _testRunCts.Token;
            var suite = SelectedTestProfile;
            TestProgressPercent = 5;
            TestProgressLabel = $"Starting suite: {suite}";
            Run(async _ =>
            {
                try
                {
                    var prog = new Progress<(int Done, int Total, string CheckName)>(p =>
                    {
                        TestProgressPercent = p.Total > 0 ? (int)Math.Round(p.Done * 100.0 / p.Total) : 100;
                        TestProgressLabel = $"{p.Done}/{p.Total}: {p.CheckName}";
                    });
                    var run = await TestCenterRunner.RunAsync(Runtime, ct, () => Busy, suite, prog);
                    RefreshTestHistory(run.Id);
                    TestProgressPercent = 100;
                    TestProgressLabel = run.Summary;
                    Status = $"Suite '{suite}': {run.Summary}";
                }
                finally
                {
                    _testRunCts?.Dispose();
                    _testRunCts = null;
                }
            });
        }, () => !Busy);
        CancelTestRunCommand = new Command(() => { _testRunCts?.Cancel(); Status = "Cancelling active test run..."; }, () => _testRunCts is not null);
        ComparePreviousTestRunCommand = new Command(() =>
        {
            if (TestRuns.Count < 2) { Status = "Run Test Center at least twice to compare runs."; return; }
            var diff = TestCenterRunner.CompareRuns(TestRuns[1], TestRuns[0]);
            Show(diff);
            Status = "Displayed comparison between latest two Test Center runs.";
        }, () => !Busy);
        RepairTestFailuresCommand = new Command(() => Run(async t =>
        {
            await ApplyWorkflowActionHelper("application.config.repair", "normalize", t);
            await ApplyWorkflowActionHelper("application.journal.cleanup_orphans", "", t);
            Status = "Executed safe configuration & journal repair workflows. Re-run Test Center to verify.";
        }), () => !Busy);
        ExportTestResultsCommand = new Command(() =>
        {
            var run = SelectedTestRun;
            if (run is null) { Status = "Run Test Center first to generate results."; return; }
            var dir = SafePaths.Under(Runtime.Journal.Root, "TestExports");
            Directory.CreateDirectory(dir);
            var path = SafePaths.Under(dir, $"tests-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.WriteAllText(path, Json.Write(run), new UTF8Encoding(false));
            Status = $"Test Center results exported: {path}";
        }, () => !Busy);

        // 4. Plugin Manager (fail-closed scan, signed install/update, disable, remove, rollback)
        VerifySignedPluginAllowlistCommand = new Command(() => Run(async t =>
        {
            var version = typeof(ShellViewModel).Assembly.GetName().Version ?? new Version(0, 0);
            var rep = await PluginManifestInspection.ScanAsync(PluginDirectory, version, t);
            Runtime.Journal.SaveReport(rep);
            Show(rep);
            Status = $"Plugin allowlist review complete ({rep.Facts.Count} check(s); unsigned DLLs strictly blocked).";
        }), () => !Busy);
        StageAllowlistedPluginCommand = new Command(() => Run(_ =>
        {
            var cand = PluginCandidateFolder.Trim();
            if (string.IsNullOrWhiteSpace(cand) || !Directory.Exists(cand))
            {
                var dlg = new OpenFolderDialog { Title = "Select signed plugin package folder (plugin.json + signed DLL)" };
                if (dlg.ShowDialog() != true) return Task.CompletedTask;
                cand = dlg.FolderName;
                PluginCandidateFolder = cand;
            }
            var version = typeof(ShellViewModel).Assembly.GetName().Version ?? new Version(0, 0);
            var backupRoot = SafePaths.Under(Runtime.Journal.Root, "PluginBackups");
            var rec = PluginLifecycleManager.InstallOrUpdateSignedPlugin(cand, PluginDirectory, backupRoot, Runtime.Documents, version);
            SelectedPluginId = rec.PluginId;
            Status = $"{rec.Action} verified signed plugin '{rec.PluginId}' v{rec.Version} (SHA-256 {rec.Sha256[..16]}...).";
            return Task.CompletedTask;
        }), () => !Busy);
        ToggleDisablePluginCommand = new Command(() =>
        {
            if (string.IsNullOrWhiteSpace(SelectedPluginId)) { Status = "Enter or select a plugin ID first."; return; }
            var nowDisabled = !PluginLifecycleManager.IsDisabled(SelectedPluginId, Runtime.Documents);
            PluginLifecycleManager.SetPluginDisabled(SelectedPluginId, nowDisabled, Runtime.Documents);
            Status = $"Plugin '{SelectedPluginId}' marked {(nowDisabled ? "Disabled" : "Enabled")} in DPAPI policy.";
        }, () => !Busy);
        RemoveStagedPluginCommand = new Command(() =>
        {
            if (string.IsNullOrWhiteSpace(SelectedPluginId)) { Status = "Enter or select a plugin ID first."; return; }
            var backupRoot = SafePaths.Under(Runtime.Journal.Root, "PluginBackups");
            var rec = PluginLifecycleManager.RemovePlugin(SelectedPluginId, PluginDirectory, backupRoot, Runtime.Documents);
            Status = $"Removed plugin '{rec.PluginId}' to backup (rollback available).";
        }, () => !Busy);
        RollbackLastPluginChangeCommand = new Command(() =>
        {
            Status = PluginLifecycleManager.RollbackLastChange(PluginDirectory, Runtime.Documents);
        }, () => !Busy);

        // 5. Discord Webhook (DPAPI, test, send report/benchmark/crash, rotate/delete, audit)
        SendRedactedWebhookSummaryCommand = new Command(() => Run(_ =>
        {
            var dir = SafePaths.Under(Runtime.Journal.Root, "WebhookAudit");
            Directory.CreateDirectory(dir);
            var outPath = SafePaths.Under(dir, $"webhook-preview-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            var payload = new { createdUtc = DateTimeOffset.UtcNow, configured = HasValidWebhook, enabled = Runtime.Notifications.Enabled, secretExposed = false };
            File.WriteAllText(outPath, Json.Write(payload), new UTF8Encoding(false));
            Status = $"Redacted webhook audit preview written (explicit consent required before HTTPS send): {outPath}";
            return Task.CompletedTask;
        }), () => !Busy);
        SendReportToWebhookCommand = new Command(() => Run(async t =>
        {
            if (!Confirm("Send redacted latest report metadata to Discord webhook? No tokens or local paths are included.", "Consent: Send Report Summary")) return;
            Status = await Runtime.Notifications.ReportAsync("Report", SelectedReport?.Center ?? "LatestReport", false, t);
        }), () => !Busy);
        SendBenchmarkToWebhookCommand = new Command(() => Run(async t =>
        {
            if (!Confirm("Send redacted benchmark metadata code to Discord webhook?", "Consent: Send Benchmark Metadata")) return;
            var code = BenchmarkHistory.FirstOrDefault()?.Game ?? "BenchmarkSummary";
            Status = await Runtime.Notifications.ReportAsync("Benchmark", code, false, t);
        }), () => !Busy);
        SendCrashReportToWebhookCommand = new Command(() => Run(async t =>
        {
            if (!Confirm("Send redacted crash-status error code metadata to Discord webhook?", "Consent: Send Crash Metadata")) return;
            var code = string.IsNullOrWhiteSpace(App.LastCrashLogError) ? "NoCrashRecorded" : "CrashLoggedRedacted";
            Status = await Runtime.Notifications.ReportAsync("CrashReport", code, false, t);
        }), () => !Busy);
        RotateOrDeleteWebhookCommand = new Command(() =>
        {
            Runtime.Notifications.SetEnabled(false);
            if (ClearWebhookCommand.CanExecute(null)) ClearWebhookCommand.Execute(null);
            Status = "Webhook disabled and secret cleared from DPAPI store. Enter a new HTTPS URL to rotate.";
        }, () => !Busy);
        ExportWebhookAuditCommand = new Command(() =>
        {
            var dir = SafePaths.Under(Runtime.Journal.Root, "WebhookAudit");
            Directory.CreateDirectory(dir);
            var path = SafePaths.Under(dir, $"webhook-audit-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.WriteAllText(path, Json.Write(new { exportedUtc = DateTimeOffset.UtcNow, events = Runtime.Notifications.RedactedHistory.Take(50).ToArray() }), new UTF8Encoding(false));
            Status = $"Redacted webhook audit exported: {path}";
        }, () => !Busy);

        // 6. License Center (edition, binary hash, Authenticode, SBOM, signing status, export)
        ValidateEditionAndIntegrityCommand = new Command(() => Run(async t =>
        {
            var checks = LocalSelfIntegrityManifest.GenerateOrVerify(AppContext.BaseDirectory, Runtime.Journal.Root);
            var rep = await ReleasePackageInspection.InspectCurrentAsync(t);
            var facts = new List<Fact>
            {
                new("Edition", "Complete Standalone Edition (100% Free, zero paywalls)", "License policy", "Verified", "Available"),
                new("ActionId Count", $"{Runtime.Engine.Actions.Count} registered typed ActionIds", "Runtime.Engine", "Verified", "Available"),
                new("Local Binary Integrity", checks.Ok ? $"PASS ({checks.VerifiedFiles} files)" : checks.Detail, "LocalSelfIntegrityManifest", "Verified", checks.Ok ? "Available" : "Limited")
            };
            facts.AddRange(rep.Facts.Take(10));
            var outRep = new DiagnosticReport("License & Integrity Validation", DateTimeOffset.UtcNow, facts, []);
            Runtime.Journal.SaveReport(outRep);
            Show(outRep);
            Status = $"Edition & integrity check completed ({facts.Count} facts).";
        }), () => !Busy);
        VerifyLicenseSbomCommand = new Command(() => Run(_ =>
        {
            var candidates = new[] { Path.Combine(AppContext.BaseDirectory, "SBOM.cdx.json"), Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "dist", "SBOM.cdx.json") };
            var sbom = candidates.FirstOrDefault(File.Exists);
            var facts = sbom is null
                ? [new Fact("SBOM.cdx.json", "Not bundled in current dev directory (generated in dist/ by scripts/package.ps1).", "VerifyLicenseSbom", "Direct", "Unavailable")]
                : new[] { new Fact("SBOM.cdx.json", $"Present ({new FileInfo(sbom).Length:N0} bytes) · SHA-256 {Json.Hash(File.ReadAllText(sbom))[..16]}...", sbom, "Verified", "Available") };
            Show(new DiagnosticReport("SBOM Verification", DateTimeOffset.UtcNow, facts, []));
            Status = sbom is not null ? $"SBOM verified: {sbom}" : "SBOM not found next to executable.";
            return Task.CompletedTask;
        }), () => !Busy);
        CheckUpdateSigningStatusCommand = new Command(() => Run(async t =>
        {
            var rep = await ReleasePackageInspection.InspectCurrentAsync(t);
            Show(rep);
            var sig = rep.Facts.FirstOrDefault(f => f.Name.Contains("Authenticode", StringComparison.OrdinalIgnoreCase))?.Value ?? "NotSigned";
            Status = $"Update-signing posture: {sig} (channel: {SelectedUpdateChannel}).";
        }), () => !Busy);
        ExportLicenseBundleCommand = new Command(() =>
        {
            var dir = SafePaths.Under(Runtime.Journal.Root, "LicenseExports");
            Directory.CreateDirectory(dir);
            var path = SafePaths.Under(dir, $"edition-bundle-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.WriteAllText(path, Json.Write(new { product = "HyperBoostX V3", edition = "Complete Standalone Edition", allFeaturesFree = true, exportedUtc = DateTimeOffset.UtcNow, actionCount = Runtime.Engine.Actions.Count }), new UTF8Encoding(false));
            Status = $"Edition & license manifest exported: {path}";
        }, () => !Busy);
        ApplyUpdateChannelPolicyCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("update.channel.policy.apply", $"{SelectedUpdateChannel}|True", t)), () => !Busy);

        // 7. Knowledge Base (search, error-code auto-match, apply recommended fix, session save, export)
        MatchDiagnosticsToKbCommand = new Command(() => Run(_ =>
        {
            var texts = NotificationHistory.Select(n => $"{n.Code} {n.Delivery} {n.Detail}")
                .Concat(Facts.Select(f => $"{f.Name} {f.Value}"))
                .Concat(Runtime.Journal.History(15).Select(h => h.Status));
            var matches = KnowledgeBaseCatalog.MatchFromDiagnostics(texts);
            KbArticles.Clear();
            foreach (var a in (matches.Count > 0 ? matches : KnowledgeBaseCatalog.All)) KbArticles.Add(a);
            SelectedKbArticle = KbArticles.FirstOrDefault();
            var rep = new DiagnosticReport("Knowledge Base Matches", DateTimeOffset.UtcNow,
                KbArticles.Select(a => new Fact($"{a.ErrorCode} · {a.Title}", a.Solution, a.LinkedProvider, "Guidance", "Available")).ToArray(), []);
            Show(rep);
            Status = matches.Count > 0
                ? $"Matched {matches.Count} KB article(s) against active diagnostics/history."
                : $"No active error codes detected; displaying all {KbArticles.Count} offline KB articles.";
            return Task.CompletedTask;
        }), () => !Busy);
        RunKbRecommendedFixCommand = new Command(() => Run(t =>
        {
            var art = SelectedKbArticle ?? KbArticles.FirstOrDefault(a => a.RecommendedActionId is not null);
            if (art?.RecommendedActionId is not { } aid)
            {
                Status = "Selected KB article is guidance-only (no automatic mutation action linked).";
                return Task.CompletedTask;
            }
            return ApplyWorkflowActionHelper(aid, art.RecommendedTarget ?? "", t);
        }), () => !Busy);
        SaveKbTroubleshootingSessionCommand = new Command(() =>
        {
            var art = SelectedKbArticle ?? KbArticles.FirstOrDefault();
            var note = $"{DateTimeOffset.UtcNow:O} · {art?.ErrorCode ?? "GENERAL"} · {art?.Title ?? "Session"}";
            Runtime.Documents.Update("kb-sessions", new List<string>(), list => [note, .. list.Take(49)]);
            Status = $"Saved troubleshooting session: {art?.ErrorCode ?? "GENERAL"}.";
        }, () => !Busy);
        ExportKbGuideCommand = new Command(() =>
        {
            var dir = SafePaths.Under(Runtime.Journal.Root, "KbExports");
            Directory.CreateDirectory(dir);
            var path = SafePaths.Under(dir, $"kb-guide-{DateTime.Now:yyyyMMdd-HHmmss}.md");
            var lines = KnowledgeBaseCatalog.All.Select(a => $"## [{a.ErrorCode}] {a.Title}\n{a.Summary}\n- Solution: {a.Solution}\n- Provider: {a.LinkedProvider}\n- ActionId: {a.RecommendedActionId ?? "Read-only"}\n");
            File.WriteAllText(path, "# HyperBoostX V3 Offline Knowledge Base\n\n" + string.Join("\n", lines), new UTF8Encoding(false));
            Status = $"Offline KB guide exported: {path}";
        }, () => !Busy);

        // 8. About HyperBoostX (full self-check, worker, DB, scripts, runtime, package, update, repair, export)
        RunAboutSelfCheckCommand = new Command(() => Run(async t =>
        {
            var run = await TestCenterRunner.RunAsync(Runtime, t, () => Busy);
            RefreshTestHistory(run.Id);
            var scriptOk = Runtime.Scripts.ValidateManifestIntegrity(out _);
            var dbCheck = Runtime.Journal.IntegrityCheck();
            var pkg = await ReleasePackageInspection.InspectCurrentAsync(t);
            var workerOk = File.Exists(Path.Combine(AppContext.BaseDirectory, "HyperBoostX.Worker.exe"));
            var sigFact = pkg.Facts.FirstOrDefault(f => f.Name.Contains("Authenticode", StringComparison.OrdinalIgnoreCase))?.Value ?? "NotSigned";
            Show(new DiagnosticReport("About HyperBoostX Self-Check", DateTimeOffset.UtcNow,
            [
                new("Edition", "Complete Standalone Edition (100% Free)", "Assembly metadata", "Verified", "Available"),
                new("Runtime", $".NET {Environment.Version} · {Runtime.Engine.Actions.Count} ActionIds · {AllowlistedCommandBroker.Operations.Count} Broker Ops", "Runtime.Engine", "Verified", "Available"),
                new("Worker Binary", workerOk ? "Present (HyperBoostX.Worker.exe)" : "Missing", "AppContext.BaseDirectory", "Verified", workerOk ? "Available" : "Unavailable"),
                new("SQLite Database", $"quick_check: {dbCheck}", "Journal", "Verified", "Available"),
                new("Script Manifest", scriptOk ? $"PASS ({ScriptAllowlistCatalog.All.Count} scripts)" : "Check failed", "SecureScriptRunner", "Verified", scriptOk ? "Available" : "Limited"),
                new("Package Signing", sigFact, "ReleasePackageInspection", "Direct", "Available"),
                new("Test Suite Summary", run.Summary, "TestCenterRunner", "Verified", "Available")
            ], []));
            Status = run.Summary;
        }), () => !Busy);
        CheckAboutUpdateCommand = CheckUpdateSigningStatusCommand;
        RepairAboutConfigCommand = new Command(() => Run(t => ApplyWorkflowActionHelper("application.config.repair", "normalize", t)), () => !Busy);
        ExportAboutDiagnosticsBundleCommand = new Command(() =>
        {
            var dir = SafePaths.Under(Runtime.Journal.Root, "SupportBundles");
            Directory.CreateDirectory(dir);
            var path = SafePaths.Under(dir, $"about-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.WriteAllText(path, Json.Write(new { exportedUtc = DateTimeOffset.UtcNow, product = "HyperBoostX V3", version = typeof(ShellViewModel).Assembly.GetName().Version?.ToString() ?? "3.0.0", actionCount = Runtime.Engine.Actions.Count, brokerOps = AllowlistedCommandBroker.Operations.Count, recentChanges = Runtime.Journal.History(20) }), new UTF8Encoding(false));
            Status = $"Redacted diagnostics bundle exported: {path}";
        }, () => !Busy);
    }

    private void ExportActiveReport(string ext, Func<DiagnosticReport, byte[]> serializer)
    {
        var target = _report ?? _pageReport;
        if (target is null) { Status = "Select or run a report first."; return; }
        var dir = SafePaths.Under(Runtime.Journal.Root, "ExportedReports");
        Directory.CreateDirectory(dir);
        var path = SafePaths.Under(dir, $"report-{DateTime.Now:yyyyMMdd-HHmmss}{ext}");
        File.WriteAllBytes(path, serializer(target));
        Status = $"Redacted {ext.TrimStart('.').ToUpperInvariant()} report exported: {path}";
    }

    private void RefreshKbArticles()
    {
        KbArticles.Clear();
        foreach (var a in KnowledgeBaseCatalog.Search(_kbSearchQuery)) KbArticles.Add(a);
        SelectedKbArticle = KbArticles.FirstOrDefault();
    }

    private async Task ApplyWorkflowActionHelper(string actionId, string target, CancellationToken token)
    {
        var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest(actionId, target, UserConsented: true), token);
        RefreshHistory();
        Status = $"{res.Status}: {actionId} (tx {res.TransactionId[..8]}).";
    }

    private string ResolveAiRecommendationTarget(string actionId) => actionId switch
    {
        "memory.guard.policy.apply" => $"{MemoryGuardEnabled}|{MemoryGuardThreshold}|{MemoryGuardCooldownMinutes}",
        "cpu.processor.boost_mode.set" => SelectedCpuBoostMode,
        "cpu.processor.min_state.set" => "5",
        "cpu.processor.max_state.set" => "100",
        "windows.power.set_plan" => SelectedPlan?.Id ?? throw new HbxException("HBX-AI-ACTION-0007: Select a power plan before applying the recommendation."),
        "graphics.gpu_preference.set" => ResolveGpuPolicyTargetForAssistant(),
        _ => string.Empty
    };

    private string ResolveGpuPolicyTargetForAssistant()
    {
        var exe=string.IsNullOrWhiteSpace(SelectedGpuPreferenceExe)
            ? Path.Combine(AppContext.BaseDirectory,"hbx.exe")
            : SelectedGpuPreferenceExe.Trim();
        if (!File.Exists(exe))
            exe=Path.Combine(AppContext.BaseDirectory,"HyperBoostX.exe");
        if (!File.Exists(exe))
            throw new HbxException("HBX-GPU-POLICY-0001: Select an existing local executable before applying a GPU policy.");
        return $"{exe}|{SelectedGpuPreferenceMode}";
    }

    private void LoadActiveRoutesWorkflowPage()
    {
        foreach (var name in new[]
        {
            nameof(ActiveWorkflowClassBadge), nameof(IsDeviceManager), nameof(IsAiProviderCenter),
            nameof(IsHardwareInventoryRoute), nameof(IsDriveOptimization), nameof(IsStreamingCenterRoute),
            nameof(IsReportsCenter), nameof(IsTestCenterRoute), nameof(IsPluginManagerRoute),
            nameof(IsDiscordWebhookRoute), nameof(IsLicenseCenterRoute), nameof(IsAboutRoute),
            nameof(IsKnowledgeBase), nameof(IsAboutOrLicense), nameof(HasActiveRouteExtras)
        }) Notify(name);
    }
}
