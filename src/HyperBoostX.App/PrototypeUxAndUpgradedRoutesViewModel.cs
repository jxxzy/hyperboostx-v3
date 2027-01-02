using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Input;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Microsoft.Win32;

namespace HyperBoostX.App;

public sealed record RouteCapabilityCard(
    string Id,
    string Title,
    string RawName,
    string BadgeText,
    string LifecycleHint,
    string Provider,
    string CommandName,
    string? ActionId,
    string Recovery,
    bool IsReversible,
    string IconGlyph);

public sealed record RecentRouteEventItem(
    string Title,
    string Detail,
    string TimeDisplay,
    string Glyph);

public sealed partial class ShellViewModel
{
    private string _activeRouteTab = "Workspace";
    private string _routeHistorySearch = "";
    private bool _isMiniMonitorVisible;
    private readonly HashSet<string> _favoriteRouteNames = new(StringComparer.Ordinal);
    private string _advancedTweakSearch = "";
    private AdvancedTweakRow? _selectedAdvancedTweak;
    private string _selectedGpuPreferenceExe = "";
    private string _selectedGpuPreferenceMode = "HighPerformance";
    private string _selectedPcieAspmMode = "0";
    private string _selectedUsbSuspendMode = "0";
    private string _cpuThrottleIndicator = "Click 'Sample Per-Core PDH Turbo' to measure live logical-core performance & parking.";
    private int _frameLabDurationSeconds = 1;
    private FrameLabSessionRecord? _selectedFrameLabSession;
    private FrameLabSessionRecord? _baselineFrameLabSession;
    private VendorSoftwareDetection.VendorSuiteRow? _selectedVendorSuite;
    private string _selectedServiceStartupMode = "Manual";
    private string _taskScopeFilter = "All";
    private ScheduledTaskXmlBackupAction.SavedTaskXmlBackup? _selectedTaskXmlBackup;
    private string _selectedTaskXmlPreview = "";
    private string _debloatSearch = "";
    private string _debloatCategoryFilter = "All";
    private string _updateChannelFilter = "All";
    private int _activeHoursStart = 8;
    private int _activeHoursEnd = 17;
    private string _selectedOptionalFeature = "TelnetClient";
    private string _repairPlanSummary = "Click 'Run Full Repair Diagnosis' to inspect servicing services, CBS.log [SR] tail, and 48h System errors.";
    private string _repairConsoleOutput = "";

    // Prototype Shell UX: Favorites, Sub-Tabs, Mini Monitor, Quick Access
    public ObservableCollection<Navigation> FavoriteRoutes { get; } = [];
    public bool HasFavoriteRoutes => FavoriteRoutes.Count > 0;
    public bool IsCurrentRouteFavorite => _favoriteRouteNames.Contains(Title);
    public string FavoriteGlyph => IsCurrentRouteFavorite ? "★" : "☆";
    public string ActiveRouteTab
    {
        get => _activeRouteTab;
        set
        {
            var next = value is "Workspace" or "Evidence" or "History" or "Help" or "Technical" ? value : "Workspace";
            if (next == "Technical" && !Expert) next = "Workspace";
            if (_activeRouteTab == next) return;
            _activeRouteTab = next;
            Notify();
            Notify(nameof(IsWorkspaceTab));
            Notify(nameof(IsEvidenceTab));
            Notify(nameof(IsHistoryTab));
            Notify(nameof(IsHelpTab));
            Notify(nameof(IsTechnicalTab));
            if (next == "History") RefreshRouteJournalHistory();
        }
    }
    public bool IsWorkspaceTab => _activeRouteTab == "Workspace";
    public bool IsEvidenceTab => _activeRouteTab == "Evidence";
    public bool IsHistoryTab => _activeRouteTab == "History";
    public bool IsHelpTab => _activeRouteTab == "Help";
    public bool IsTechnicalTab => _activeRouteTab == "Technical";
    public bool IsMiniMonitorVisible { get => _isMiniMonitorVisible; set { _isMiniMonitorVisible = value; Notify(); } }
    public ObservableCollection<Change> RouteJournalHistory { get; } = [];
    public string RouteHistorySearch { get => _routeHistorySearch; set { if (_routeHistorySearch == value) return; _routeHistorySearch = value ?? ""; Notify(); RefreshRouteJournalHistory(); } }
    public string RouteTechnicalSummary =>
        $"FeatureId: {FeatureId}\nWorkspace: {ActiveWorkspace}\nProviderId: {CurrentRouteActionMeta.ProviderId}\nPrimaryActionId: {CurrentRouteActionMeta.PrimaryActionId ?? "diagnostic-only"}\nPrimaryCommand: {CurrentRouteActionMeta.PrimaryCommand}\nWorkflowKind: {CurrentRouteActionMeta.WorkflowKind}\nUiPanel: {CurrentRouteActionMeta.UiPanel}\nSecurityPolicy: {CurrentRouteActionMeta.SecurityPolicy}\nElevationRequired: {CurrentRouteActionMeta.RequiresElevation}\nHardwareRequired: {CurrentRouteActionMeta.RequiresHardware}\nRebootMayBeRequired: {CurrentRouteActionMeta.RequiresReboot}";
    public string RouteEvidenceSummary => string.IsNullOrWhiteSpace(ActiveRouteTransactionId)
        ? $"No workflow run in this session yet for '{Title}'. Click Preview then Apply to record transaction ID and SHA-256 evidence."
        : $"TransactionId: {ActiveRouteTransactionId}\nEvidencePath: {ActiveRouteEvidencePath}\nWorkflowStatus: {RouteWorkflowStatus}";

    // 12 Upgraded Route View State Flags & Collections
    public bool IsAdvancedTweaks => Title == "Advanced Tweaks";
    public bool IsHardwareTuner => Title == "Hardware Tuner";
    public ObservableCollection<AdvancedTweakRow> AdvancedTweaks { get; } = [];
    public ObservableCollection<AdvancedTweakRow> FilteredAdvancedTweaks { get; } = [];
    public string AdvancedTweakSearch { get => _advancedTweakSearch; set { _advancedTweakSearch = value ?? ""; Notify(); ApplyAdvancedTweakFilter(); } }
    public AdvancedTweakRow? SelectedAdvancedTweak { get => _selectedAdvancedTweak; set { _selectedAdvancedTweak = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }

    public ObservableCollection<UserGpuPreferenceAction.GpuAppPreferenceRow> GpuPreferences { get; } = [];
    public string SelectedGpuPreferenceExe { get => _selectedGpuPreferenceExe; set { _selectedGpuPreferenceExe = value ?? ""; Notify(); CommandManager.InvalidateRequerySuggested(); } }
    public string[] GpuPreferenceModes { get; } = ["HighPerformance", "PowerSaving", "SystemDefault"];
    public string SelectedGpuPreferenceMode { get => _selectedGpuPreferenceMode; set { _selectedGpuPreferenceMode = GpuPreferenceModes.Contains(value) ? value : "HighPerformance"; Notify(); } }
    public string[] PcieAspmModes { get; } = ["0", "1", "2"];
    public string SelectedPcieAspmMode { get => _selectedPcieAspmMode; set { _selectedPcieAspmMode = PcieAspmModes.Contains(value) ? value : "0"; Notify(); } }
    public string[] UsbSuspendModes { get; } = ["0", "1"];
    public string SelectedUsbSuspendMode { get => _selectedUsbSuspendMode; set { _selectedUsbSuspendMode = UsbSuspendModes.Contains(value) ? value : "0"; Notify(); } }
    public ObservableCollection<HardwareSensorSample> HardwareSensors { get; } = [];
    private bool _showVirtualNetworkSensors;
    private IReadOnlyList<HardwareSensorSample> _lastRawHardwareSensors = [];
    public bool ShowVirtualNetworkSensors
    {
        get => _showVirtualNetworkSensors;
        set { if (_showVirtualNetworkSensors == value) return; _showVirtualNetworkSensors = value; Notify(); ApplyHardwareSensorFilter(); }
    }
    public static bool IsVirtualNetworkFilterSensor(HardwareSensorSample sample) =>
        string.Equals(sample.HardwareType, "Network", StringComparison.OrdinalIgnoreCase) &&
        (sample.HardwareName.Contains("WFP", StringComparison.OrdinalIgnoreCase) ||
         sample.HardwareName.Contains("QoS Packet Scheduler", StringComparison.OrdinalIgnoreCase) ||
         sample.HardwareName.Contains("Kernel Debugger", StringComparison.OrdinalIgnoreCase) ||
         sample.HardwareName.Contains("Local Area Connection*", StringComparison.OrdinalIgnoreCase) ||
         sample.HardwareName.Contains("Native WiFi Filter", StringComparison.OrdinalIgnoreCase) ||
         sample.HardwareName.Contains("Virtual WiFi Filter", StringComparison.OrdinalIgnoreCase));
    private void ApplyHardwareSensorFilter()
    {
        HardwareSensors.Clear();
        var filtered = _showVirtualNetworkSensors
            ? _lastRawHardwareSensors
            : _lastRawHardwareSensors.Where(s => !IsVirtualNetworkFilterSensor(s));
        foreach (var s in filtered.Take(80)) HardwareSensors.Add(s);
    }

    public ObservableCollection<PerCoreTurboRow> PerCoreTurboRows { get; } = [];
    public string CpuThrottleIndicator { get => _cpuThrottleIndicator; private set { _cpuThrottleIndicator = value; Notify(); } }

    public ObservableCollection<FrameLabSessionRecord> FrameLabSessions { get; } = [];
    public FrameLabSessionRecord? SelectedFrameLabSession { get => _selectedFrameLabSession; set { _selectedFrameLabSession = value; Notify(); NotifyFrameLabDisplays(); CommandManager.InvalidateRequerySuggested(); } }
    public FrameLabSessionRecord? BaselineFrameLabSession { get => _baselineFrameLabSession; set { _baselineFrameLabSession = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }
    public int[] FrameLabDurationOptions { get; } = [1, 2, 5];
    public int FrameLabDurationSeconds { get => _frameLabDurationSeconds; set { _frameLabDurationSeconds = FrameLabDurationOptions.Contains(value) ? value : 1; Notify(); } }
    public string FrameLabAvgFpsDisplay => SelectedFrameLabSession is {} s ? $"{s.AverageFps:F1} FPS" : "N/A";
    public string FrameLabFrameTimeDisplay => SelectedFrameLabSession is {} s ? $"{s.AverageFrameTimeMs:F2} ms" : "N/A";
    public string FrameLabOnePctLowDisplay => SelectedFrameLabSession is {} s ? $"{s.OnePercentLowFps:F1} FPS" : "N/A";
    public string FrameLabPointOnePctLowDisplay => SelectedFrameLabSession is {} s ? $"{s.ZeroPointOnePercentLowFps:F1} FPS" : "N/A";
    public string FrameLabStutterDisplay => SelectedFrameLabSession is {} s ? $"{s.StutterCount} / {s.HitchCount}" : "N/A";
    public string FrameLabEngineDisplay => SelectedFrameLabSession is {} s ? s.Source : "Native DWM / DXGI ETW";

    public ObservableCollection<VendorSoftwareDetection.VendorSuiteRow> VendorSuites { get; } = [];
    public VendorSoftwareDetection.VendorSuiteRow? SelectedVendorSuite { get => _selectedVendorSuite; set { _selectedVendorSuite = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }

    public string[] ServiceStartupModes { get; } = ["Automatic", "Manual", "Disabled"];
    public string SelectedServiceStartupMode { get => _selectedServiceStartupMode; set { _selectedServiceStartupMode = ServiceStartupModes.Contains(value) ? value : "Manual"; Notify(); } }

    public string[] TaskScopeFilters { get; } = ["All", "Third-Party / User", "Microsoft / System"];
    public string TaskScopeFilter { get => _taskScopeFilter; set { _taskScopeFilter = TaskScopeFilters.Contains(value) ? value : "All"; Notify(); ApplyTaskFilter(); } }
    public ObservableCollection<ScheduledTaskXmlBackupAction.SavedTaskXmlBackup> SavedTaskXmlBackups { get; } = [];
    public ScheduledTaskXmlBackupAction.SavedTaskXmlBackup? SelectedTaskXmlBackup { get => _selectedTaskXmlBackup; set { _selectedTaskXmlBackup = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }
    public string SelectedTaskXmlPreview { get => _selectedTaskXmlPreview; private set { _selectedTaskXmlPreview = value; Notify(); } }

    public ObservableCollection<InstalledAppRow> FilteredClassifiedApps { get; } = [];
    public string[] DebloatCategoryFilters { get; } = ["All", "Optional", "Essential", "Excluded", "Store/AppX", "Win32"];
    public string DebloatSearch { get => _debloatSearch; set { _debloatSearch = value ?? ""; Notify(); ApplyDebloatFilter(); } }
    public string DebloatCategoryFilter { get => _debloatCategoryFilter; set { _debloatCategoryFilter = DebloatCategoryFilters.Contains(value) ? value : "All"; Notify(); ApplyDebloatFilter(); } }
    public string SelectedAppImpactPreview => SelectedClassifiedApp is {} app
        ? $"{app.Name} ({app.Scope} · {app.Version})\nPublisher: {app.Publisher} · Status: {app.Classification}\n" +
          (app.EssentialProtected ? "Protected system/runtime/security package — removal blocked." : "Optional package — review dependencies before removing via Windows Settings.")
        : "Select an application row to preview classification and dependency hints.";

    public ObservableCollection<WindowsOperations.WindowsUpdateRow> WindowsUpdates { get; } = [];
    public ObservableCollection<WindowsOperations.WindowsUpdateRow> FilteredWindowsUpdates { get; } = [];
    public string[] UpdateChannelFilters { get; } = ["All", "WUA Software", "OS Servicing (QFE)", "Defender", "Driver"];
    public string UpdateChannelFilter { get => _updateChannelFilter; set { _updateChannelFilter = UpdateChannelFilters.Contains(value) ? value : "All"; Notify(); ApplyUpdateFilter(); } }
    public int[] HourOptions { get; } = Enumerable.Range(0, 24).ToArray();
    public int ActiveHoursStart { get => _activeHoursStart; set { _activeHoursStart = Math.Clamp(value, 0, 23); Notify(); } }
    public int ActiveHoursEnd { get => _activeHoursEnd; set { _activeHoursEnd = Math.Clamp(value, 0, 23); Notify(); } }
    public IReadOnlyList<string> SafeOptionalFeatures => OptionalFeatureAction.SafeFeatures;
    public string SelectedOptionalFeature { get => _selectedOptionalFeature; set { _selectedOptionalFeature = value; Notify(); } }

    public string RepairPlanSummary { get => _repairPlanSummary; private set { _repairPlanSummary = value; Notify(); } }
    public string RepairConsoleOutput { get => _repairConsoleOutput; private set { _repairConsoleOutput = value; Notify(); } }

    public ObservableCollection<TrustMatrixRow> TrustMatrixRows { get; } = [];
    public ObservableCollection<RouteCapabilityCard> RouteCapabilityCards { get; } = [];
    public ObservableCollection<RecentRouteEventItem> RecentRouteEvents { get; } = [];

    public string CurrentRouteGroupEyebrow => Selected is {} pg
        ? Localization.GroupName(pg.Group).ToUpperInvariant()
        : Localization.GroupName("COMMAND CENTER").ToUpperInvariant();
    public string CurrentRouteCapabilityCount => FeatureContractRegistry.For(Title).Subfeatures.Count.ToString(CultureInfo.InvariantCulture);
    public string CurrentRouteProviderDisplay => Expert
        ? (string.IsNullOrWhiteSpace(CurrentRouteActionMeta.ProviderId) ? CurrentRouteActionMeta.Provider : CurrentRouteActionMeta.ProviderId)
        : HumanizeProviderName(string.IsNullOrWhiteSpace(CurrentRouteActionMeta.Provider) ? CurrentRouteActionMeta.ProviderId : CurrentRouteActionMeta.Provider);
    private static string HumanizeProviderName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Native Windows Provider";
        var primary = raw.Split(['+', '|', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0];
        if (!primary.Contains('-') && !primary.Contains('_') && primary.Contains(' ')) return primary;
        var words = primary.Replace('-', ' ').Replace('_', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Select(w => char.ToUpperInvariant(w[0]) + (w.Length > 1 ? w[1..] : "")));
    }
    public string CurrentRoutePrimaryActionIdDisplay => Expert
        ? (CurrentRouteActionMeta.PrimaryActionId ?? "diagnostic-only")
        : PrimaryActionLabel;
    public string CurrentRouteRollbackDisplay => CurrentRouteActionMeta.SupportsRollback
        ? Localization["PrimaryRollback"]
        : (CurrentRouteActionMeta.SupportsVerification ? Localization["PrimaryVerify"] : Localization["MetaReadOnlyDiagnostic"]);

    // Prototype UX & Upgraded Route Commands
    public ICommand InvokeCapabilityCardCommand { get; private set; } = null!;
    public ICommand ToggleFavoriteRouteCommand { get; private set; } = null!;
    public ICommand ToggleMiniMonitorCommand { get; private set; } = null!;
    public ICommand ShowWorkspaceTabCommand { get; private set; } = null!;
    public ICommand ShowEvidenceTabCommand { get; private set; } = null!;
    public ICommand ShowHistoryTabCommand { get; private set; } = null!;
    public ICommand ShowHelpTabCommand { get; private set; } = null!;
    public ICommand ShowTechnicalTabCommand { get; private set; } = null!;
    public ICommand OpenSnapshotsCommand { get; private set; } = null!;
    public ICommand OpenSettingsCommand { get; private set; } = null!;
    public ICommand OpenQuickGameBoostCommand { get; private set; } = null!;
    public ICommand OpenQuickSafeTweaksCommand { get; private set; } = null!;
    public ICommand OpenQuickAiCommand { get; private set; } = null!;
    public ICommand OpenQuickBenchmarkCommand { get; private set; } = null!;
    public ICommand OpenQuickTestCenterCommand { get; private set; } = null!;
    public ICommand RefreshAdvancedTweaksCommand { get; private set; } = null!;
    public ICommand ApplySelectedAdvancedTweakCommand { get; private set; } = null!;
    public ICommand RefreshHardwareTunerCommand { get; private set; } = null!;
    public ICommand BrowseGpuPreferenceExeCommand { get; private set; } = null!;
    public ICommand ApplyGpuPreferenceCommand { get; private set; } = null!;
    public ICommand ApplyPcieAspmCommand { get; private set; } = null!;
    public ICommand ApplyUsbSuspendCommand { get; private set; } = null!;
    public ICommand SamplePerCorePdhCommand { get; private set; } = null!;
    public ICommand CompareFrameLabSessionsCommand { get; private set; } = null!;
    public ICommand RemoveLastFrameLabSessionCommand { get; private set; } = null!;
    public ICommand ScanVendorSuitesCommand { get; private set; } = null!;
    public ICommand ApplyVendorProfileCommand { get; private set; } = null!;
    public ICommand BackupDriverInventoryCommand { get; private set; } = null!;
    public ICommand OpenSelectedVendorPortalCommand { get; private set; } = null!;
    public ICommand PreviewSetServiceStartupModeCommand { get; private set; } = null!;
    public ICommand BackupServicesBaselineCommand { get; private set; } = null!;
    public ICommand CompareServicesDriftCommand { get; private set; } = null!;
    public ICommand BackupSelectedTaskXmlCommand { get; private set; } = null!;
    public ICommand RefreshTaskXmlBackupsCommand { get; private set; } = null!;
    public ICommand BackupAppMetadataCommand { get; private set; } = null!;
    public ICommand LoadStructuredUpdatesCommand { get; private set; } = null!;
    public ICommand BackupUpdateBaselineCommand { get; private set; } = null!;
    public ICommand PreviewActiveHoursCommand { get; private set; } = null!;
    public ICommand PreviewEnableOptionalFeatureCommand { get; private set; } = null!;
    public ICommand PreviewDisableOptionalFeatureCommand { get; private set; } = null!;
    public ICommand RunRepairDiagnosisCommand { get; private set; } = null!;
    public ICommand RunBrokerFlushDnsCommand { get; private set; } = null!;
    public ICommand RunBrokerAdapterRenewCommand { get; private set; } = null!;

    private void InitializePrototypeUxAndUpgradedRoutes()
    {
        var savedFavs = Runtime.Journal.GetSetting("favorite-routes", "");
        foreach (var name in savedFavs.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (AllNavigation.Any(n => string.Equals(n.Name, name, StringComparison.Ordinal)))
                _favoriteRouteNames.Add(name);
        RebuildFavoriteRoutes();

        ToggleFavoriteRouteCommand = new Command(() =>
        {
            if (!_favoriteRouteNames.Remove(Title)) _favoriteRouteNames.Add(Title);
            Runtime.Journal.SetSetting("favorite-routes", string.Join('|', _favoriteRouteNames.OrderBy(x => x, StringComparer.Ordinal)));
            RebuildFavoriteRoutes();
            Notify(nameof(IsCurrentRouteFavorite));
            Notify(nameof(FavoriteGlyph));
            Status = IsCurrentRouteFavorite ? $"Added '{Title}' to Favorites." : $"Removed '{Title}' from Favorites.";
        });

        InvokeCapabilityCardCommand = new ParameterCommand<RouteCapabilityCard>(InvokeCapabilityCard, _ => !Busy);

        ToggleMiniMonitorCommand = new Command(() => IsMiniMonitorVisible = !IsMiniMonitorVisible);
        ShowWorkspaceTabCommand = new Command(() => ActiveRouteTab = "Workspace");
        ShowEvidenceTabCommand = new Command(() => ActiveRouteTab = "Evidence");
        ShowHistoryTabCommand = new Command(() => ActiveRouteTab = "History");
        ShowHelpTabCommand = new Command(() => ActiveRouteTab = "Help");
        ShowTechnicalTabCommand = new Command(() => ActiveRouteTab = "Technical", () => Expert);

        OpenSnapshotsCommand = new Command(() => Navigate("Backup Snapshot Center"), () => !Busy);
        OpenSettingsCommand = new Command(() => Navigate("Settings"), () => !Busy);
        OpenQuickGameBoostCommand = new Command(() => Navigate("Game Boost Engine"), () => !Busy);
        OpenQuickSafeTweaksCommand = new Command(() => Navigate("Safe Tweak Library"), () => !Busy);
        OpenQuickAiCommand = new Command(() => Navigate("AI Assistant"), () => !Busy);
        OpenQuickBenchmarkCommand = new Command(() => Navigate("Benchmark Center"), () => !Busy);
        OpenQuickTestCenterCommand = new Command(() => Navigate("Test Center"), () => !Busy);

        RefreshAdvancedTweaksCommand = new Command(() => Run(async token =>
        {
            var rows = await SystemManagementProviders.AnalyzeAdvancedTweaksAsync(Runtime, token);
            AdvancedTweaks.Clear();
            foreach (var r in rows) AdvancedTweaks.Add(r);
            ApplyAdvancedTweakFilter();
            SelectedAdvancedTweak = FilteredAdvancedTweaks.FirstOrDefault();
            Status = $"Analyzed {rows.Count} registered tweak(s) with live compatibility checks.";
        }), () => !Busy && IsAdvancedTweaks);

        ApplySelectedAdvancedTweakCommand = new Command(() => Run(async token =>
        {
            if (SelectedAdvancedTweak is not {} row) return;
            if (row.RequiresElevation)
                throw new HbxException("HBX-ELEV-REQ: This tweak requires Administrator elevation via Elevated Worker.");
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest(row.ActionId, "", UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: {row.ActionId} (tx {res.TransactionId[..8]}).";
            await SystemManagementProviders.AnalyzeAdvancedTweaksAsync(Runtime, token).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully) System.Windows.Application.Current?.Dispatcher.Invoke(() =>
                {
                    AdvancedTweaks.Clear();
                    foreach (var item in t.Result) AdvancedTweaks.Add(item);
                    ApplyAdvancedTweakFilter();
                });
            }, token);
        }), () => !Busy && IsAdvancedTweaks && SelectedAdvancedTweak is not null);

        RefreshHardwareTunerCommand = new Command(() => Run(async token =>
        {
            var prefs = UserGpuPreferenceAction.ListCurrentPreferences();
            GpuPreferences.Clear();
            foreach (var p in prefs) GpuPreferences.Add(p);
            var sens = await new HardwareSensorProvider().SampleAsync(token);
            _lastRawHardwareSensors = sens.Data?.Sensors?.Where(x => x.Value.HasValue).ToArray() ?? [];
            ApplyHardwareSensorFilter();
            Status = $"Hardware Tuner refreshed: {prefs.Count} GPU preference(s), {HardwareSensors.Count} live sensor(s).";
        }), () => !Busy && IsHardwareTuner);

        BrowseGpuPreferenceExeCommand = new Command(() =>
        {
            var dialog = new OpenFileDialog { Title = "Select local executable for GPU preference", Filter = "Executable (*.exe)|*.exe", CheckFileExists = true };
            if (dialog.ShowDialog() == true) SelectedGpuPreferenceExe = dialog.FileName;
        }, () => !Busy && IsHardwareTuner);

        ApplyGpuPreferenceCommand = new Command(() => Run(async token =>
        {
            var target = $"{SelectedGpuPreferenceExe.Trim()}|{SelectedGpuPreferenceMode}";
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("graphics.gpu_preference.set", target, UserConsented: true), token);
            RefreshHistory();
            GpuPreferences.Clear();
            foreach (var p in UserGpuPreferenceAction.ListCurrentPreferences()) GpuPreferences.Add(p);
            Status = $"{res.Status}: GPU preference set to {SelectedGpuPreferenceMode} (tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsHardwareTuner && File.Exists(SelectedGpuPreferenceExe));

        ApplyPcieAspmCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("power.pcie_aspm.set", SelectedPcieAspmMode, UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: PCIe ASPM policy applied (value {SelectedPcieAspmMode}, tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsHardwareTuner);

        ApplyUsbSuspendCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("power.usb_suspend.set", SelectedUsbSuspendMode, UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: USB Selective Suspend applied (value {SelectedUsbSuspendMode}, tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsHardwareTuner);

        SamplePerCorePdhCommand = new Command(() => Run(async token =>
        {
            var snap = await CpuTurboTelemetryProvider.SamplePerCoreAsync(token);
            PerCoreTurboRows.Clear();
            foreach (var row in snap.Cores) PerCoreTurboRows.Add(row);
            CpuThrottleIndicator = snap.ThrottleIndicator;
            Status = snap.Note;
        }), () => !Busy && IsCpuTurboDiagnostics);

        CompareFrameLabSessionsCommand = new Command(() =>
        {
            if (BaselineFrameLabSession is not {} b || SelectedFrameLabSession is not {} c || b.SessionId == c.SessionId) return;
            var fact = FrameLabSessionStore.Compare(b, c);
            var report = new DiagnosticReport("FrameLab Session Comparison", DateTimeOffset.UtcNow, [fact], []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = fact.Value;
        }, () => !Busy && BaselineFrameLabSession is not null && SelectedFrameLabSession is not null && BaselineFrameLabSession.SessionId != SelectedFrameLabSession.SessionId);

        RemoveLastFrameLabSessionCommand = new Command(() =>
        {
            var removed = FrameLabSessionStore.RemoveLastSession(Runtime.Documents);
            RefreshFrameLabSessions();
            Status = removed is null ? "No FrameLab session to remove." : $"Removed session '{removed.SessionId}'.";
        }, () => !Busy && FrameLabSessions.Count > 0);

        ScanVendorSuitesCommand = new Command(() => Run(async token =>
        {
            var rows = await VendorSoftwareDetection.ScanVendorRowsAsync(token);
            VendorSuites.Clear();
            foreach (var r in rows) VendorSuites.Add(r);
            SelectedVendorSuite = VendorSuites.FirstOrDefault();
            Status = $"Scanned {rows.Count} hardware vendor ecosystems ({rows.Count(r => r.Status == "Active")} active).";
        }), () => !Busy && IsHardwareVendorCenter);

        ApplyVendorProfileCommand = new Command(() => Run(async token =>
        {
            var vendor = SelectedVendorSuite?.Vendor;
            if (string.IsNullOrWhiteSpace(vendor))
            {
                Status = "Scan vendor ecosystems and select a vendor before applying a local profile intent.";
                return;
            }
            await ApplyWorkflowActionHelper("gpu.vendor.profile.apply", $"{vendor}|Balanced", token);
        }), () => !Busy && IsHardwareVendorCenter && SelectedVendorSuite is not null);

        BackupDriverInventoryCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("hardware.driver_inventory.backup", "Driver Baseline", UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: Driver inventory snapshot saved (tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsHardwareVendorCenter);

        OpenSelectedVendorPortalCommand = new Command(() =>
        {
            if (SelectedVendorSuite is not {} v || string.IsNullOrWhiteSpace(v.OfficialPortalUrl)) return;
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(v.OfficialPortalUrl) { UseShellExecute = true });
                Status = $"Opened official {v.Vendor} driver portal.";
            }
            catch (Exception ex) { Status = ReportExport.Redact(ex.Message); }
        }, () => !Busy && IsHardwareVendorCenter && SelectedVendorSuite is not null);

        PreviewSetServiceStartupModeCommand = new Command(() =>
        {
            if (SelectedService is not {} s) return;
            if (s.Protected) { Status = $"Protected service '{s.Name}' is blocked by Safety Guard."; return; }
            PrimaryPreviewSummary = $"PREVIEW [ELEVATED-ONLY]: windows.service.set_startup · Target={s.Name}|{SelectedServiceStartupMode} · Before={s.StartMode} -> Desired={SelectedServiceStartupMode}";
            RouteWorkflowStatus = $"PreviewVerified=True | ElevationBoundaryOnly=True | windows.service.set_startup";
            Status = PrimaryPreviewSummary;
        }, () => !Busy && IsWindowsServices && SelectedService is not null);

        BackupServicesBaselineCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("windows.services.snapshot.backup", "Services Baseline", UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: Windows Services baseline saved (tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsWindowsServices);

        CompareServicesDriftCommand = new Command(() => Run(async token =>
        {
            var svcs = await Task.Run(() => SystemManagementProviders.ListServicesDetailed(token), token);
            var report = ServiceStateSnapshotAction.CompareLatestSnapshot(Runtime.Journal.Root, svcs);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = report.Facts.FirstOrDefault()?.Value ?? "Service baseline comparison finished.";
        }), () => !Busy && IsWindowsServices);

        BackupSelectedTaskXmlCommand = new Command(() => Run(async token =>
        {
            var target = SelectedTask is {} t && !t.Protected ? t.Path : "auto";
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("windows.task.backup_xml", target, UserConsented: true), token);
            RefreshTaskXmlBackups();
            RefreshHistory();
            Status = $"{res.Status}: Task XML backup archived (tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsScheduledTasks);

        RefreshTaskXmlBackupsCommand = new Command(RefreshTaskXmlBackups, () => !Busy && IsScheduledTasks);

        BackupAppMetadataCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("debloat.appx.backup_manifest", "App Inventory Baseline", UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: App & AppX recovery metadata snapshot saved (tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsDebloat);

        LoadStructuredUpdatesCommand = new Command(() => Run(async token =>
        {
            var rows = await WindowsOperations.ReadStructuredUpdateInventoryAsync(token);
            WindowsUpdates.Clear();
            foreach (var r in rows) WindowsUpdates.Add(r);
            ApplyUpdateFilter();
            Status = $"Loaded {rows.Count} structured Windows Update / QFE record(s).";
        }), () => !Busy && IsWindowsUpdate);

        BackupUpdateBaselineCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("windows.update.diagnostics_snapshot", "Windows Update Baseline", UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: Windows Update baseline snapshot saved (tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsWindowsUpdate);

        PreviewActiveHoursCommand = new Command(() =>
        {
            try
            {
                var (s, e) = WindowsUpdateActiveHoursAction.ParseTarget($"{ActiveHoursStart}|{ActiveHoursEnd}");
                PrimaryPreviewSummary = $"PREVIEW [ELEVATED-ONLY]: windows.update.active_hours.set · Active Hours {s:00}:00–{e:00}:00 (security updates stay active).";
                RouteWorkflowStatus = "PreviewVerified=True | ElevationBoundaryOnly=True | windows.update.active_hours.set";
                Status = PrimaryPreviewSummary;
            }
            catch (HbxException ex) { Status = ex.Message; }
        }, () => !Busy && IsWindowsUpdate);

        PreviewEnableOptionalFeatureCommand = new Command(() =>
        {
            PrimaryPreviewSummary = $"PREVIEW [ELEVATED-ONLY]: windows.optional_feature.enable · Feature={SelectedOptionalFeature} (allowlisted via AllowlistedCommandBroker DISM /NoRestart; exit 3010 = restart required).";
            RouteWorkflowStatus = "PreviewVerified=True | ElevationBoundaryOnly=True | windows.optional_feature.enable";
            Status = PrimaryPreviewSummary;
        }, () => !Busy && IsWindowsUpdate);

        PreviewDisableOptionalFeatureCommand = new Command(() =>
        {
            PrimaryPreviewSummary = $"PREVIEW [ELEVATED-ONLY]: windows.optional_feature.disable · Feature={SelectedOptionalFeature} (allowlisted via AllowlistedCommandBroker DISM /NoRestart; reversible).";
            RouteWorkflowStatus = "PreviewVerified=True | ElevationBoundaryOnly=True | windows.optional_feature.disable";
            Status = PrimaryPreviewSummary;
        }, () => !Busy && IsWindowsUpdate);

        RunRepairDiagnosisCommand = new Command(() => Run(async token =>
        {
            var plan = await SystemManagementProviders.RunRepairDiagnosticPlanAsync(token);
            RepairPlanSummary = plan.Summary;
            RepairConsoleOutput = plan.ConsoleOutput + "\n\nRecommended Steps:\n" + string.Join("\n", plan.RecommendedSteps);
            Runtime.Journal.SaveReport(plan.Report);
            Show(plan.Report);
            Status = plan.Summary;
        }), () => !Busy && IsRepair);

        RunBrokerFlushDnsCommand = new Command(() => Run(async token =>
        {
            var res = await AllowlistedCommandBroker.ExecuteAsync("script.network.flush_dns", Runtime.Journal.Root, token, userConsented: true);
            RepairConsoleOutput = $"[{res.OperationId}] exit={res.ExitCode} sha256={res.ExecutableSha256[..16]}…\n{res.ParsedSummary}\n{res.StdoutExcerpt}";
            Status = res.ParsedSummary;
        }), () => !Busy && IsRepair);

        RunBrokerAdapterRenewCommand = new Command(() => Run(async token =>
        {
            var res = await AllowlistedCommandBroker.ExecuteAsync("script.network.adapter_renew", Runtime.Journal.Root, token, userConsented: true);
            RepairConsoleOutput = $"[{res.OperationId}] exit={res.ExitCode} sha256={res.ExecutableSha256[..16]}…\n{res.ParsedSummary}\n{res.StdoutExcerpt}";
            Status = res.ParsedSummary;
        }), () => !Busy && IsRepair);
    }

    private void LoadPrototypeUxPage()
    {
        _activeRouteTab = "Workspace";
        if (IsFrameTime) RefreshFrameLabSessions();
        if (IsScheduledTasks) RefreshTaskXmlBackups();
        if (IsDebloat) ApplyDebloatFilter();
        if (IsTrustCenter && TrustMatrixRows.Count == 0)
        {
            try
            {
                foreach (var row in SystemManagementProviders.BuildTrustMatrixRows(Runtime, CancellationToken.None))
                    TrustMatrixRows.Add(row);
            }
            catch { }
        }
        if (IsDashboard) UpdateSystemDriveSnapshot();
        RefreshPrototypeRouteCards();
        foreach (var n in new[]
        {
            nameof(IsCurrentRouteFavorite), nameof(FavoriteGlyph), nameof(HasFavoriteRoutes),
            nameof(ActiveRouteTab), nameof(IsWorkspaceTab), nameof(IsEvidenceTab), nameof(IsHistoryTab),
            nameof(IsHelpTab), nameof(IsTechnicalTab), nameof(RouteTechnicalSummary), nameof(RouteEvidenceSummary),
            nameof(IsAdvancedTweaks), nameof(IsHardwareTuner), nameof(SelectedAppImpactPreview),
            nameof(CurrentRouteGroupEyebrow), nameof(CurrentRouteCapabilityCount), nameof(CurrentRouteProviderDisplay),
            nameof(CurrentRoutePrimaryActionIdDisplay), nameof(CurrentRouteRollbackDisplay)
        }) Notify(n);
    }

    private void InvokeCapabilityCard(RouteCapabilityCard? card)
    {
        if (card is null || Busy) return;
        if (!string.IsNullOrWhiteSpace(card.CommandName) &&
            card.CommandName is not ("AboutCommand" or "HelpCommand"))
        {
            var prop = GetType().GetProperty(card.CommandName);
            if (prop?.GetValue(this) is ICommand cmd && cmd.CanExecute(null))
            {
                cmd.Execute(null);
                Status = $"{card.Title} — {card.Provider}";
                return;
            }
        }
        ActiveRouteTab = "Workspace";
        if (PreviewPrimaryActionCommand?.CanExecute(null) == true)
        {
            PreviewPrimaryActionCommand.Execute(null);
            Status = $"{card.Title} — {Localization["PrimaryPreview"]}";
        }
        else if (ScanCommand.CanExecute(null))
        {
            ScanCommand.Execute(null);
            Status = $"{card.Title} — {Localization["ScanRefresh"]}";
        }
        else
        {
            Status = $"{card.Title} ({card.BadgeText}) — {card.Provider}";
        }
    }

    private void RefreshPrototypeRouteCards()
    {
        RouteCapabilityCards.Clear();
        var contract = FeatureContractRegistry.For(Title);
        var icon = Selected?.Icon ?? "✦";
        foreach (var s in contract.Subfeatures)
        {
            var localized = Localization.FeatureChip(s.Name);
            var badgeText = FormatHonestBadge(s.HonestStatus);
            var isReversible = s.HonestStatus is HonestFeatureStatus.REVERSIBLE_WORKFLOW or HonestFeatureStatus.COMPLETE_WORKFLOW
                               || !string.IsNullOrWhiteSpace(s.ActionId);
            var hint = isReversible
                ? $"{Localization["PrimaryPreview"]} · {Localization["PrimaryVerify"]} · {Localization["PrimaryRollback"]}"
                : $"{Localization["ScanRefresh"].TrimEnd(' ', '→')} · {Localization["ExportEvidence"]}";
            RouteCapabilityCards.Add(new RouteCapabilityCard(
                s.Id, localized, s.Name, badgeText, hint, s.Provider, s.Command, s.ActionId, s.Recovery, isReversible, icon));
        }

        RecentRouteEvents.Clear();
        foreach (var c in Runtime.Journal.History(4))
        {
            RecentRouteEvents.Add(new RecentRouteEventItem(
                FormatFriendlyActionName(c.ActionId),
                string.IsNullOrWhiteSpace(c.Target) ? c.Status : $"{c.Status} · {c.Target}",
                c.StartedAt.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture),
                c.NeedsRecovery ? "!" : "✓"));
        }
        foreach (var n in NotificationHistory.Take(Math.Max(0, 4 - RecentRouteEvents.Count)))
        {
            RecentRouteEvents.Add(new RecentRouteEventItem(
                n.Code,
                string.IsNullOrWhiteSpace(n.Detail) ? n.Delivery : n.Detail,
                n.CreatedAt.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture),
                "◉"));
        }
        if (RecentRouteEvents.Count == 0)
        {
            RecentRouteEvents.Add(new RecentRouteEventItem(SafetyStatus, SafetyDetail, "LIVE", "✓"));
            RecentRouteEvents.Add(new RecentRouteEventItem(CurrentRouteActionMeta.Workspace, Localization["ProtoClickToPreview"], "READY", "↗"));
        }
    }

    private void RebuildFavoriteRoutes()
    {
        FavoriteRoutes.Clear();
        foreach (var name in _favoriteRouteNames.OrderBy(x => x, StringComparer.Ordinal))
            if (AllNavigation.FirstOrDefault(n => string.Equals(n.Name, name, StringComparison.Ordinal)) is {} nav)
                FavoriteRoutes.Add(nav);
        Notify(nameof(HasFavoriteRoutes));
    }

    private void RefreshRouteJournalHistory()
    {
        RouteJournalHistory.Clear();
        var center = SurfaceTitle;
        var q = _routeHistorySearch.Trim();
        bool Matches(Change c) => q.Length == 0 ||
            (c.ActionId + " " + FormatFriendlyActionName(c.ActionId) + " " + c.Status + " " + c.Target + " " + c.Message)
            .Contains(q, StringComparison.OrdinalIgnoreCase);

        foreach (var c in Runtime.Journal.History(100)
                     .Where(c => (c.ActionId.Contains(FeatureRouteCatalog.Slug(Title).Replace('-', '.'), StringComparison.OrdinalIgnoreCase)
                                  || c.ActionId.StartsWith(center.ToLowerInvariant() + ".", StringComparison.OrdinalIgnoreCase))
                                 && Matches(c))
                     .Take(30))
            RouteJournalHistory.Add(c);
        if (RouteJournalHistory.Count == 0 && q.Length == 0)
            foreach (var c in Runtime.Journal.History(15))
                RouteJournalHistory.Add(c);
        else if (RouteJournalHistory.Count == 0)
            foreach (var c in Runtime.Journal.History(100).Where(Matches).Take(30))
                RouteJournalHistory.Add(c);
    }

    private void ApplyAdvancedTweakFilter()
    {
        FilteredAdvancedTweaks.Clear();
        var q = _advancedTweakSearch.Trim();
        foreach (var row in AdvancedTweaks.Where(r => q.Length == 0 ||
            r.ActionId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            r.Category.Contains(q, StringComparison.OrdinalIgnoreCase)))
            FilteredAdvancedTweaks.Add(row);
    }

    private void RefreshFrameLabSessions()
    {
        FrameLabSessions.Clear();
        foreach (var s in FrameLabSessionStore.ListSessions(Runtime.Documents))
            FrameLabSessions.Add(s);
        SelectedFrameLabSession = FrameLabSessions.FirstOrDefault();
        BaselineFrameLabSession = FrameLabSessions.Skip(1).FirstOrDefault() ?? SelectedFrameLabSession;
        NotifyFrameLabDisplays();
    }

    private void NotifyFrameLabDisplays()
    {
        foreach (var n in new[]
        {
            nameof(FrameLabAvgFpsDisplay), nameof(FrameLabFrameTimeDisplay), nameof(FrameLabOnePctLowDisplay),
            nameof(FrameLabPointOnePctLowDisplay), nameof(FrameLabStutterDisplay), nameof(FrameLabEngineDisplay)
        }) Notify(n);
    }

    private void RefreshTaskXmlBackups()
    {
        SavedTaskXmlBackups.Clear();
        foreach (var b in ScheduledTaskXmlBackupAction.ListSavedBackups(Runtime.Journal.Root))
            SavedTaskXmlBackups.Add(b);
        SelectedTaskXmlBackup = SavedTaskXmlBackups.FirstOrDefault();
    }

    private void ApplyDebloatFilter()
    {
        FilteredClassifiedApps.Clear();
        var q = _debloatSearch.Trim();
        foreach (var app in ClassifiedApps)
        {
            if (q.Length > 0 && !app.Name.Contains(q, StringComparison.OrdinalIgnoreCase) && !app.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;
            var match = _debloatCategoryFilter switch
            {
                "Optional" => !app.EssentialProtected && !app.Excluded,
                "Essential" => app.EssentialProtected,
                "Excluded" => app.Excluded,
                "Store/AppX" => app.Scope.Contains("MSIX", StringComparison.OrdinalIgnoreCase) || app.Scope.Contains("AppX", StringComparison.OrdinalIgnoreCase),
                "Win32" => !app.Scope.Contains("MSIX", StringComparison.OrdinalIgnoreCase) && !app.Scope.Contains("AppX", StringComparison.OrdinalIgnoreCase),
                _ => true
            };
            if (match) FilteredClassifiedApps.Add(app);
        }
    }

    private void ApplyUpdateFilter()
    {
        FilteredWindowsUpdates.Clear();
        foreach (var row in WindowsUpdates)
        {
            if (_updateChannelFilter == "All" || string.Equals(row.Channel, _updateChannelFilter, StringComparison.OrdinalIgnoreCase))
                FilteredWindowsUpdates.Add(row);
        }
    }
}
