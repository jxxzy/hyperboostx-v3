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
        _allActions=RegistryAction.CreateAll().Concat<ISystemAction>([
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
        ]).ToArray();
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
