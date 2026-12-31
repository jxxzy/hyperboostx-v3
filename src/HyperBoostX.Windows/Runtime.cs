using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed class WindowsProtector : IStateProtector
{
    private static readonly byte[] Entropy=System.Text.Encoding.UTF8.GetBytes("HyperBoostX.v3.Recovery.1");
    public byte[] Protect(byte[] data)=>ProtectedData.Protect(data,Entropy,DataProtectionScope.CurrentUser);
    public byte[] Unprotect(byte[] data)=>ProtectedData.Unprotect(data,Entropy,DataProtectionScope.CurrentUser);
}
public sealed class Runtime
{
    public Journal Journal {get;}
    public ActionEngine Engine {get;}
    public IFeatureWorkflow Workflow {get;}
    public Diagnostics Diagnostics {get;} = new();
    public DocumentStore Documents {get;}
    public ResearchExperiments Research {get;}
    public AutomationRules Automation {get;}
    public PerformanceProfiles Profiles {get;}
    public ConfigurationSnapshots Snapshots {get;}
    public DebloatPolicy Debloat {get;}
    public GameLibrary Games {get;}
    public GameSessions GamingSessions {get;}
    public Benchmarks Benchmarks {get;}
    public ExternalToolConfigStore ExternalTools {get;}
    public TempCleanupAction Cleanup {get;}
    public StartupFolderDisableAction StartupFolder {get;}
    public SecureScriptRunner Scripts {get;}
    private static readonly System.Net.Http.HttpClient ProviderHttp=BoundedHttp.CreateClient();
    public IAiProvider Ai {get;}=new NvidiaProvider(ProviderHttp);
    public Notifications Notifications {get;}
    public static bool IsPortableDirectory(string baseDirectory)=>
        !string.IsNullOrWhiteSpace(baseDirectory)&&File.Exists(Path.Combine(baseDirectory,"portable.mode"));
    public static string ResolveDefaultDataRoot(string? explicitRoot,string baseDirectory)
    {
        if(!string.IsNullOrWhiteSpace(explicitRoot))return Path.GetFullPath(explicitRoot);
        if(IsPortableDirectory(baseDirectory))return Path.GetFullPath(Path.Combine(baseDirectory,"PortableData"));
        return Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HyperBoostX","v3"));
    }
    public Runtime(string? dataRoot=null)
    {
        Journal=new Journal(ResolveDefaultDataRoot(dataRoot,AppContext.BaseDirectory),new WindowsProtector());
        Journal.Reconcile();
        using var identity=WindowsIdentity.GetCurrent();
        using var machine=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
        var owner=Json.Hash($"{identity.User?.Value}|{machine?.GetValue("MachineGuid")}");
        var isolatedTemp=dataRoot is not null?Path.Combine(Journal.Root,"IsolatedTemp"):null;
        var isolatedStartup=dataRoot is not null?Path.Combine(Journal.Root,"IsolatedStartup"):null;
        Cleanup=new TempCleanupAction(isolatedTemp is not null&&Directory.Exists(isolatedTemp)?isolatedTemp:Path.GetTempPath(),Journal.Root);
        StartupFolder=new StartupFolderDisableAction(isolatedStartup is not null&&Directory.Exists(isolatedStartup)?isolatedStartup:Environment.GetFolderPath(Environment.SpecialFolder.Startup),Journal.Root);
        Documents=new DocumentStore(Journal,new WindowsProtector());Research=new ResearchExperiments(Documents);Automation=new AutomationRules(Documents);Profiles=new PerformanceProfiles(Documents);Snapshots=new ConfigurationSnapshots(Documents);Debloat=new DebloatPolicy(Documents);Games=new GameLibrary(Documents);
        Benchmarks=new Benchmarks(Documents);
        ExternalTools=new ExternalToolConfigStore(Documents);
        Notifications=new Notifications(Documents,ProviderHttp);
        Scripts=new SecureScriptRunner(defaultEvidenceRoot:Journal.Root,journal:Journal);
        var actionList=RegistryAction.CreateAll().Cast<ISystemAction>().Concat([
            new PowerAction(),new StartupDisableAction(),StartupFolder,Cleanup,new DnsProfileAction(),
            new ProcessPriorityAction(),new ProcessAffinityAction(),
            new WindowsServiceAction(true),new WindowsServiceAction(false),new WindowsServiceRestartAction(),new WindowsServiceStartupAction(),
            new WindowsScheduledTaskAction(true),new WindowsScheduledTaskAction(false),new WindowsScheduledTaskRunAction(),new WindowsScheduledTaskRestoreXmlAction(Journal.Root),
            new UserGpuPreferenceAction(),new AudioDuckingAction(true),new AudioDuckingAction(false),
            new CpuPowerPolicyAction(CpuPowerPolicyAction.SettingKind.MinProcessorState),
            new CpuPowerPolicyAction(CpuPowerPolicyAction.SettingKind.MaxProcessorState),
            new CpuPowerPolicyAction(CpuPowerPolicyAction.SettingKind.ProcessorBoostMode),
            new DuplicateQuarantineAction(Journal.Root),
            new DnsCacheFlushAction(),
            new ProcessWorkingSetTrimAction(),
            new JournalOrphanCleanupAction(Journal),
            new ApplicationSnapshotCreateAction(Snapshots),
            new BackupSnapshotRestoreAction(Journal,Snapshots),
            new ApplicationConfigRepairAction(Journal),
            new DebloatExclusionToggleAction(Debloat),
            new MemoryGuardPolicyAction(Journal),
            new SettingsPreferencesAction(Journal),
            new NotificationMarkReadAction(Notifications),
            new NotificationRuleApplyAction(Notifications),
            new TrustIntegrityAuditRepairAction(Journal,Scripts),
            new HardwarePowerPolicyAction(HardwarePowerPolicyAction.SettingKind.PcieAspm),
            new HardwarePowerPolicyAction(HardwarePowerPolicyAction.SettingKind.UsbSelectiveSuspend),
            new DriverInventorySnapshotAction(Journal),
            new ServiceStateSnapshotAction(Journal),
            new ScheduledTaskXmlBackupAction(Journal),
            new AppMetadataBackupAction(Journal,Debloat),
            new WindowsUpdateBaselineAction(Journal),
            new WindowsUpdateActiveHoursAction(),
            new OptionalFeatureAction(true,Journal.Root),
            new OptionalFeatureAction(false,Journal.Root),
            new SmartScanApplyRecommendedAction(),
            new ScoreOptimizeProfileAction(),
            new AiProviderConfigAction(Journal),
            new OverlayConflictMitigationAction(),
            new HardwareInventorySnapshotAction(Journal),
            new WindowsDeviceToggleAction(),
            new RgbConflictPolicyAction(Documents),
            new MsiSafePresetAction(),
            new SecuritySafeRemediationAction(),
            new LcdGuardPolicyAction(Journal),
            new WebcamPrivacyPolicyAction(Documents),
            new UpdateChannelPolicyAction(Journal),
            new DriveOptimizeAction(Journal)
        ]).ToList();

        async Task<DiagnosticReport> AiRecommendationEvidence(CancellationToken token)
        {
            var scan=await Diagnostics.ScanSmartAsync("Full",token).ConfigureAwait(false);
            var advice=LocalAiGatewayProvider.BuiltInAdvisor(scan,"Generate a measured, offline recommendation.",actionList.Select(a=>a.Info).ToArray());
            return new DiagnosticReport("AI Recommendation",DateTimeOffset.UtcNow,
            [
                new("Source",advice.Source,"LocalAiGatewayProvider.BuiltInAdvisor","Direct","Available"),
                new("Explanation",advice.Explanation,"LocalAiGatewayProvider.BuiltInAdvisor","Measured","Available"),
                new("Suggested registered ActionIds",advice.ActionIds.Count==0?"None":string.Join(", ",advice.ActionIds),"ActionEngine allowlist","Direct","Available"),
                new("Scan evidence",$"{scan.Facts.Count} observation(s), {scan.Findings.Count} finding(s)",scan.Center,"Measured","Available")
            ],scan.Findings);
        }

        async Task<DiagnosticReport> RepairSystemEvidence(CancellationToken token)
        {
            var plan=await SystemManagementProviders.RunRepairDiagnosticPlanAsync(token).ConfigureAwait(false);
            return plan.Report with { Center="Repair System Diagnosis" };
        }

        Task<DiagnosticReport> RestoreTransactionSelection(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var recoverable=Journal.History(200).Count(c=>c.Recoverable);
            var snapshots=Snapshots.List().Count;
            return Task.FromResult(new DiagnosticReport("Restore Transaction Selection",DateTimeOffset.UtcNow,
            [
                new("Recoverable journal transactions",recoverable.ToString(),"Journal.History","Measured","Available"),
                new("Saved configuration snapshots",snapshots.ToString(),"ConfigurationSnapshots","Measured","Available"),
                new("Rollback policy","External drift is detected and preserved; no blind overwrite.","ActionEngine.RollbackAsync","Guidance","Available")
            ],[]));
        }

        Task<DiagnosticReport> ReportBeforeAfterEvidence(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var reports=Journal.Reports(100);
            if(reports.Count>=2)return Task.FromResult(ReportExport.Compare(reports[1],reports[0]) with { Center="Before / After Report" });
            return Task.FromResult(new DiagnosticReport("Before / After Report",DateTimeOffset.UtcNow,
            [new("Saved reports available",reports.Count.ToString(),"Journal.Reports","Measured",reports.Count>0?"Available":"Unavailable"),
             new("Comparison readiness","Two saved reports are required for a side-by-side comparison.","ReportExport.Compare","Guidance","Available")],[]));
        }

        var reportActionInfo=new ActionInfo(
            "report.before_after.compare","Compare before/after reports","Reports",
            "Compares the two newest saved reports with changed/unchanged observations and explicit non-causation wording.",
            "Current user · local report evidence","Low · removable evidence","Immediate","ReportExport.Compare + Journal.Reports");

        var diagnosticActions=new ISystemAction[]
        {
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "ai.recommendation.generate","Generate AI recommendation evidence","AI Center",
                "Runs the free built-in offline advisor over a real Smart Scan and records suggested registered ActionIds. It never applies a Windows change.",
                "Current user · local evidence","Low · removable evidence","Immediate","Smart Scan + LocalAiGatewayProvider.BuiltInAdvisor"),AiRecommendationEvidence),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "gpu.driver.health.scan","Scan GPU driver health","GPU",
                "Captures real Win32 PnP driver health facts, status, signing and official support links into removable evidence.",
                "Current user · read-only provider","Low · removable evidence","Immediate","Win32_PnPSignedDriver + AdvancedDiagnostics"),AdvancedDiagnostics.ScanDriverHealthAsync),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "process.telemetry.scan","Capture process telemetry evidence","Processes",
                "Captures bounded per-process CPU, working-set, session and protection observations through native process providers. It never terminates or reconfigures a process.",
                "Current user · read-only provider","Low · removable evidence","Immediate","RouteDiagnostics.ScanProcessManagerAsync + Win32_Process"),token=>RouteDiagnostics.ScanProcessManagerAsync(this,token)),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "process.tree.scan","Capture process tree evidence","Processes",
                "Captures the native parent-child process tree, child counts, thread/handle facts and protected-process markers into removable evidence.",
                "Current user · read-only provider","Low · removable evidence","Immediate","NativeProcessInspector (Win32_Process)"),NativeProcessInspector.ScanProcessTreeAsync),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "gpu.inventory.scan","Capture GPU inventory evidence","GPU",
                "Captures adapter-bound NVIDIA/AMD/Intel detection, DXGI video-memory facts, driver metadata and explicit provider availability into removable evidence.",
                "Current user · read-only provider","Low · removable evidence","Immediate","RouteDiagnostics.ScanGpuCenterAsync + DXGI/WMI"),token=>RouteDiagnostics.ScanGpuCenterAsync(this,token)),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "storage.center.scan","Capture storage inventory evidence","Storage",
                "Captures physical disks, volumes, free-space, reliability and TRIM observations into removable evidence without deleting files or changing storage policy.",
                "Current user · read-only provider","Low · removable evidence","Immediate","RouteDiagnostics.ScanStorageCenterAsync + DriveDiagnostics"),token=>RouteDiagnostics.ScanStorageCenterAsync(this,token)),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "windows.service.inventory.scan","Capture Windows service inventory evidence","Windows",
                "Captures bounded service state, startup mode, dependencies and protected-target classification into removable evidence; it does not start or stop services.",
                "Current user · read-only provider","Low · removable evidence","Immediate","AdvancedDiagnostics.ScanWindowsServicesOnlyAsync"),AdvancedDiagnostics.ScanWindowsServicesOnlyAsync),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "windows.task.inventory.scan","Capture scheduled task inventory evidence","Windows",
                "Captures bounded Task Scheduler inventory, trigger summaries and last-result observations into removable evidence; it does not run or disable tasks.",
                "Current user · read-only provider","Low · removable evidence","Immediate","AdvancedDiagnostics.ScanScheduledTasksOnlyAsync"),AdvancedDiagnostics.ScanScheduledTasksOnlyAsync),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "startup.autorun.scan","Scan Windows autorun sources","Startup",
                "Captures the bounded Startup Manager inventory (Run keys, Startup folders, services, tasks and boot observations) with explicit provider coverage.",
                "Current user · read-only provider","Low · removable evidence","Immediate","Diagnostics.StartupEntries + BootDiagnostics + WMI"),token=>RouteDiagnostics.ScanStartupManagerAsync(this,token)),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "boot.timeline.analyze","Analyze boot timeline evidence","Startup",
                "Captures Windows Diagnostics-Performance boot history and service dependency evidence without changing boot configuration.",
                "Current user · read-only provider","Low · removable evidence","Immediate","Diagnostics-Performance Event Log + Win32_Service"),BootDiagnostics.ScanAsync),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "repair.system.diagnose","Diagnose Windows repair state","Repair",
                "Runs the bounded repair diagnosis plan: servicing services, CBS tail correlation, pending restart indicators and recent system errors. It does not repair Windows.",
                "Current user · read-only diagnosis","Low · removable evidence","Immediate","SystemManagementProviders.RunRepairDiagnosticPlanAsync"),RepairSystemEvidence),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "network.diagnostics.scan","Scan network diagnostics","Network",
                "Captures adapter, IP, DNS, Wi-Fi and bounded network observations. It does not flush, reset, or reconfigure the network.",
                "Current user · read-only provider","Low · removable evidence","Immediate","RouteDiagnostics.ScanNetworkCenterAsync + NativeNetworkSuite"),token=>RouteDiagnostics.ScanNetworkCenterAsync(this,token)),
            new DiagnosticEvidenceAction(Journal,new ActionInfo(
                "restore.transaction.select","Select recoverable transaction evidence","Restore",
                "Lists recoverable journal transactions and snapshot readiness for user review. Selection itself does not restore Windows state.",
                "Current user · local journal evidence","Low · removable evidence","Immediate","Journal.History + ConfigurationSnapshots"),RestoreTransactionSelection),
            new DiagnosticEvidenceAction(Journal,reportActionInfo,ReportBeforeAfterEvidence)
        };
        actionList.AddRange(diagnosticActions);

        var actionById=actionList.ToDictionary(a=>a.Info.Id,StringComparer.Ordinal);
        actionList.Add(new AliasedSystemAction(actionById["graphics.gpu_preference.set"],new ActionInfo(
            "gpu.performance.policy.apply","Apply GPU performance policy","GPU",
            "Applies a reversible Windows per-application GPU preference through UserGpuPreferences. It does not claim vendor-specific driver or fan control.",
            "Current user · selected local executable","Low · reversible","Restart target application","Windows DirectX UserGpuPreferences (HKCU)")));
        actionList.Add(new AliasedSystemAction(actionById["startup.current_user.disable"],new ActionInfo(
            "startup.autorun.disable","Disable selected autorun entry","Startup",
            "Disables one validated HKCU Run entry through the shared Startup action. Other autorun sources remain visible as read-only evidence until a provider is qualified.",
            "Current user · HKCU Run","Medium · reversible","Next sign-in","StartupDisableAction + HKCU Run")));
        actionList.Add(new AliasedSystemAction(actionById["backup.snapshot.restore"],new ActionInfo(
            "restore.transaction.rollback","Rollback selected configuration transaction","Restore",
            "Restores a selected HyperBoostX configuration snapshot through the shared backup, read-back verification, drift detection and rollback lifecycle.",
            "Current user · HKCU preferences","Low · reversible restore","Immediate","BackupSnapshotRestoreAction + ConfigurationSnapshots")));
        actionList.Add(new AiRecommendationApplySelectedAction(id=>actionList.FirstOrDefault(a=>string.Equals(a.Info.Id,id,StringComparison.Ordinal))));
        actionList.Add(new VendorProfileAction(Journal));
        _allActions=actionList.ToArray();
        _owner=owner;
        Engine=new ActionEngine(_allActions,Journal,new SafetyGuard(EnvironmentBlock),owner);
        Workflow=new ActionEngineFeatureWorkflow(Engine,Journal);
        GamingSessions=new GameSessions(Engine,Journal,Documents);
    }
    private readonly IReadOnlyList<ISystemAction> _allActions;
    private readonly string _owner;

    /// <summary>
    /// Least-privilege ActionEngine for the elevated worker: exposes ONLY typed actions where
    /// RequiresElevation == true (DNS profile, Windows Services, Scheduled Tasks). Zero current-user actions.
    /// </summary>
    public ActionEngine CreateElevatedOnlyEngine() =>
        new(_allActions.Where(a => a.Info.RequiresElevation).ToArray(), Journal, new SafetyGuard(EnvironmentBlock), _owner);
    public static string? EnvironmentBlock()
    {
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,19045))return "HBX-COMPAT-0001: Changes require Windows build 19045 or newer.";
        if(GetSystemMetrics(67)!=0)return "HBX-SAFE-0003: Safe Mode allows diagnostics and recovery only.";
        if(GetSystemMetrics(0x1000)!=0)return "HBX-SAFE-0004: Changes are blocked in Remote Desktop sessions.";
        if(!string.Equals(Environment.UserDomainName,Environment.MachineName,StringComparison.OrdinalIgnoreCase))return "HBX-SAFE-0005: Managed domain detected. Organization settings must be reviewed by your administrator.";
        using var mdm=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Provisioning\OMADM\Accounts");
        if(mdm?.SubKeyCount>0)return "HBX-SAFE-0006: Device management enrollment detected. Configuration changes are blocked.";
        return null;
    }
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
}
