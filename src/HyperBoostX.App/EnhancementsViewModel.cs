using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using HyperBoostX.Core;
using HyperBoostX.Windows;

namespace HyperBoostX.App;

public sealed partial class ShellViewModel
{
    private bool _isCommandPaletteOpen;
    private string _commandPaletteQuery = "";
    private Navigation? _selectedPaletteRoute;
    private PerformanceProfileSpec? _selectedProfile;
    private SafeProcessOption? _selectedSafeProcess;
    private string _selectedPriorityClass = "Normal";
    private DiscoveredGame? _selectedDiscoveredGame;
    private DiagnosticReport? _compareBaselineReport;
    private DiagnosticReport? _compareCurrentReport;
    private string _newDebloatExclusion = "";
    private string? _selectedDebloatExclusion;
    private string _reportSearch = "";
    private string _errorCodeInput = "";
    private string _gameSearch = "";
    private string _renameGameName = "";
    private string _selectedAffinityPreset = "All Cores";
    private StartupFolderItem? _selectedStartupFolderItem;
    private string _newSnapshotName = "Baseline Snapshot";
    private ConfigSnapshot? _selectedSnapshot;
    private bool _autoGamingModeEnabled;

    public bool IsProfilesPanel => Title is "One Click Boost" or "Performance Profiles";
    public bool IsProcesses => SurfaceTitle == "Processes";
    public bool IsBeforeAfterReport => Title == "Before / After Report";
    public bool IsDebloat => Title == "Debloat Center";
    public bool IsRepair => SurfaceTitle == "Repair";
    public bool IsSnapshotCenter => Title == "Backup Snapshot Center";
    public bool IsEmergencyRecovery => Title == "Emergency Recovery";
    public bool IsAutoGamingMode => Title == "Auto Gaming Mode";
    public bool IsCreatorRoute => SurfaceTitle == "Creator";
    public bool IsWindowsServices => Title == "Windows Services";
    public bool IsScheduledTasks => Title == "Scheduled Tasks";
    public bool IsTrustCenter => Title == "Trust Center";
    public bool IsGpuRoute => SurfaceTitle == "GPU";
    public bool IsWindowsOptimization => Title == "Windows Optimization";
    public bool IsWindowsUpdate => Title == "Windows Update";
    public bool IsAudioDjRoute => Title == "Audio & DJ Performance";
    public bool IsCpuTurboDiagnostics => Title == "CPU Turbo Diagnostics";
    public ObservableCollection<AudioEndpointInfo> AudioEndpoints { get; } = [];

    public sealed record GpuAdapterOption(string Name, string Vendor, string Driver, string Status, string TelemetrySummary)
    {
        public override string ToString() => $"{Name} ({Vendor} · {Status})";
    }

    public ObservableCollection<GpuAdapterOption> DetectedGpuAdapters { get; } = [];
    private GpuAdapterOption? _selectedGpuAdapter;
    public GpuAdapterOption? SelectedGpuAdapter
    {
        get => _selectedGpuAdapter;
        set { _selectedGpuAdapter = value; Notify(); Notify(nameof(SelectedGpuAdapterDetail)); }
    }
    public string SelectedGpuAdapterDetail => SelectedGpuAdapter is {} a
        ? $"Adapter: {a.Name} · Vendor: {a.Vendor} · Driver: {a.Driver} · Status: {a.Status}\n{a.TelemetrySummary}"
        : "Refresh adapters to inspect GPU identity and adapter-bound sensor availability.";

    private string _processSearch = "";
    public ObservableCollection<SafeProcessOption> FilteredSafeProcesses { get; } = [];
    public string ProcessSearch
    {
        get => _processSearch;
        set { _processSearch = value ?? ""; Notify(); ApplyProcessFilter(); }
    }
    public string SelectedProcessDetail => SelectedSafeProcess is {} p
        ? $"{p.Name} (PID {p.Pid}) · Session {p.SessionId} · Priority {p.Priority} · Working set {p.MemoryMiB:F1} MiB\nPath: {(string.IsNullOrWhiteSpace(p.Executable) ? "Unavailable" : p.Executable)}"
        : "Select a non-protected current-session process to inspect or review safe priority/affinity changes.";

    private IReadOnlyList<ServiceEntryInfo> _allServices = [];
    private string _serviceSearch = "";
    private string _serviceStateFilter = "All";
    private ServiceEntryInfo? _selectedService;
    public ObservableCollection<ServiceEntryInfo> FilteredServices { get; } = [];
    public string[] ServiceStateFilters { get; } = ["All", "Running", "Stopped", "Auto"];
    public string ServiceSearch { get => _serviceSearch; set { _serviceSearch = value ?? ""; Notify(); ApplyServiceFilter(); } }
    public string ServiceStateFilter { get => _serviceStateFilter; set { _serviceStateFilter = value ?? "All"; Notify(); ApplyServiceFilter(); } }
    public ServiceEntryInfo? SelectedService { get => _selectedService; set { _selectedService = value; Notify(); Notify(nameof(SelectedServiceDetail)); CommandManager.InvalidateRequerySuggested(); } }
    public string SelectedServiceDetail => SelectedService is {} s
        ? $"{s.DisplayName} ({s.Name}) · {s.State} · {s.StartMode} · {(s.Protected ? "Protected system/security service" : "Standard service")}\nDepends on: {s.Dependencies}\nDepended on by: {s.DependentServices}\n{s.Description}"
        : "Select a service to inspect dependencies and safety status.";

    private IReadOnlyList<ScheduledTaskInfo> _allTasks = [];
    private string _taskSearch = "";
    private string _taskStateFilter = "All";
    private ScheduledTaskInfo? _selectedTask;
    public ObservableCollection<ScheduledTaskInfo> FilteredTasks { get; } = [];
    public string[] TaskStateFilters { get; } = ["All", "Ready", "Running", "Disabled"];
    public string TaskSearch { get => _taskSearch; set { _taskSearch = value ?? ""; Notify(); ApplyTaskFilter(); } }
    public string TaskStateFilter { get => _taskStateFilter; set { _taskStateFilter = value ?? "All"; Notify(); ApplyTaskFilter(); } }
    public ScheduledTaskInfo? SelectedTask { get => _selectedTask; set { _selectedTask = value; Notify(); Notify(nameof(SelectedTaskDetail)); if (value is not null && !value.Protected) { SelectedTaskXmlPreview = SystemManagementProviders.ReadTaskXmlPreview(value.Path); } else { SelectedTaskXmlPreview = value is null ? "" : "<!-- Protected task XML preview suppressed -->"; } CommandManager.InvalidateRequerySuggested(); } }
    public string SelectedTaskDetail => SelectedTask is {} t
        ? $"{t.Path}\nState: {t.State} (Enabled: {t.Enabled}) · Author: {t.Author}\nLast run: {t.LastRun} ({t.LastResult}) · Next run: {t.NextRun}\nTriggers: {(string.IsNullOrWhiteSpace(t.TriggerSummary) ? "Unavailable" : t.TriggerSummary)}\nActions: {t.ActionSummary}"
        : "Select a scheduled task to inspect triggers, author, and last/next run.";

    public ObservableCollection<InstalledAppRow> ClassifiedApps { get; } = [];
    private InstalledAppRow? _selectedClassifiedApp;
    public InstalledAppRow? SelectedClassifiedApp { get => _selectedClassifiedApp; set { _selectedClassifiedApp = value; Notify(); Notify(nameof(SelectedAppImpactPreview)); CommandManager.InvalidateRequerySuggested(); } }

    public IReadOnlyList<string> AllowedAffinityPresets => ProcessAffinityAction.AllowedPresets;
    public string SelectedAffinityPreset { get => _selectedAffinityPreset; set { _selectedAffinityPreset = ProcessAffinityAction.AllowedPresets.Contains(value, StringComparer.Ordinal) ? value : "All Cores"; Notify(); } }
    public ObservableCollection<StartupFolderItem> StartupFolderItems { get; } = [];
    public StartupFolderItem? SelectedStartupFolderItem { get => _selectedStartupFolderItem; set { _selectedStartupFolderItem = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }
    public ObservableCollection<ConfigSnapshot> Snapshots { get; } = [];
    public ConfigSnapshot? SelectedSnapshot { get => _selectedSnapshot; set { _selectedSnapshot = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }
    public string NewSnapshotName { get => _newSnapshotName; set { _newSnapshotName = value ?? ""; Notify(); CommandManager.InvalidateRequerySuggested(); } }
    public bool AutoGamingModeEnabled
    {
        get => _autoGamingModeEnabled;
        set
        {
            if (_autoGamingModeEnabled == value) return;
            _autoGamingModeEnabled = value;
            Runtime.Journal.SetSetting("auto-gaming-mode", value.ToString());
            Notify();
            Status = value
                ? "Auto Gaming Mode opt-in enabled. HyperBoostX will monitor registered direct game executables while open."
                : "Auto Gaming Mode disabled.";
        }
    }

    public string ReportSearch
    {
        get => _reportSearch;
        set { _reportSearch = value ?? ""; Notify(); RefreshFilteredReports(); }
    }
    public string ErrorCodeInput
    {
        get => _errorCodeInput;
        set { _errorCodeInput = value ?? ""; Notify(); CommandManager.InvalidateRequerySuggested(); }
    }
    public string GameSearch
    {
        get => _gameSearch;
        set { _gameSearch = value ?? ""; Notify(); RefreshFilteredGames(); }
    }
    public string RenameGameName
    {
        get => _renameGameName;
        set { _renameGameName = value ?? ""; Notify(); CommandManager.InvalidateRequerySuggested(); }
    }

    public bool IsCommandPaletteOpen
    {
        get => _isCommandPaletteOpen;
        set
        {
            if (_isCommandPaletteOpen == value) return;
            _isCommandPaletteOpen = value;
            if (value) RefreshCommandPalette();
            Notify();
        }
    }
    public string CommandPaletteQuery
    {
        get => _commandPaletteQuery;
        set { _commandPaletteQuery = value ?? ""; Notify(); RefreshCommandPalette(); }
    }
    public ObservableCollection<Navigation> CommandPaletteResults { get; } = new(AllNavigation.Take(15));
    public bool HasNoCommandPaletteResults => CommandPaletteResults.Count == 0;
    public Navigation? SelectedPaletteRoute { get => _selectedPaletteRoute; set { _selectedPaletteRoute = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }

    public ObservableCollection<PerformanceProfileSpec> AvailableProfiles { get; } = [];
    public PerformanceProfileSpec? SelectedProfile
    {
        get => _selectedProfile;
        set { _selectedProfile = value; Notify(); Notify(nameof(SelectedProfileSummary)); CommandManager.InvalidateRequerySuggested(); }
    }
    public string SelectedProfileSummary => SelectedProfile is {} p
        ? $"{p.Description}\nActions: {string.Join(", ", p.ActionIds)}"
        : Localization["SelectChangeToReview"];

    public ObservableCollection<SafeProcessOption> SafeProcesses { get; } = [];
    public SafeProcessOption? SelectedSafeProcess { get => _selectedSafeProcess; set { _selectedSafeProcess = value; Notify(); Notify(nameof(SelectedProcessDetail)); CommandManager.InvalidateRequerySuggested(); } }
    public IReadOnlyList<string> AllowedPriorities => ProcessPriorityAction.AllowedPriorities;
    public string SelectedPriorityClass { get => _selectedPriorityClass; set { _selectedPriorityClass = ProcessPriorityAction.AllowedPriorities.Contains(value, StringComparer.Ordinal) ? value : "Normal"; Notify(); } }

    public ObservableCollection<DiscoveredGame> DiscoveredGames { get; } = [];
    public DiscoveredGame? SelectedDiscoveredGame { get => _selectedDiscoveredGame; set { _selectedDiscoveredGame = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }

    public DiagnosticReport? CompareBaselineReport { get => _compareBaselineReport; set { _compareBaselineReport = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }
    public DiagnosticReport? CompareCurrentReport { get => _compareCurrentReport; set { _compareCurrentReport = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }

    public ObservableCollection<string> DebloatExclusions { get; } = [];
    public string NewDebloatExclusion { get => _newDebloatExclusion; set { _newDebloatExclusion = value ?? ""; Notify(); CommandManager.InvalidateRequerySuggested(); } }
    public string? SelectedDebloatExclusion { get => _selectedDebloatExclusion; set { _selectedDebloatExclusion = value; Notify(); CommandManager.InvalidateRequerySuggested(); } }

    public ICommand OpenCommandPaletteCommand { get; private set; } = null!;
    public ICommand CloseCommandPaletteCommand { get; private set; } = null!;
    public ICommand ExecuteCommandPaletteSelectionCommand { get; private set; } = null!;
    public ICommand PreviewAndApplyProfileCommand { get; private set; } = null!;
    public ICommand DuplicateProfileCommand { get; private set; } = null!;
    public ICommand DeleteCustomProfileCommand { get; private set; } = null!;
    public ICommand ExportProfilesCommand { get; private set; } = null!;
    public ICommand ImportProfilesCommand { get; private set; } = null!;
    public ICommand RollbackSessionCommand { get; private set; } = null!;
    public ICommand RefreshSafeProcessesCommand { get; private set; } = null!;
    public ICommand DiscoverInstalledGamesCommand { get; private set; } = null!;
    public ICommand AddDiscoveredGameCommand { get; private set; } = null!;
    public ICommand BenchmarkDnsCommand { get; private set; } = null!;
    public ICommand MemoryBenchmarkCommand { get; private set; } = null!;
    public ICommand CompareReportsCommand { get; private set; } = null!;
    public ICommand AddDebloatExclusionCommand { get; private set; } = null!;
    public ICommand RemoveDebloatExclusionCommand { get; private set; } = null!;
    public ICommand PreviewRedactedReportCommand { get; private set; } = null!;
    public ICommand AnalyzeErrorCodeCommand { get; private set; } = null!;
    public ICommand RenameGameCommand { get; private set; } = null!;
    public ICommand CreateSnapshotCommand { get; private set; } = null!;
    public ICommand CompareSnapshotCommand { get; private set; } = null!;
    public ICommand DeleteSnapshotCommand { get; private set; } = null!;
    public ICommand RunEmergencyReconcileCommand { get; private set; } = null!;
    public ICommand ExportActionLogCommand { get; private set; } = null!;
    public ICommand ExportCreatorProfileCommand { get; private set; } = null!;
    public ICommand LoadServicesDetailedCommand { get; private set; } = null!;
    public ICommand LoadScheduledTasksDetailedCommand { get; private set; } = null!;
    public ICommand LoadClassifiedAppsCommand { get; private set; } = null!;
    public ICommand ExcludeSelectedAppCommand { get; private set; } = null!;
    public ICommand ScanSystemEventsCommand { get; private set; } = null!;
    public ICommand RunTrustAuditCommand { get; private set; } = null!;
    public ICommand ExportFrametimeTemplateCommand { get; private set; } = null!;
    public ICommand PreviewSelectedAppUninstallCommand { get; private set; } = null!;
    public ICommand ScanWindowsRestorePointsCommand { get; private set; } = null!;
    public ICommand ScanWindowsOptionalFeaturesCommand { get; private set; } = null!;
    public ICommand RefreshGpuAdaptersCommand { get; private set; } = null!;
    public ICommand ExportActivityHistoryCommand { get; private set; } = null!;
    public ICommand LoadUpdateHistoryCommand { get; private set; } = null!;
    public ICommand ScanPendingUpdatesCommand { get; private set; } = null!;
    public ICommand RunDismCheckHealthCommand { get; private set; } = null!;
    public ICommand RunDismScanHealthCommand { get; private set; } = null!;
    public ICommand RunDismRestoreHealthCommand { get; private set; } = null!;
    public ICommand RunSfcVerifyOnlyCommand { get; private set; } = null!;
    public ICommand RefreshAudioEndpointsCommand { get; private set; } = null!;
    public ICommand PreviewStartServiceCommand { get; private set; } = null!;
    public ICommand PreviewStopServiceCommand { get; private set; } = null!;
    public ICommand PreviewEnableTaskCommand { get; private set; } = null!;
    public ICommand PreviewDisableTaskCommand { get; private set; } = null!;
    public ICommand OpenWindowsAppsSettingsCommand { get; private set; } = null!;
    public ICommand ExportCpuTimelineCsvCommand { get; private set; } = null!;
    public ICommand SamplePdhTelemetryCommand { get; private set; } = null!;
    public ICommand StabilityCheckCommand { get; private set; } = null!;
    public ICommand SampleDwmFrameTimingCommand { get; private set; } = null!;
    public ICommand AnalyzeStorageFolderCommand { get; private set; } = null!;
    public ICommand ScanProcessTreeCommand { get; private set; } = null!;
    public ICommand TraceRouteCommand { get; private set; } = null!;
    public ICommand RunSfcScanNowCommand { get; private set; } = null!;
    public ICommand RunChkdskReadOnlyCommand { get; private set; } = null!;
    public ICommand FlushDnsCacheCommand { get; private set; } = null!;
    public ICommand ExportSelectedTaskXmlCommand { get; private set; } = null!;
    public ICommand CleanupOrphanTransactionsCommand { get; private set; } = null!;
    public ICommand QuarantineSelectedDuplicateCommand { get; private set; } = null!;
    public ICommand ApplyCpuBoostModeCommand { get; private set; } = null!;
    public ICommand CreateDashboardSnapshotCommand { get; private set; } = null!;
    public ICommand MarkNotificationUnreadCommand { get; private set; } = null!;
    public ICommand UndoLastSettingsChangeCommand { get; private set; } = null!;
    public ICommand RestoreSnapshotCommand { get; private set; } = null!;
    public ICommand RepairAppConfigCommand { get; private set; } = null!;
    public ICommand RestartWorkerHealthCommand { get; private set; } = null!;
    public ICommand TrimSelectedProcessWorkingSetCommand { get; private set; } = null!;
    public ICommand ResetMemoryGuardPolicyCommand { get; private set; } = null!;
    public ICommand RunTrustIntegrityRepairCommand { get; private set; } = null!;
    public ICommand RunScriptVerifyHashesCommand { get; private set; } = null!;
    public ICommand RunNetworkResetPreviewCommand { get; private set; } = null!;
    public ICommand ScanDebloatLeftoversCommand { get; private set; } = null!;
    public ICommand RestoreSelectedTaskXmlCommand { get; private set; } = null!;
    public ICommand PreviewRestartServiceCommand { get; private set; } = null!;
    public ICommand PreviewSetServiceManualCommand { get; private set; } = null!;
    public ICommand RunSelectedTaskNowCommand { get; private set; } = null!;
    public ICommand UndoLastGameLibraryChangeCommand { get; private set; } = null!;
    public ICommand UndoLastAutomationChangeCommand { get; private set; } = null!;
    public ICommand RemoveLastBenchmarkCommand { get; private set; } = null!;
    public ICommand RemoveLastResearchTrialCommand { get; private set; } = null!;
    public bool IsApplicationHealth => Title == "Application Health";

    private DuplicateFileGroup? _selectedDuplicateGroup;
    public DuplicateFileGroup? SelectedDuplicateGroup
    {
        get => _selectedDuplicateGroup;
        set { _selectedDuplicateGroup = value; Notify(); CommandManager.InvalidateRequerySuggested(); }
    }
    public string[] CpuBoostModes { get; } = ["0", "1", "2", "3", "4"];
    private string _selectedCpuBoostMode = "2";
    public string SelectedCpuBoostMode
    {
        get => _selectedCpuBoostMode;
        set { _selectedCpuBoostMode = CpuBoostModes.Contains(value, StringComparer.Ordinal) ? value : "2"; Notify(); }
    }

    private void InitializeEnhancements()
    {
        OpenCommandPaletteCommand = new Command(() => { CommandPaletteQuery = ""; IsCommandPaletteOpen = true; }, () => !Busy);
        CloseCommandPaletteCommand = new Command(() => IsCommandPaletteOpen = false);
        ExecuteCommandPaletteSelectionCommand = new Command(() =>
        {
            if (SelectedPaletteRoute is {} route)
            {
                IsCommandPaletteOpen = false;
                Selected = route;
            }
        }, () => !Busy && SelectedPaletteRoute is not null);

        PreviewAndApplyProfileCommand = new Command(() => Run(ApplySelectedProfileAsync), () => !Busy && IsProfilesPanel && SelectedProfile is not null);
        DuplicateProfileCommand = new Command(() => Run(_ =>
        {
            if (SelectedProfile is not {} profile) return Task.CompletedTask;
            var created = Runtime.Profiles.Duplicate(profile.Id, Runtime.Engine.Actions);
            RefreshProfilesList(created.Id);
            Status = $"Created custom profile '{created.Name}'.";
            return Task.CompletedTask;
        }), () => !Busy && IsProfilesPanel && SelectedProfile is not null);
        DeleteCustomProfileCommand = new Command(() => Run(_ =>
        {
            if (SelectedProfile is not { BuiltIn: false } profile) return Task.CompletedTask;
            if (!Confirm($"Delete custom profile '{profile.Name}'?", "Delete custom profile")) return Task.CompletedTask;
            Runtime.Profiles.RemoveCustom(profile.Id);
            RefreshProfilesList();
            Status = $"Deleted custom profile '{profile.Name}'.";
            return Task.CompletedTask;
        }), () => !Busy && IsProfilesPanel && SelectedProfile is { BuiltIn: false });
        ExportProfilesCommand = new Command(() => Run(_ =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "JSON|*.json", FileName = "HyperBoostX-profiles.json" };
            if (dialog.ShowDialog() != true) return Task.CompletedTask;
            File.WriteAllText(dialog.FileName, Runtime.Profiles.ExportCustomJson(SelectedProfile?.Id));
            Status = "Performance profile exported to " + dialog.FileName;
            return Task.CompletedTask;
        }), () => !Busy && IsProfilesPanel && SelectedProfile is not null);
        ImportProfilesCommand = new Command(() => Run(_ =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "HyperBoostX profiles|*.json", Title = "Import performance profiles" };
            if (dialog.ShowDialog() != true) return Task.CompletedTask;
            var count = Runtime.Profiles.ImportCustomJson(File.ReadAllText(dialog.FileName), Runtime.Engine.Actions);
            RefreshProfilesList();
            Status = $"Imported {count} validated custom profile(s).";
            return Task.CompletedTask;
        }), () => !Busy && IsProfilesPanel);
        RollbackSessionCommand = new Command(() => Run(RollbackSelectedSessionAsync), () => !Busy && IsRestore && SelectedChange is { Recoverable: true } && !string.IsNullOrWhiteSpace(SelectedChange.Session));
        RefreshSafeProcessesCommand = new Command(() => Run(async token =>
        {
            var items = await Task.Run(ProcessPriorityAction.ListSafeTargets, token);
            SafeProcesses.Clear();
            foreach (var item in items) SafeProcesses.Add(item);
            ApplyProcessFilter();
            Status = $"{SafeProcesses.Count} non-protected current-session process(es) listed. System/security/anti-cheat/cooling processes are excluded.";
        }), () => !Busy && IsProcesses);

        DiscoverInstalledGamesCommand = new Command(() => Run(async token =>
        {
            var (games, report) = await GameDiscovery.DiscoverAsync(token);
            DiscoveredGames.Clear();
            foreach (var g in games) DiscoveredGames.Add(g);
            SelectedDiscoveredGame = DiscoveredGames.FirstOrDefault();
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = $"Game discovery completed: {games.Count} installed title(s) found across Steam, Epic, GOG, Rockstar, and Xbox.";
        }), () => !Busy && IsGameLibrary);

        AddDiscoveredGameCommand = new Command(() => Run(_ =>
        {
            if (SelectedDiscoveredGame is not {} item) return Task.CompletedTask;
            if (string.IsNullOrWhiteSpace(item.Executable) || !File.Exists(item.Executable))
                throw new HbxException("HBX-GAME-0001: Executable was not detected automatically for this title. Use 'Add executable' to select the direct game .exe.");
            var added = Runtime.Games.Add(item.Name, item.Executable);
            RefreshGames(added.Id);
            Status = $"Added {added.Name} to Game Library.";
            return Task.CompletedTask;
        }), () => !Busy && IsGameLibrary && SelectedDiscoveredGame is not null && !HasGamingSession);

        BenchmarkDnsCommand = new Command(() => Run(async token =>
        {
            var report = await DnsBenchmark.RunAsync(Host.Trim(), token);
            token.ThrowIfCancellationRequested();
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "DNS benchmark completed. No Windows DNS settings were changed.";
        }), () => !Busy && IsNetwork);

        MemoryBenchmarkCommand = new Command(() => Run(async token =>
        {
            var report = await LocalBenchmarks.MemoryAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Memory copy throughput benchmark completed and saved to Reports.";
        }), () => !Busy);

        CompareReportsCommand = new Command(() => Run(_ =>
        {
            if (CompareBaselineReport is null || CompareCurrentReport is null) return Task.CompletedTask;
            var diff = ReportExport.Compare(CompareBaselineReport, CompareCurrentReport);
            Runtime.Journal.SaveReport(diff);
            Show(diff);
            Status = "Before / After report comparison generated.";
            return Task.CompletedTask;
        }), () => !Busy && IsBeforeAfterReport && CompareBaselineReport is not null && CompareCurrentReport is not null);

        AddDebloatExclusionCommand = new Command(() => Run(_ =>
        {
            Runtime.Debloat.AddExclusion(NewDebloatExclusion);
            NewDebloatExclusion = "";
            RefreshDebloatExclusions();
            Status = "Application exclusion saved locally.";
            return Task.CompletedTask;
        }), () => !Busy && IsDebloat && !string.IsNullOrWhiteSpace(NewDebloatExclusion));

        RemoveDebloatExclusionCommand = new Command(() => Run(_ =>
        {
            if (SelectedDebloatExclusion is not {} item) return Task.CompletedTask;
            Runtime.Debloat.RemoveExclusion(item);
            RefreshDebloatExclusions();
            Status = "Application exclusion removed.";
            return Task.CompletedTask;
        }), () => !Busy && IsDebloat && SelectedDebloatExclusion is not null);

        PreviewRedactedReportCommand = new Command(() =>
        {
            if (_report is null) return;
            Detail = Json.Write(ReportExport.Sanitize(_report));
            Status = "Privacy-redacted export preview generated below. Sensitive user paths/tokens are stripped.";
        }, () => !Busy && _report is not null);

        AnalyzeErrorCodeCommand = new Command(() => Run(_ =>
        {
            var report = StorageAndCreatorDiagnostics.AnalyzeErrorCode(ErrorCodeInput);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = $"Error code '{ErrorCodeInput.Trim()}' analyzed (read-only guidance).";
            return Task.CompletedTask;
        }), () => !Busy && IsRepair && !string.IsNullOrWhiteSpace(ErrorCodeInput));

        RenameGameCommand = new Command(() => Run(_ =>
        {
            if (SelectedGame is not {} game) return Task.CompletedTask;
            Runtime.Games.Rename(game.Id, RenameGameName);
            RenameGameName = "";
            RefreshGames(game.Id);
            Status = "Game display name updated.";
            return Task.CompletedTask;
        }), () => !Busy && IsGameLibrary && SelectedGame is not null && !string.IsNullOrWhiteSpace(RenameGameName) && !HasGamingSession);

        _autoGamingModeEnabled = bool.TryParse(Runtime.Journal.GetSetting("auto-gaming-mode"), out var agm) && agm;

        CreateSnapshotCommand = new Command(() => Run(async token =>
        {
            var states = await Task.Run(() => CaptureLiveConfigStatesAsync(token), token);
            var snap = Runtime.Snapshots.Save(NewSnapshotName, states);
            RefreshSnapshots(snap.Id);
            Status = $"Encrypted configuration snapshot '{snap.Name}' saved ({snap.CapturedStates.Count} setting(s)).";
        }), () => !Busy && IsSnapshotCenter && !string.IsNullOrWhiteSpace(NewSnapshotName));

        CompareSnapshotCommand = new Command(() => Run(async token =>
        {
            if (SelectedSnapshot is not {} snap) return;
            var live = await Task.Run(() => CaptureLiveConfigStatesAsync(token), token);
            var report = ConfigurationSnapshots.Diff(snap, live);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = $"Compared snapshot '{snap.Name}' against live Windows state.";
        }), () => !Busy && IsSnapshotCenter && SelectedSnapshot is not null);

        DeleteSnapshotCommand = new Command(() => Run(_ =>
        {
            if (SelectedSnapshot is not {} snap) return Task.CompletedTask;
            if (!Confirm($"Delete snapshot '{snap.Name}'?", "Delete snapshot")) return Task.CompletedTask;
            Runtime.Snapshots.Remove(snap.Id);
            RefreshSnapshots();
            Status = $"Snapshot '{snap.Name}' deleted.";
            return Task.CompletedTask;
        }), () => !Busy && IsSnapshotCenter && SelectedSnapshot is not null);

        RunEmergencyReconcileCommand = new Command(() => Run(async token =>
        {
            var report = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                Runtime.Journal.Reconcile();
                var integrity = Runtime.Journal.IntegrityCheck();
                var history = Runtime.Journal.History(10000);
                var pending = history.Count(c => c.NeedsRecovery);
                var recoverable = history.Count(c => c.Recoverable);
                return new DiagnosticReport("Emergency Recovery", DateTimeOffset.UtcNow,
                [
                    new("SQLite integrity check", integrity, "PRAGMA quick_check", "Direct", "Available"),
                    new("Journal reconciliation", "Completed", "Journal.Reconcile()", "Direct", "Available"),
                    new("Pending / RecoveryRequired items", pending.ToString(), "SQLite action journal", "Direct", "Available"),
                    new("Recoverable managed changes", recoverable.ToString(), "SQLite action journal", "Direct", "Available"),
                    new("Recovery CLI", "hbx.exe history / hbx.exe rollback", "Packaged alongside desktop app", "Guidance", "Available")
                ], []);
            }, token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            RefreshHistory();
            Status = "Emergency recovery reconciliation and SQLite integrity check completed.";
        }), () => !Busy && IsEmergencyRecovery);

        ExportActionLogCommand = new Command(() => Run(_ =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "JSON|*.json", FileName = $"HyperBoostX-action-log-{DateTime.Now:yyyyMMdd-HHmmss}.json" };
            if (dialog.ShowDialog() != true) return Task.CompletedTask;
            var entries = Runtime.Journal.History(10000);
            File.WriteAllText(dialog.FileName, Json.Write(new { SchemaVersion = 1, ExportedAtUtc = DateTimeOffset.UtcNow, Count = entries.Count, Changes = entries }));
            Status = $"Exported {entries.Count} action journal record(s) to {dialog.FileName}";
            return Task.CompletedTask;
        }), () => !Busy && IsRestore);

        ExportCreatorProfileCommand = new Command(() => Run(async token =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "JSON|*.json", FileName = $"HyperBoostX-creator-profile-{DateTime.Now:yyyyMMdd-HHmmss}.json" };
            if (dialog.ShowDialog() != true) return;
            var facts = await Task.Run(() => StorageAndCreatorDiagnostics.ReadCreatorCapabilities(token), token);
            File.WriteAllText(dialog.FileName, Json.Write(new { SchemaVersion = 1, ExportedAtUtc = DateTimeOffset.UtcNow, Surface = Title, Capabilities = facts }));
            Status = $"Creator & streaming capability profile exported to {dialog.FileName}";
        }), () => !Busy && IsCreatorRoute);

        LoadServicesDetailedCommand = new Command(() => Run(async token =>
        {
            _allServices = await Task.Run(() => SystemManagementProviders.ListServicesDetailed(token), token);
            ApplyServiceFilter();
            Status = $"Loaded {_allServices.Count} Windows services with dependency metadata (read-only).";
        }), () => !Busy && IsWindowsServices);

        LoadScheduledTasksDetailedCommand = new Command(() => Run(async token =>
        {
            _allTasks = await Task.Run(() => SystemManagementProviders.ListScheduledTasksDetailed(token), token);
            ApplyTaskFilter();
            Status = $"Loaded {_allTasks.Count} Windows scheduled tasks with last/next run metadata (read-only).";
        }), () => !Busy && IsScheduledTasks);

        LoadClassifiedAppsCommand = new Command(() => Run(async token =>
        {
            var inv = await InstalledApplicationDetection.ScanAsync(token);
            var rows = SystemManagementProviders.ClassifyInstalledApps(inv, Runtime.Debloat.Exclusions());
            ClassifiedApps.Clear();
            foreach (var row in rows) ClassifiedApps.Add(row);
            ApplyDebloatFilter();
            SelectedClassifiedApp = FilteredClassifiedApps.FirstOrDefault();
            Status = $"Classified {ClassifiedApps.Count} installed apps ({ClassifiedApps.Count(a => a.EssentialProtected)} essential/protected).";
        }), () => !Busy && IsDebloat);

        ExcludeSelectedAppCommand = new Command(() => Run(_ =>
        {
            if (SelectedClassifiedApp is not {} app) return Task.CompletedTask;
            Runtime.Debloat.AddExclusion(app.Name);
            RefreshDebloatExclusions();
            Status = $"Added '{app.Name}' to protected exclusions.";
            return Task.CompletedTask;
        }), () => !Busy && IsDebloat && SelectedClassifiedApp is not null);

        ScanSystemEventsCommand = new Command(() => Run(async token =>
        {
            var report = await SystemManagementProviders.ScanSystemIntegrityAndEventsAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "System CBS.log and 48h Event Log diagnostics completed (read-only).";
        }), () => !Busy && IsRepair);

        RunTrustAuditCommand = new Command(() => Run(async token =>
        {
            var report = await SystemManagementProviders.RunUnifiedTrustAuditAsync(Runtime, token);
            TrustMatrixRows.Clear();
            foreach (var row in SystemManagementProviders.BuildTrustMatrixRows(Runtime, token))
                TrustMatrixRows.Add(row);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Unified Trust Center audit completed (Authenticode, SHA-256, runtime ActionId allowlist, fail-closed plugins).";
        }), () => !Busy && IsTrustCenter);

        ExportFrametimeTemplateCommand = new Command(() => Run(_ =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV|*.csv", FileName = "HyperBoostX-frametime-template.csv" };
            if (dialog.ShowDialog() != true) return Task.CompletedTask;
            File.WriteAllText(dialog.FileName, "frametime_ms,cpu,gpu,disk_io,temperature\n16.67,35,62,1.2,64\n16.82,36,64,0.8,65\n");
            Status = "Frametime CSV template exported to " + dialog.FileName;
            return Task.CompletedTask;
        }), () => !Busy && IsBenchmark);

        PreviewSelectedAppUninstallCommand = new Command(() =>
        {
            if (SelectedClassifiedApp is not {} app) return;
            var preview = SystemManagementProviders.BuildUninstallPreview(app, DebloatExclusions);
            Runtime.Journal.SaveReport(preview);
            Show(preview);
            Detail = string.Join("\n", preview.Facts.Select(f => $"{f.Name}: {f.Value}"));
            Status = $"Uninstall preview shown for '{app.Name}' (read-only safety & dependency review).";
        }, () => !Busy && IsDebloat && SelectedClassifiedApp is not null);

        ScanWindowsRestorePointsCommand = new Command(() => Run(async token =>
        {
            var report = await SystemManagementProviders.ScanWindowsRestorePointsAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Windows System Restore point inspection completed (read-only).";
        }), () => !Busy && IsSnapshotCenter);

        RunSfcScanNowCommand = new Command(() =>
        {
            if (!Confirm("Run allowlisted Windows System File Checker (sfc.exe /scannow)?\n\nRequires Administrator privileges; if non-elevated, HyperBoostX will report PermissionRequired without modifying Windows.", "Confirm SFC /scannow")) return;
            Run(async token =>
            {
                var report = await WindowsOperations.RunSfcScanNowAsync(token);
                Runtime.Journal.SaveReport(report);
                Show(report);
                Status = "SFC /scannow completed.";
            });
        }, () => !Busy && IsRepair);

        RunChkdskReadOnlyCommand = new Command(() =>
        {
            if (!Confirm("Run read-only Windows disk check (chkdsk.exe C:) without /F or /R? No disk writes will occur.", "Confirm CHKDSK Read-Only")) return;
            Run(async token =>
            {
                var report = await WindowsOperations.RunChkdskReadOnlyAsync(token);
                Runtime.Journal.SaveReport(report);
                Show(report);
                Status = "CHKDSK read-only completed.";
            });
        }, () => !Busy && IsRepair);

        FlushDnsCacheCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("network.dns.flush_cache", "", UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: Windows DNS resolver cache flushed (tx {res.TransactionId[..8]}).";
        }), () => !Busy);

        ExportSelectedTaskXmlCommand = new Command(() =>
        {
            if (SelectedTask is not {} task) return;
            var xml = WindowsScheduledTaskAction.ExportTaskXml(task.Path);
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Task XML (*.xml)|*.xml", FileName = $"{FeatureRouteCatalog.Slug(task.Name)}-backup.xml" };
            if (dialog.ShowDialog() != true) return;
            File.WriteAllText(dialog.FileName, xml);
            Status = $"Exported scheduled task XML backup for '{task.Name}'.";
        }, () => !Busy && IsScheduledTasks && SelectedTask is not null);

        CleanupOrphanTransactionsCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("application.journal.cleanup_orphans", "", UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: SQLite backed up, orphan transactions reconciled, integrity ok (tx {res.TransactionId[..8]}).";
        }), () => !Busy);

        QuarantineSelectedDuplicateCommand = new Command(() =>
        {
            if (SelectedDuplicateGroup is not {} grp || grp.Files.Count < 2) return;
            var candidate = grp.Files[^1].Path;
            if (!Confirm($"Move duplicate copy into HyperBoostX reversible SHA-256 quarantine?\n\nKeep: {grp.Files[0].Path}\nQuarantine: {candidate}\n\nFile is NOT permanently deleted and can be restored from Restore & Rollback.", "Confirm reversible duplicate quarantine")) return;
            Run(async token =>
            {
                var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("storage.duplicate.quarantine", candidate, UserConsented: true), token);
                RefreshHistory();
                Status = $"{res.Status}: Duplicate moved to SHA-256 quarantine (tx {res.TransactionId[..8]}). Use Restore to undo.";
            });
        }, () => !Busy && IsFileAnalysis && SelectedDuplicateGroup is { Files.Count: >= 2 });

        ApplyCpuBoostModeCommand = new Command(() =>
        {
            if (!Confirm($"Apply Windows Processor Performance Boost Mode = {SelectedCpuBoostMode} to active power scheme via PowrProf.dll?\n\nBackup & rollback are saved automatically.", "Confirm CPU Boost Mode")) return;
            Run(async token =>
            {
                var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("cpu.processor.boost_mode.set", SelectedCpuBoostMode, UserConsented: true), token);
                RefreshHistory();
                Status = $"{res.Status}: CPU Boost Mode set to {SelectedCpuBoostMode} (tx {res.TransactionId[..8]}).";
            });
        }, () => !Busy);

        ScanWindowsOptionalFeaturesCommand = new Command(() => Run(async token =>
        {
            var report = await SystemManagementProviders.ScanWindowsOptionalFeaturesAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Windows Optional Features inspection completed (read-only).";
        }), () => !Busy);

        RefreshGpuAdaptersCommand = new Command(() => Run(async token =>
        {
            await RefreshGpuAdaptersAsync(token);
            Status = $"Detected {DetectedGpuAdapters.Count} GPU adapter(s). Vendor sensors are bound strictly by adapter name.";
        }), () => !Busy && IsGpuRoute);

        ExportActivityHistoryCommand = new Command(() => Run(_ =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "JSON|*.json", FileName = $"HyperBoostX-activity-{DateTime.Now:yyyyMMdd-HHmmss}.json" };
            if (dialog.ShowDialog() != true) return Task.CompletedTask;
            var payload = new
            {
                SchemaVersion = 1,
                ExportedAtUtc = DateTimeOffset.UtcNow,
                UnreadCount = UnreadNotificationCount,
                Notifications = Runtime.Notifications.RedactedHistory,
                RecentActions = Runtime.Journal.History(200).Select(change => new
                {
                    change.StartedAt,
                    ActionId = ReportExport.Redact(change.ActionId),
                    Target = ReportExport.Redact(change.Target),
                    Status = ReportExport.Redact(change.Status),
                    Message = ReportExport.Redact(change.Message),
                    change.Recoverable,
                    change.NeedsRecovery
                })
            };
            File.WriteAllText(dialog.FileName, Json.Write(payload));
            Status = $"Exported activity & notification history to {dialog.FileName}";
            return Task.CompletedTask;
        }), () => !Busy && IsNotifications);

        LoadUpdateHistoryCommand = new Command(() => Run(async token =>
        {
            var report = await AdvancedDiagnostics.ScanWindowsUpdateHistoryAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Loaded Windows Update policy, wuauserv status, WUA QueryHistory, and supplementary QFE.";
        }), () => !Busy && IsWindowsUpdate);

        ScanPendingUpdatesCommand = new Command(() => Run(async token =>
        {
            var report = await WindowsOperations.ScanPendingUpdatesAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Completed on-demand WUA pending software update search (read-only; nothing downloaded/installed).";
        }), () => !Busy && IsWindowsUpdate);

        RunDismCheckHealthCommand = new Command(() => Run(async token =>
        {
            var report = await WindowsOperations.RunDismCheckHealthAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "DISM /CheckHealth finished (allowlisted read-only check).";
        }), () => !Busy && IsRepair);

        RunDismScanHealthCommand = new Command(() => Run(async token =>
        {
            if (!Confirm("Run allowlisted read-only DISM /Online /Cleanup-Image /ScanHealth? This checks component store integrity and may take several minutes. No files are deleted or repaired automatically.", "Confirm DISM ScanHealth")) return;
            var report = await WindowsOperations.RunDismScanHealthAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "DISM /ScanHealth finished (allowlisted read-only check).";
        }), () => !Busy && IsRepair);

        RunSfcVerifyOnlyCommand = new Command(() => Run(async token =>
        {
            var report = await WindowsOperations.RunSfcVerifyOnlyAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "SFC /verifyonly finished (allowlisted read-only check).";
        }), () => !Busy && IsRepair);

        SamplePdhTelemetryCommand = new Command(() => Run(async token =>
        {
            var report = await NativePerformanceProviders.SamplePdhTelemetryAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Native Windows PDH telemetry sampled (CPU, DPC/ISR, Disk, Memory, Pagefile).";
        }), () => !Busy);

        StabilityCheckCommand = new Command(() => Run(async token =>
        {
            var report = await NativePerformanceProviders.RunBoundedStabilityCheckAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Bounded native RAM + SHA-256 compute consistency check completed.";
        }), () => !Busy);

        SampleDwmFrameTimingCommand = new Command(() => Run(async token =>
        {
            var report = await RouteDiagnostics.ScanFpsFrameTimeAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Native DWM compositor frame timing sampled (zero external dependencies).";
        }), () => !Busy);

        AnalyzeStorageFolderCommand = new Command(() => Run(async token =>
        {
            var res = await NativeStorageAnalyzer.AnalyzeFolderAsync(FileAnalysisRoot, null, token);
            var report = NativeStorageAnalyzer.ToReport(res);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = $"Native storage analysis completed: {res.FilesExamined:N0} files examined (read-only).";
        }), () => !Busy && IsFileAnalysis && Directory.Exists(FileAnalysisRoot));

        ScanProcessTreeCommand = new Command(() => Run(async token =>
        {
            var report = await NativeProcessInspector.ScanProcessTreeAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Native Win32_Process parent-child process tree scanned.";
        }), () => !Busy && IsProcesses);

        TraceRouteCommand = new Command(() => Run(async token =>
        {
            var report = await NativeNetworkSuite.TraceRouteAsync(Host.Trim(), 10, token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Native bounded ICMP traceroute completed.";
        }), () => !Busy && IsNetwork);

        RunDismRestoreHealthCommand = new Command(() =>
        {
            if (!Confirm("DISM /RestoreHealth can modify the Windows image and may run for a long time. Save work and confirm stable power before continuing.", "Confirm Windows repair")) return;
            Run(async token =>
            {
                var report = await WindowsOperations.RunDismRestoreHealthAsync(token);
                Runtime.Journal.SaveReport(report);
                Show(report);
                Status = "DISM /RestoreHealth finished or reported unavailable/permission-required.";
            });
        }, () => !Busy && IsRepair);

        RefreshAudioEndpointsCommand = new Command(() => Run(async token =>
        {
            var eps = await Task.Run(AudioEndpointDiagnostics.ListActiveEndpoints, token);
            AudioEndpoints.Clear();
            foreach (var ep in eps) AudioEndpoints.Add(ep);
            Status = $"Enumerated {AudioEndpoints.Count} active Core Audio (WASAPI) endpoint(s). No microphone or audio stream was opened.";
        }), () => !Busy && IsAudioDjRoute);

        PreviewStartServiceCommand = new Command(() => Run(async token =>
        {
            if (SelectedService is not { Protected: false } svc) return;
            await PreviewAndApplyActionByIdAsync("windows.service.start", svc.Name, token);
        }), () => !Busy && IsWindowsServices && SelectedService is { Protected: false });

        PreviewStopServiceCommand = new Command(() => Run(async token =>
        {
            if (SelectedService is not { Protected: false } svc) return;
            await PreviewAndApplyActionByIdAsync("windows.service.stop", svc.Name, token);
        }), () => !Busy && IsWindowsServices && SelectedService is { Protected: false });

        PreviewEnableTaskCommand = new Command(() => Run(async token =>
        {
            if (SelectedTask is not {} task || SystemManagementProviders.IsProtectedScheduledTask(task.Path, task.Name)) return;
            await PreviewAndApplyActionByIdAsync("windows.task.enable", task.Path, token);
        }), () => !Busy && IsScheduledTasks && SelectedTask is {} t && !SystemManagementProviders.IsProtectedScheduledTask(t.Path, t.Name));

        PreviewDisableTaskCommand = new Command(() => Run(async token =>
        {
            if (SelectedTask is not {} task || SystemManagementProviders.IsProtectedScheduledTask(task.Path, task.Name)) return;
            await PreviewAndApplyActionByIdAsync("windows.task.disable", task.Path, token);
        }), () => !Busy && IsScheduledTasks && SelectedTask is {} t && !SystemManagementProviders.IsProtectedScheduledTask(t.Path, t.Name));

        OpenWindowsAppsSettingsCommand = new Command(() =>
        {
            try
            {
                var handoff = Handoffs.For("Apps").FirstOrDefault() ?? throw new HbxException("HBX-HANDOFF-0001: Apps settings handoff unavailable.");
                Handoffs.Open(handoff);
                Status = "Opened Windows Installed apps settings (ms-settings:appsfeatures). Uninstalls performed in Windows Settings are not modified or tracked silently.";
            }
            catch (Exception e) { Status = ReportExport.Redact(e.Message); }
        }, () => !Busy && IsDebloat);

        ExportCpuTimelineCsvCommand = new Command(() => Run(_ =>
        {
            if (_report is null) return Task.CompletedTask;
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV|*.csv", FileName = $"HyperBoostX-cpu-turbo-{DateTime.Now:yyyyMMdd-HHmmss}.csv" };
            if (dialog.ShowDialog() != true) return Task.CompletedTask;
            File.WriteAllText(dialog.FileName, ReportExport.Csv(_report));
            Status = $"CPU Turbo Diagnostics report exported to {dialog.FileName}";
            return Task.CompletedTask;
        }), () => !Busy && IsCpuTurboDiagnostics && _report is not null);

        CreateDashboardSnapshotCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("application.snapshot.create", "Dashboard Baseline", UserConsented: true), token);
            RefreshSnapshots();
            RefreshHistory();
            Status = $"{res.Status}: Baseline snapshot created cleanly (tx {res.TransactionId[..8]}). Rollback removes this snapshot.";
        }), () => !Busy);

        MarkNotificationUnreadCommand = new Command(() => Run(async token =>
        {
            if (SelectedNotification is not { IsRead: true } n) return;
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("notifications.state.mark_read", $"{n.Id}|False", UserConsented: true), token);
            RefreshNotifications();
            RefreshHistory();
            Status = $"{res.Status}: Notification marked unread cleanly (tx {res.TransactionId[..8]}).";
        }), () => !Busy && SelectedNotification is { IsRead: true });

        UndoLastSettingsChangeCommand = new Command(() => Run(async token =>
        {
            var last = Runtime.Journal.History(500).FirstOrDefault(c => c.ActionId == "settings.preferences.apply" && c.Recoverable);
            if (last is null)
            {
                if (!Confirm("No prior Settings transaction recorded; restore default preferences cleanly?", "Undo Settings")) return;
                ApplySettingsDocument(new UserSettingsDocument(1, "Dark", "Everyday", "Beginner", "id-ID", false), true);
                Status = Localization["SettingsResetStatus"];
                return;
            }
            var rb = await Runtime.Workflow.RollbackAsync(last.Id, token);
            if (rb.RolledBack)
            {
                ApplySettingsDocument(new UserSettingsDocument(
                    1,
                    Runtime.Journal.GetSetting("theme", "Dark"),
                    Runtime.Journal.GetSetting("goal", "Everyday"),
                    Runtime.Journal.GetSetting("mode", "Beginner"),
                    Runtime.Journal.GetSetting("language", "id-ID"),
                    bool.TryParse(Runtime.Journal.GetSetting("sidebar-collapsed", "False"), out var col) && col));
            }
            RefreshHistory();
            Status = $"{rb.Status}: {rb.Message}";
        }), () => !Busy && IsSettings);

        RestoreSnapshotCommand = new Command(() =>
        {
            if (SelectedSnapshot is not {} snap) return;
            if (!Confirm($"Restore managed HKCU preferences from snapshot '{snap.Name}'? Prior values are backed up for rollback.", "Confirm snapshot restore")) return;
            Run(async token =>
            {
                var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("backup.snapshot.restore", snap.Id, UserConsented: true), token);
                RefreshHistory();
                Status = $"{res.Status}: Snapshot '{snap.Name}' preferences applied cleanly (tx {res.TransactionId[..8]}).";
            });
        }, () => !Busy && IsSnapshotCenter && SelectedSnapshot is not null);

        RepairAppConfigCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("application.config.repair", "normalize", UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: Configuration verified & normalized (tx {res.TransactionId[..8]}).";
        }), () => !Busy);

        RestartWorkerHealthCommand = new Command(() => Run(async token =>
        {
            var workerPath = Path.Combine(AppContext.BaseDirectory, "HyperBoostX.Worker.exe");
            if (!File.Exists(workerPath))
                throw new HbxException("HBX-WORKER-MISSING: Packaged worker executable unavailable beside app.");
            await using var client = await PrivilegedWorkerClient.StartAsync(workerPath, requestElevation: false, WorkerTrustPolicy.SameElevation(), token);
            var health = await client.SendAsync("worker.health", "", "{}", token);
            await client.DisposeAsync();
            var report = new DiagnosticReport("Application Health · Worker IPC", DateTimeOffset.UtcNow,
            [
                new("Worker IPC Health", $"{health.Code}: {health.Message}", workerPath, "Verified", health.Success ? "Available" : "Unavailable"),
                new("Clean Shutdown Verified", client.CleanShutdownVerified ? "Yes (process exited cleanly)" : (client.LastShutdownDiagnostic ?? "Unverified"), "PrivilegedWorkerClient", "Verified", client.CleanShutdownVerified ? "Available" : "Limited")
            ], []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = $"Worker IPC health & shutdown verified ({health.Code}; cleanExit={client.CleanShutdownVerified}).";
        }), () => !Busy && IsTestCenter);

        TrimSelectedProcessWorkingSetCommand = new Command(() =>
        {
            if (SelectedSafeProcess is not {} proc) return;
            if (!Confirm($"Trim idle working-set pages of {proc.Name} (PID {proc.Pid}) via EmptyWorkingSet?\n\nProcess will NOT be terminated; Windows repages active pages automatically.", "Confirm opt-in memory trim")) return;
            Run(async token =>
            {
                var target = ProcessWorkingSetTrimAction.Target(proc.Pid, proc.StartTimeUtcTicks, proc.SessionId);
                var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("memory.process.trim_working_set", target, UserConsented: true), token);
                RefreshHistory();
                Status = $"{res.Status}: Working set trimmed for {proc.Name} (tx {res.TransactionId[..8]}).";
            });
        }, () => !Busy && IsProcesses && SelectedSafeProcess is not null);

        ResetMemoryGuardPolicyCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("memory.guard.policy.apply", "False|90|5", UserConsented: true), token);
            MemoryGuardEnabled = false;
            MemoryGuardThreshold = 90;
            MemoryGuardCooldownMinutes = 5;
            RefreshHistory();
            Status = $"{res.Status}: Smart Memory Guard policy reset to safe default (tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsSmartMemoryGuard);

        RunTrustIntegrityRepairCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Workflow.ApplyAsync(new FeatureRequest("trust.integrity.audit_repair", "", UserConsented: true), token);
            RefreshHistory();
            Status = $"{res.Status}: Script manifest & SQLite integrity backup verified cleanly (tx {res.TransactionId[..8]}).";
        }), () => !Busy && IsTrustCenter);

        RunScriptVerifyHashesCommand = new Command(() => Run(async token =>
        {
            var ok = Runtime.Scripts.ValidateManifestIntegrity(out var issues);
            var aclRes = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.trust.verify_acl", Runtime.Scripts.ScriptsRoot), token);
            var facts = new List<Fact>
            {
                new("Script Backend Manifest", ok ? $"PASS ({ScriptAllowlistCatalog.All.Count} scripts SHA-256 verified)" : $"FAIL ({issues.Count} issues)", Runtime.Scripts.ManifestPath, "Verified", ok ? "Available" : "Limited"),
                new("Scripts Directory ACL", aclRes.Message, Runtime.Scripts.ScriptsRoot, "Direct", aclRes.Success ? "Available" : "Limited"),
                new("Transaction Evidence", aclRes.EvidencePath, "SecureScriptRunner", "Direct", "Available")
            };
            var rep = new DiagnosticReport("Trust Center · Script Backend", DateTimeOffset.UtcNow, facts, []);
            Runtime.Journal.SaveReport(rep);
            Show(rep);
            Status = ok ? $"Script backend manifest ({ScriptAllowlistCatalog.All.Count} PS1 scripts) verified." : "Script manifest issue detected.";
        }), () => !Busy && IsTrustCenter);

        RunNetworkResetPreviewCommand = new Command(() => Run(async token =>
        {
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.network.mtu_check", "IPv4-MTU"), token);
            var rep = new DiagnosticReport("Repair · Network Stack (PS1 Read-Only)", DateTimeOffset.UtcNow,
            [
                new("Network stack preview (MTU & routes)", res.Message, "network.mtu-check.ps1", "Direct", res.Success ? "Available" : "Unavailable"),
                new("Winsock/TCP reset requirement", "Actual Winsock/TCP/IP reset (script.repair.network_reset) requires Administrator elevation and explicit consent.", "SecureScriptRunner", "Policy", "PermissionRequired"),
                new("Evidence", res.EvidencePath, "SecureScriptRunner", "Direct", "Available")
            ], []);
            Runtime.Journal.SaveReport(rep);
            Show(rep);
            Status = res.Message;
        }), () => !Busy && IsRepair);

        ScanDebloatLeftoversCommand = new Command(() => Run(async token =>
        {
            if (SelectedClassifiedApp is not {} app) return;
            var res = await Runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("script.debloat.leftover_scan", app.Name, new Dictionary<string, string> { ["AppName"] = app.Name }), token);
            var rep = new DiagnosticReport("Debloat Leftover Scan (Read-Only)", DateTimeOffset.UtcNow,
            [
                new("Target app", app.Name, "debloat.leftover-scan.ps1", "Direct", "Available"),
                new("Leftover inspection", res.Message, res.EvidencePath, "Direct", res.ExitCode == ScriptExitCode.ProtectedTarget ? "Limited" : "Available")
            ], []);
            Runtime.Journal.SaveReport(rep);
            Show(rep);
            Status = res.Message;
        }), () => !Busy && IsDebloat && SelectedClassifiedApp is not null);

        RestoreSelectedTaskXmlCommand = new Command(() =>
        {
            if (SelectedTask is not {} task || SystemManagementProviders.IsProtectedScheduledTask(task.Path, task.Name)) return;
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = $"Select XML backup to restore '{task.Name}'", Filter = "Task XML (*.xml)|*.xml", CheckFileExists = true };
            if (dlg.ShowDialog() != true) return;
            Run(async token => await PreviewAndApplyActionByIdAsync("windows.task.restore_xml", $"{task.Path}|{dlg.FileName}", token));
        }, () => !Busy && IsScheduledTasks && SelectedTask is {} t && !SystemManagementProviders.IsProtectedScheduledTask(t.Path, t.Name));

        PreviewRestartServiceCommand = new Command(() => Run(async token =>
        {
            if (SelectedService is not { Protected: false } svc) return;
            await PreviewAndApplyActionByIdAsync("windows.service.restart", svc.Name, token);
        }), () => !Busy && IsWindowsServices && SelectedService is { Protected: false });

        PreviewSetServiceManualCommand = new Command(() => Run(async token =>
        {
            if (SelectedService is not { Protected: false } svc) return;
            await PreviewAndApplyActionByIdAsync("windows.service.set_startup", $"{svc.Name}|Manual", token);
        }), () => !Busy && IsWindowsServices && SelectedService is { Protected: false });

        RunSelectedTaskNowCommand = new Command(() => Run(async token =>
        {
            if (SelectedTask is not {} task || SystemManagementProviders.IsProtectedScheduledTask(task.Path, task.Name)) return;
            await PreviewAndApplyActionByIdAsync("windows.task.run", task.Path, token);
        }), () => !Busy && IsScheduledTasks && SelectedTask is {} t && !SystemManagementProviders.IsProtectedScheduledTask(t.Path, t.Name));

        UndoLastGameLibraryChangeCommand = new Command(() => Run(_ =>
        {
            var removed = Runtime.Games.RemoveLastAdded();
            if (removed is null) { Status = "No games in library to undo."; return Task.CompletedTask; }
            RefreshGames();
            Status = $"Removed last added game '{removed.Name}' cleanly.";
            return Task.CompletedTask;
        }), () => !Busy && IsGameLibrary && Games.Count > 0 && !HasGamingSession);

        UndoLastAutomationChangeCommand = new Command(() => Run(_ =>
        {
            var removed = Runtime.Automation.RemoveLastRule();
            if (removed is null) { Status = "No automation rules to undo."; return Task.CompletedTask; }
            RefreshAutomation();
            SyncAutomationTimerState();
            Status = $"Removed last automation rule '{removed.Name}'.";
            return Task.CompletedTask;
        }), () => !Busy && IsAutomation && AutomationRuleItems.Count > 0);

        RemoveLastBenchmarkCommand = new Command(() => Run(_ =>
        {
            var removed = Runtime.Benchmarks.RemoveLastEntry();
            if (removed is null) { Status = "No benchmark entries to remove."; return Task.CompletedTask; }
            RefreshBenchmarks();
            Status = $"Removed last benchmark entry '{removed.Game}'.";
            return Task.CompletedTask;
        }), () => !Busy && IsBenchmark && BenchmarkHistory.Count > 0);

        RemoveLastResearchTrialCommand = new Command(() => Run(_ =>
        {
            var removed = Runtime.Research.RemoveLastTrial();
            if (removed is null) { Status = "No research trials to remove."; return Task.CompletedTask; }
            RefreshResearch();
            Status = $"Removed last research trial '{removed.Experiment}'.";
            return Task.CompletedTask;
        }), () => !Busy && IsResearchMode && ResearchHistory.Count > 0);
    }

    private async Task PreviewAndApplyActionByIdAsync(string actionId, string target, CancellationToken token)
    {
        var action = Runtime.Engine.Actions.FirstOrDefault(a => string.Equals(a.Id, actionId, StringComparison.Ordinal))
            ?? throw new HbxException($"HBX-ACTION-0001: Registered action '{actionId}' was not found.");
        var preview = await Task.Run(() => Runtime.Engine.PreviewAsync(action.Id, target, token), token);
        if (!Confirm($"{action.Name}\n\n{action.Description}\n\nScope: {action.Scope}\nRisk: {action.Risk}\nTarget: {target}\nBefore: {preview.Before}\nAfter: {preview.Desired}\nRestart: {action.Restart}\n\nBackup is saved before applying. Apply this change?", "Preview perubahan"))
            return;
        Change result;
        if (action.RequiresElevation) result = await ApplyElevated(action, target, preview, token);
        else result = await Task.Run(() => Runtime.Engine.ApplyAsync(preview.Token, true, null, token), token);
        Status = $"{result.Status}: {result.Message}";
        Detail = Json.Write(result);
        RefreshHistory();
        RefreshTargets();
    }

    private void ApplyProcessFilter()
    {
        var q = _processSearch.Trim();
        var prevPid = SelectedSafeProcess?.Pid;
        FilteredSafeProcesses.Clear();
        foreach (var p in SafeProcesses.Where(p => q.Length == 0 || p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Pid.ToString().Contains(q, StringComparison.Ordinal)))
            FilteredSafeProcesses.Add(p);
        SelectedSafeProcess = FilteredSafeProcesses.FirstOrDefault(p => p.Pid == prevPid) ?? FilteredSafeProcesses.FirstOrDefault();
    }

    public async Task RefreshGpuAdaptersAsync(CancellationToken token)
    {
        var adapters = await Task.Run(GpuTelemetryProvider.DetectAdapters, token);
        var dxgiList = await Task.Run(GpuDxgiDiagnostics.EnumerateAdapters, token);
        var nvSensors = await GpuTelemetryProvider.ReadNvidiaSensorsAsync(token);
        DetectedGpuAdapters.Clear();
        foreach (var a in adapters)
        {
            var dxgiMatch = dxgiList.FirstOrDefault(d =>
                !d.IsSoftware &&
                (string.Equals(d.Name, a.Name, StringComparison.OrdinalIgnoreCase) ||
                 a.Name.Contains(d.Name, StringComparison.OrdinalIgnoreCase) ||
                 d.Name.Contains(a.Name, StringComparison.OrdinalIgnoreCase)));
            var dxgiLine = dxgiMatch is { ProcessLocalBudgetMiB: {} b, ProcessLocalCurrentUsageMiB: {} u }
                ? $"\nDXGI per-process budget (NOT total VRAM): Budget {b:F0} MiB · Process usage {u:F1} MiB · Dedicated {dxgiMatch.DedicatedVideoMemoryMiB:F0} MiB"
                : "\nDXGI per-process budget: Unavailable";

            string summary;
            if (a.Vendor == "NVIDIA")
            {
                var matched = nvSensors.FirstOrDefault(s =>
                    string.Equals(s.Name, a.Name, StringComparison.OrdinalIgnoreCase) ||
                    a.Name.Contains(s.Name, StringComparison.OrdinalIgnoreCase) ||
                    s.Name.Contains(a.Name, StringComparison.OrdinalIgnoreCase));
                summary = (matched is not null
                    ? $"Adapter-bound nvidia-smi ({matched.Name}): Util {(matched.UtilizationPercent is {} util ? $"{util:F0}%" : "N/A")} · VRAM {(matched.VramUsedMiB is {} used && matched.VramTotalMiB is {} tot ? $"{used:F0}/{tot:F0} MiB" : "N/A")} · Clock {(matched.ClockMHz is {} clk ? $"{clk:F0} MHz" : "N/A")} · Temp {(matched.TemperatureC is {} t ? $"{t:F0} °C" : "N/A")}"
                    : "NVIDIA telemetry: Unavailable (no matching nvidia-smi adapter identity responded).") + dxgiLine;
            }
            else
            {
                summary = $"{a.Vendor} vendor telemetry: Unavailable (no vendor SDK)." + dxgiLine;
            }
            DetectedGpuAdapters.Add(new(a.Name, a.Vendor, a.Driver, a.Status, summary));
        }
        SelectedGpuAdapter = DetectedGpuAdapters.FirstOrDefault();
    }

    private void ApplyServiceFilter()
    {
        var q = _serviceSearch.Trim();
        FilteredServices.Clear();
        foreach (var s in _allServices.Where(s =>
            (_serviceStateFilter == "All" ||
             (_serviceStateFilter == "Auto" ? string.Equals(s.StartMode, "Auto", StringComparison.OrdinalIgnoreCase) : string.Equals(s.State, _serviceStateFilter, StringComparison.OrdinalIgnoreCase))) &&
            (q.Length == 0 || s.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) || s.Name.Contains(q, StringComparison.OrdinalIgnoreCase))))
            FilteredServices.Add(s);
        SelectedService = FilteredServices.FirstOrDefault();
    }

    private void ApplyTaskFilter()
    {
        var q = _taskSearch.Trim();
        FilteredTasks.Clear();
        foreach (var t in _allTasks.Where(t =>
            (_taskStateFilter == "All" || string.Equals(t.State, _taskStateFilter, StringComparison.OrdinalIgnoreCase)) &&
            (_taskScopeFilter == "All" || string.Equals(t.Scope, _taskScopeFilter, StringComparison.OrdinalIgnoreCase)) &&
            (q.Length == 0 || t.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || t.Path.Contains(q, StringComparison.OrdinalIgnoreCase) || t.Author.Contains(q, StringComparison.OrdinalIgnoreCase))))
            FilteredTasks.Add(t);
        SelectedTask = FilteredTasks.FirstOrDefault();
    }

    private async Task<Dictionary<string, string>> CaptureLiveConfigStatesAsync(CancellationToken token)
    {
        var states = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var action in RegistryAction.CreateAll().Where(a => a.Info.Id.EndsWith(".disable", StringComparison.Ordinal)))
        {
            token.ThrowIfCancellationRequested();
            try { states[action.Info.Name] = (await action.ReadAsync("", token)).ToString(); }
            catch (Exception ex) when (ex is not OperationCanceledException) { states[action.Info.Name] = $"Unavailable ({ex.GetType().Name})"; }
        }
        try { states["Active Power Plan"] = PowerAction.Current(); }
        catch (Exception ex) when (ex is not OperationCanceledException) { states["Active Power Plan"] = $"Unavailable ({ex.GetType().Name})"; }
        try { states["HKCU Startup Entries"] = Diagnostics.StartupEntries().Count.ToString(); }
        catch (Exception ex) when (ex is not OperationCanceledException) { states["HKCU Startup Entries"] = $"Unavailable ({ex.GetType().Name})"; }
        return states;
    }

    private void RefreshSnapshots(string? selectedId = null)
    {
        selectedId ??= SelectedSnapshot?.Id;
        Snapshots.Clear();
        foreach (var s in Runtime.Snapshots.List()) Snapshots.Add(s);
        SelectedSnapshot = Snapshots.FirstOrDefault(s => s.Id == selectedId) ?? Snapshots.FirstOrDefault();
    }

    private void RefreshFilteredReports()
    {
        var query = _reportSearch.Trim();
        var current = _report;
        Reports.Clear();
        foreach (var r in Runtime.Journal.Reports().Where(r => query.Length == 0 || r.Center.Contains(query, StringComparison.OrdinalIgnoreCase) || r.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)))
            Reports.Add(r);
        if (current is not null && Reports.Contains(current)) SelectedReport = current;
        else if (Reports.FirstOrDefault() is {} first) SelectedReport = first;
    }

    private void RefreshFilteredGames()
    {
        var query = _gameSearch.Trim();
        var selectedId = SelectedGame?.Id;
        Games.Clear();
        foreach (var g in Runtime.Games.List().Where(g => query.Length == 0 || g.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || g.Executable.Contains(query, StringComparison.OrdinalIgnoreCase)))
            Games.Add(g);
        SelectedGame = Games.FirstOrDefault(g => g.Id == selectedId) ?? Games.FirstOrDefault();
    }

    private void RefreshCommandPalette()
    {
        var query = _commandPaletteQuery.Trim();
        var matches = query.Length == 0
            ? AllNavigation.Take(20)
            : AllNavigation.Where(n => (n.Name + " " + Localization.RouteTitle(n.Name) + " " + n.Group + " " + Localization.GroupName(n.Group) + " " + n.Aliases + " " + FeatureContractRegistry.WorkspaceFor(n.Name)).Contains(query, StringComparison.OrdinalIgnoreCase)).Take(25);
        CommandPaletteResults.Clear();
        foreach (var item in matches) CommandPaletteResults.Add(item);
        SelectedPaletteRoute = CommandPaletteResults.FirstOrDefault();
        Notify(nameof(HasNoCommandPaletteResults));
        CommandManager.InvalidateRequerySuggested();
    }

    private void RefreshProfilesList(string? selectedId = null)
    {
        selectedId ??= SelectedProfile?.Id;
        AvailableProfiles.Clear();
        foreach (var profile in Runtime.Profiles.All()) AvailableProfiles.Add(profile);
        SelectedProfile = AvailableProfiles.FirstOrDefault(p => p.Id == selectedId) ?? AvailableProfiles.FirstOrDefault();
    }

    private void LoadEnhancementsPage()
    {
        if (IsProfilesPanel) RefreshProfilesList();
        if (IsProcesses)
        {
            SafeProcesses.Clear();
            try
            {
                foreach (var item in ProcessPriorityAction.ListSafeTargets()) SafeProcesses.Add(item);
                ApplyProcessFilter();
            }
            catch (Exception e) { Status = ReportExport.Redact(e.Message); }
        }
        if (IsGpuRoute && DetectedGpuAdapters.Count == 0)
        {
            try
            {
                foreach (var a in GpuTelemetryProvider.DetectAdapters())
                    DetectedGpuAdapters.Add(new(a.Name, a.Vendor, a.Driver, a.Status, "Click 'Refresh GPU adapters' to query adapter-bound vendor sensors."));
                SelectedGpuAdapter = DetectedGpuAdapters.FirstOrDefault();
            }
            catch (Exception e) { Status = ReportExport.Redact(e.Message); }
        }
        if (IsBeforeAfterReport)
        {
            Reports.Clear();
            foreach (var r in Runtime.Journal.Reports()) Reports.Add(r);
            CompareCurrentReport = Reports.FirstOrDefault();
            CompareBaselineReport = Reports.Skip(1).FirstOrDefault() ?? CompareCurrentReport;
        }
        if (IsDebloat) RefreshDebloatExclusions();
        if (IsStartup)
        {
            StartupFolderItems.Clear();
            foreach (var item in Runtime.StartupFolder.ListItems().Where(i => !i.Protected)) StartupFolderItems.Add(item);
            SelectedStartupFolderItem = StartupFolderItems.FirstOrDefault();
        }
        if (IsSnapshotCenter) RefreshSnapshots();
        foreach (var name in new[] { nameof(IsProfilesPanel), nameof(IsProcesses), nameof(IsBeforeAfterReport), nameof(IsDebloat), nameof(IsSnapshotCenter), nameof(IsEmergencyRecovery), nameof(IsAutoGamingMode), nameof(IsCreatorRoute), nameof(IsWindowsServices), nameof(IsScheduledTasks), nameof(IsTrustCenter), nameof(IsGpuRoute), nameof(IsWindowsOptimization), nameof(IsWindowsUpdate), nameof(IsAudioDjRoute), nameof(IsCpuTurboDiagnostics), nameof(IsApplicationHealth), nameof(SelectedProfileSummary), nameof(SelectedGpuAdapterDetail), nameof(SelectedProcessDetail) }) Notify(name);
    }

    private void RefreshDebloatExclusions()
    {
        DebloatExclusions.Clear();
        foreach (var item in Runtime.Debloat.Exclusions()) DebloatExclusions.Add(item);
        SelectedDebloatExclusion = DebloatExclusions.FirstOrDefault();
    }

    private async Task ApplySelectedProfileAsync(CancellationToken token)
    {
        if (SelectedProfile is not {} profile) return;
        var summary = await Task.Run(() => PerformanceProfiles.PreviewAsync(profile, Runtime.Engine, token), token);
        if (summary.Conflicts.Count > 0) throw new HbxException(string.Join("\n", summary.Conflicts));
        if (summary.Previews.Count == 0)
        {
            Status = "No compatible changes available for this profile: " + string.Join("; ", summary.SkippedReasons);
            return;
        }
        var lines = summary.Previews.Select(p => $"• {p.ActionId}: {p.Before} → {p.Desired}");
        var skipped = summary.SkippedReasons.Count == 0 ? "" : "\n\nSkipped (unavailable/blocked):\n" + string.Join("\n", summary.SkippedReasons.Select(r => "• " + r));
        if (!Confirm($"Profile: {profile.Name}\n{profile.Description}\n\nPlanned changes ({summary.Previews.Count}):\n{string.Join("\n", lines)}{skipped}\n\nEvery change is backed up with DPAPI and can be rolled back together from Restore. No FPS gain is promised.\n\nApprove and apply this batch?", "Preview performance profile"))
            return;
        var result = await Task.Run(() => Runtime.Engine.ApplyBatchAsync(summary.Previews, true, null, token), token);
        Status = result.Summary;
        Detail = Json.Write(result);
        RefreshHistory();
    }

    private async Task RollbackSelectedSessionAsync(CancellationToken token)
    {
        if (SelectedChange is not {} change || string.IsNullOrWhiteSpace(change.Session)) return;
        var count = History.Count(c => c.Session == change.Session && c.Recoverable);
        if (!Confirm($"Roll back all {count} recoverable change(s) in batch session {change.Session}?\n\nExternal modifications are preserved and flagged as ConflictDetected.", "Confirm batch session rollback"))
            return;
        var result = await Task.Run(() => Runtime.Engine.RollbackSessionAsync(change.Session, true, token), token);
        Status = result.Summary;
        Detail = Json.Write(result);
        RefreshHistory();
    }

    public void ApplyResponsiveWidth(double width)
    {
        if (!double.IsFinite(width) || width <= 0) return;
        if (_windowWidth != width)
        {
            _windowWidth = width;
            Notify(nameof(IsMinimalTopbar));
            Notify(nameof(IsCompactDashboard));
            Notify(nameof(DashboardMetricColumns));
            Notify(nameof(DashboardQuickColumns));
        }
        IsNarrowLayout = width < 920;
        IsCompactTopbar = width < 980;
        var compact = width < 900;
        if (compact && !_sidebarCollapsed)
        {
            _sidebarCollapsed = true;
            Notify(nameof(SidebarCollapsed));
            Notify(nameof(SidebarWidth));
        }
    }
}
