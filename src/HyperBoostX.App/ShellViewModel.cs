using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Shell;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Microsoft.Win32;

namespace HyperBoostX.App;

public sealed class Command(Action execute,Func<bool>? can=null):ICommand
{
    public static Action<Exception>? UnhandledException { get; set; }
    public bool CanExecute(object? parameter)=>can?.Invoke()??true;
    public void Execute(object? parameter)
    {
        try{execute();}
        catch(Exception ex) when (UnhandledException is {} handler){handler(ex);}
    }
    public event EventHandler? CanExecuteChanged{add{CommandManager.RequerySuggested+=value;}remove{CommandManager.RequerySuggested-=value;}}
}
public sealed class ParameterCommand<T>(Action<T?> execute,Func<T?,bool>? can=null):ICommand
{
    public bool CanExecute(object? parameter)=>can?.Invoke(parameter is T typed?typed:default)??true;
    public void Execute(object? parameter)
    {
        try{execute(parameter is T typed?typed:default);}
        catch(Exception ex) when (Command.UnhandledException is {} handler){handler(ex);}
    }
    public event EventHandler? CanExecuteChanged{add{CommandManager.RequerySuggested+=value;}remove{CommandManager.RequerySuggested-=value;}}
}
public sealed partial class ShellViewModel:INotifyPropertyChanged
{
    public Runtime Runtime {get;}
    private CancellationTokenSource? _cts;
    private DiagnosticReport? _report;
    private DiagnosticReport? _pageReport;
    private bool _busy;
    private string _status="";
    private string _search="";
    private string _factFilter="";
    private Navigation? _selected;
    private bool _sidebarCollapsed;
    private bool _reducedMotion;
    private bool _isNarrowLayout;
    private bool _isCompactTopbar;
    private double _windowWidth = 1440;
    private bool _showAllFeatures;
    private readonly Dictionary<string,DiagnosticReport> _routeReportCache=new(StringComparer.Ordinal);
    private ActionInfo? _selectedAction;
    private Fact? _selectedFact;
    private PowerPlan? _selectedPlan;
    private StartupEntry? _selectedStartup;
    private Change? _selectedChange;
    private Handoff? _selectedHandoff;
    private SafeTestRun? _selectedTestRun;
    private SafeTestResult? _selectedTestResult;
    private string _theme;
    private string _goal;
    private string _mode;
    private string _language;
    private string _host="1.1.1.1";
    private string _detail="";
    private string _fileAnalysisRoot="";
    private string _fileAnalysisExclusions="*.tmp, node_modules, .git";
    private string _memoryGuardExclusions="";
    private bool _isSafeRecoveryMode;
    private long _minimumLargeFileMiB=100;
    private string _fileAnalysisProgress="Pilih folder lokal untuk dianalisis. Tidak ada file yang diubah.";
    private string _appLoadExecutable="";
    private double _lcdCpuThreshold=2;
    private long _lcdMemoryThresholdMiB=300;
    private bool _lcdGamingOnly=true;
    private string _networkProfileMode="Balanced";
    private DnsAdapterOption? _selectedDnsAdapter;
    private string _selectedDnsPreset="automatic";
    private readonly List<string> _backStack=[];
    private readonly List<string> _forwardStack=[];
    private bool _isHistoryNavigating;
    private const int MaxNavHistory=50;
    private string _historySearch="";
    private string _smartScanScope="Full";
    private string _actionFilter="";
    public IReadOnlyList<string> SmartScanScopes=>Diagnostics.SmartScanScopes;
    public string SmartScanScope{get=>_smartScanScope;set{_smartScanScope=Diagnostics.SmartScanScopes.Contains(value,StringComparer.Ordinal)?value:"Full";Notify();}}
    public bool IsSmartScan=>Title=="Smart Scan";
    public string ActionFilter{get=>_actionFilter;set{if(_actionFilter==value)return;_actionFilter=value??"";Notify();ActionsView.Refresh();if(SelectedAction is {} act&&!MatchesAction(act))SelectedAction=ActionsView.Cast<ActionInfo>().FirstOrDefault();}}
    public ICollectionView ActionsView {get;}
    public static IReadOnlyList<Navigation> AllNavigation {get;}=FeatureRouteCatalog.All;
    public ObservableCollection<Navigation> Navigation {get;}=new(AllNavigation);
    public ObservableCollection<Navigation> SidebarNavigation {get;}=new(FeatureContractRegistry.PrimaryWorkspaceRoutes.Select(name=>AllNavigation.First(n=>n.Name==name)));
    public ICollectionView NavigationView {get;}
    public ICollectionView SidebarNavigationView {get;}
    public IReadOnlyList<Navigation> WorkspaceSubRoutes {get;private set;}=[];
    private Navigation? _selectedWorkspaceSubRoute;
    public Navigation? SelectedWorkspaceSubRoute
    {
        get=>_selectedWorkspaceSubRoute;
        set{if(value!=null&&value!=Selected)Selected=value;}
    }
    public Navigation? SidebarSelectedRoute
    {
        get
        {
            if(Selected is not null&&SidebarNavigation.Contains(Selected))return Selected;
            if(_search.Trim().Length>0)return null;
            var matched=SidebarNavigation.FirstOrDefault(n=>string.Equals(FeatureContractRegistry.WorkspaceFor(n.Name),ActiveWorkspace,StringComparison.Ordinal));
            if(matched is not null)return matched;
            if(ActiveWorkspace=="Optimize")return SidebarNavigation.FirstOrDefault(n=>n.Name=="One Click Boost");
            return SidebarNavigation.FirstOrDefault();
        }
        set{if(value!=null&&value!=Selected)Selected=value;}
    }
    public bool ShowAllFeatures
    {
        get=>_showAllFeatures;
        set
        {
            if(_showAllFeatures==value)return;
            _showAllFeatures=value;
            Runtime.Journal.SetSetting("show-all-features",value.ToString());
            Notify();Notify(nameof(SidebarModeLabel));
            RebuildSidebarNavigation();
        }
    }
    public string SidebarModeLabel=>Localization[ShowAllFeatures?"SidebarModeAll73":"SidebarMode8Workspaces"];
    public string ActiveWorkspace=>FeatureContractRegistry.WorkspaceFor(Title);
    public string LocalizedActiveWorkspace=>ActiveWorkspace switch
    {
        "Dashboard"=>Localization["WorkspaceDisplayDashboard"],
        "Optimize"=>Localization["WorkspaceDisplayOptimize"],
        "Gaming & Frame Time"=>Localization["WorkspaceDisplayGaming"],
        "Hardware"=>Localization["WorkspaceDisplayHardware"],
        "Network"=>Localization["WorkspaceDisplayNetwork"],
        "Storage & Cleanup"=>Localization["WorkspaceDisplayStorage"],
        "Privacy, Startup & System"=>Localization["WorkspaceDisplaySystem"],
        "Creator, Recovery & Settings"=>Localization["WorkspaceDisplayCreator"],
        _=>ActiveWorkspace
    };
    public RouteActionMetadata CurrentRouteActionMeta=>FeatureContractRegistry.ActionMetadataFor(Title);
    public string PrimaryActionLabel=>CurrentRouteActionMeta.PrimaryAction;
    public string RouteActionMetaSummary
    {
        get
        {
            var m=CurrentRouteActionMeta;
            var caps=new List<string>();
            if(m.ActionCount>0)caps.Add(string.Format(Localization[m.ActionCount==1?"MetaActionSingular":"MetaActionPlural"],m.ActionCount));
            if(m.SupportsPreview)caps.Add(Localization["PrimaryPreview"]);
            if(m.SupportsVerification)caps.Add(Localization["PrimaryVerify"]);
            if(m.SupportsRollback)caps.Add(Localization["PrimaryRollback"]);
            if(caps.Count==0)caps.Add(Localization["MetaReadOnlyDiagnostic"]);
            caps.Add(Localization["ExportEvidence"]);
            return $"{LocalizedActiveWorkspace} · " + string.Join(" · ",caps);
        }
    }
    public ObservableCollection<Fact> Facts {get;}=[];
    public ICollectionView FactsView {get;}
    public ObservableCollection<Finding> Findings {get;}=[];
    public ObservableCollection<ActionInfo> Actions {get;}=[];
    public ObservableCollection<PowerPlan> Plans {get;}=[];
    public ObservableCollection<StartupEntry> StartupItems {get;}=[];
    public ObservableCollection<Change> History {get;}=[];
    public ICollectionView HistoryView {get;}
    public string HistorySearch{get=>_historySearch;set{if(_historySearch==value)return;_historySearch=value??"";Notify();HistoryView.Refresh();}}
    public bool CanGoBack=>!Busy&&_backStack.Count>0;
    public bool CanGoForward=>!Busy&&_forwardStack.Count>0;
    public TaskbarItemProgressState TaskbarProgressState=>Busy?TaskbarItemProgressState.Indeterminate:TaskbarItemProgressState.None;
    public bool LoadingProgressIndeterminate=>Busy&&!ReducedMotion;
    public bool IsPortableMode=>Runtime.IsPortableDirectory(AppContext.BaseDirectory);
    public string DeploymentModeLabel=>Localization[IsPortableMode?"DeploymentModePortable":"DeploymentModeInstalled"];
    public string FormatFriendlyActionName(string actionId)
    {
        if(string.IsNullOrWhiteSpace(actionId))return "";
        var found=Runtime.Engine.Actions.FirstOrDefault(a=>string.Equals(a.Id,actionId,StringComparison.OrdinalIgnoreCase));
        if(found is not null)return Expert?$"{found.Name} ({actionId})":found.Name;
        var humanized=HumanizeActionId(actionId);
        return Expert&&!string.Equals(humanized,actionId,StringComparison.Ordinal)?$"{humanized} ({actionId})":humanized;
    }
    public static string HumanizeActionId(string actionId)
    {
        if(string.IsNullOrWhiteSpace(actionId))return "";
        var parts=actionId.Replace('_','.').Split('.',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(parts.Length==0)return actionId;
        return string.Join(" ",parts.Select(p=>char.ToUpperInvariant(p[0])+p[1..]));
    }
    private bool MatchesHistory(object item)
    {
        if(item is not Change c)return false;
        var q=_historySearch.Trim();
        if(q.Length==0)return true;
        return (c.ActionId+" "+FormatFriendlyActionName(c.ActionId)+" "+c.Status+" "+c.Target+" "+c.Message).Contains(q,StringComparison.OrdinalIgnoreCase);
    }
    public ObservableCollection<DiagnosticReport> Reports {get;}=[];
    public ObservableCollection<SafeTestRun> TestRuns {get;}=[];
    public ObservableCollection<SafeTestResult> TestResults {get;}=[];
    public ObservableCollection<DuplicateFileGroup> DuplicateGroups {get;}=[];
    public ObservableCollection<FileAnalysisEntry> LargeFiles {get;}=[];
    public ObservableCollection<FileAnalysisIssue> FileAnalysisIssues {get;}=[];
    public ObservableCollection<DnsAdapterOption> DnsAdapters {get;}=[];
    public DiagnosticReport? SelectedReport{get=>_report;set{if(value==null)return;Show(value);Notify();}}
    public ObservableCollection<Handoff> Tools {get;}=[];
    public LocalizationService Localization {get;}
    public IReadOnlyList<LanguageOption> LanguageOptions=>LocalizationService.Languages;
    public string[] Themes {get;}=["Dark","Light"];
    public string[] Goals {get;}=["Everyday","Gaming","Streaming","Music Production","Video Editing","Battery Life","Troubleshooting"];
    public string[] Modes {get;}=["Beginner","Advanced","Expert"];
    public string Theme{get=>_theme;set{_theme=value;Runtime.Journal.SetSetting("theme",value);App.SetTheme(value);Notify();}}
    public string Goal{get=>_goal;set{_goal=value;Runtime.Journal.SetSetting("goal",value);Notify();}}
    public string Mode{get=>_mode;set{_mode=value;Runtime.Journal.SetSetting("mode",value);if(value!="Expert"&&_activeRouteTab=="Technical")ActiveRouteTab="Workspace";Notify();Notify(nameof(Expert));Notify(nameof(CurrentRoutePrimaryActionIdDisplay));Notify(nameof(CurrentRouteProviderDisplay));HistoryView.Refresh();RefreshPrototypeRouteCards();RefreshIdleRouteWorkflowStatus();}}
    public bool ReducedMotion{get=>_reducedMotion;set{if(_reducedMotion==value)return;_reducedMotion=value;Runtime.Journal.SetSetting("reduced-motion",value.ToString());Notify();Notify(nameof(LoadingProgressIndeterminate));}}
    public bool IsNarrowLayout{get=>_isNarrowLayout;private set{if(_isNarrowLayout==value)return;_isNarrowLayout=value;Notify();Notify(nameof(ShowRightContextRail));Notify(nameof(ShowBottomContextRail));}}
    public int RegisteredActionCount => Runtime.Engine.Actions.Count;
    public string ReversibleActionSummary
    {
        get
        {
            var actions = Runtime.Engine.Actions;
            return $"{actions.Count(a => a.Reversible)}/{actions.Count}";
        }
    }
    public bool IsMinimalTopbar => _windowWidth < 650;
    public bool IsCompactDashboard => _windowWidth < 800;
    public int DashboardMetricColumns => _windowWidth < 600 ? 1 : _windowWidth < 1100 ? 2 : 4;
    public int DashboardQuickColumns => _windowWidth < 600 ? 1 : _windowWidth < 1000 ? 2 : 3;
    public bool IsCompactTopbar{get=>_isCompactTopbar;private set{if(_isCompactTopbar==value)return;_isCompactTopbar=value;Notify();}}
    public string Language
    {
        get=>_language;
        set
        {
            var wasReady=string.Equals(_status,Localization["ReadyStatus"],StringComparison.Ordinal);
            Localization.SetLanguage(value);
            _language=Localization.Language;
            Runtime.Journal.SetSetting("language",_language);
            Notify();
            if(wasReady)Status=Localization["ReadyStatus"];
            RefreshIdleRouteWorkflowStatus();
            RefreshPrototypeRouteCards();
            SidebarNavigationView.Refresh();
            NavigationView.Refresh();
            foreach(var name in new[]{nameof(RouteStatus),nameof(LocalizedTitle),nameof(LocalizedSubtitle),nameof(LocalizedRouteDetail),nameof(LocalizedRouteFeatures),nameof(LocalizedBreadcrumb),nameof(SafeRecoveryModeLabel),nameof(SelectedRouteExternalToolFormatsSummary),nameof(SidebarModeLabel),nameof(RouteBehaviorBadge),nameof(RouteSubfeatureBreakdown),nameof(RouteActionMetaSummary),nameof(RouteWorkflowStatus),nameof(HostCapabilityBadge),nameof(WorkflowStateBadge),nameof(ActiveWorkflowClassBadge),nameof(SafetyStatus),nameof(SafetyDetail),nameof(ActionDescription),nameof(ObservationSummary),nameof(FactDetails),nameof(LiveCpu),nameof(LiveMemory),nameof(LiveGpuValue),nameof(LiveGpuDetail),nameof(LiveVramCaption),nameof(LiveGpuTempCaption),nameof(LiveCpuTempCaption),nameof(LiveNetwork),nameof(LiveUptime),nameof(UptimeText),nameof(TelemetryStatus),nameof(LiveScoreSubtitle),nameof(CurrentRouteGroupEyebrow),nameof(CurrentRouteCapabilityCount),nameof(CurrentRouteProviderDisplay),nameof(CurrentRoutePrimaryActionIdDisplay),nameof(CurrentRouteRollbackDisplay),nameof(DeploymentModeLabel),nameof(LocalizedActiveWorkspace),nameof(PrerequisiteSummary),nameof(PrerequisiteResolutionText)})Notify(name);
            WorkspaceSubRoutes=FeatureContractRegistry.RoutesInWorkspace(ActiveWorkspace).ToArray();
            _selectedWorkspaceSubRoute=null;
            Notify(nameof(WorkspaceSubRoutes));
            Notify(nameof(SelectedWorkspaceSubRoute));
            _selectedWorkspaceSubRoute=Selected;
            Notify(nameof(SelectedWorkspaceSubRoute));
            HistoryView.Refresh();
        }
    }
    public bool Expert=>Mode=="Expert";
    public string Host{get=>_host;set{_host=value;Notify();}}
    public bool Busy{get=>_busy;private set{_busy=value;Notify();Notify(nameof(TaskbarProgressState));Notify(nameof(LoadingProgressIndeterminate));Notify(nameof(CanGoBack));Notify(nameof(CanGoForward));CommandManager.InvalidateRequerySuggested();}}
    public string Status{get=>_status;set{_status=value;Notify();}}
    public string Detail{get=>_detail;set{_detail=value;Notify();Notify(nameof(HasDetail));}}
    public bool SidebarCollapsed{get=>_sidebarCollapsed;private set{if(_sidebarCollapsed==value)return;_sidebarCollapsed=value;Runtime.Journal.SetSetting("sidebar-collapsed",value.ToString());Notify();Notify(nameof(SidebarWidth));}}
    public GridLength SidebarWidth=>new(SidebarCollapsed?64:256);
    public string SurfaceTitle=>FeatureRouteCatalog.BindingFor(Title).Surface;
    public NativeRouteBinding RouteBinding=>FeatureRouteCatalog.BindingFor(Title);
    public string RouteStatus=>Localization[RouteBinding.Support switch{RouteSupport.Implemented=>"ImplementedStatus",RouteSupport.Limited=>"LimitedStatus",_=>"UnavailableStatus"}];
    public string RouteBehaviorBadge
    {
        get
        {
            var contract=FeatureContractRegistry.For(Title);
            return Localization[contract.HonestStatus switch
            {
                HonestFeatureStatus.REVERSIBLE_WORKFLOW=>"BadgeReversibleAction",
                HonestFeatureStatus.COMPLETE_WORKFLOW=>"BadgeCompleteWorkflow",
                HonestFeatureStatus.REAL_ACTION=>"BadgeRealAction",
                HonestFeatureStatus.REAL_ANALYSIS=>"BadgeRealAnalysis",
                HonestFeatureStatus.REAL_READ_ONLY=>"BadgeReadOnly",
                HonestFeatureStatus.IMPORTED_EVIDENCE_ONLY=>"BadgeExternalImporter",
                HonestFeatureStatus.OFFICIAL_HANDOFF_ONLY=>"BadgeOfficialHandoff",
                HonestFeatureStatus.LICENSE_REQUIRED=>"BadgeLicenseRequired",
                HonestFeatureStatus.CONFIGURATION_REQUIRED=>"BadgeConfigRequired",
                HonestFeatureStatus.HARDWARE_UNAVAILABLE=>"BadgeHardwareUnavailable",
                HonestFeatureStatus.EXTERNAL_QUALIFICATION_REQUIRED=>"BadgeLimitedRequiresQual",
                _=>"BadgeUnavailable"
            }];
        }
    }
    public string RouteSubfeatureBreakdown
    {
        get
        {
            var contract=FeatureContractRegistry.For(Title);
            var groups=contract.Subfeatures
                .GroupBy(s=>s.HonestStatus)
                .OrderByDescending(g=>g.Count())
                .Select(g=>$"{g.Count()} {FormatHonestBadge(g.Key)}");
            return string.Join(" · ",groups);
        }
    }
    private string FormatHonestBadge(HonestFeatureStatus status)=>Localization[status switch
    {
        HonestFeatureStatus.REVERSIBLE_WORKFLOW=>"BadgeReversibleAction",
        HonestFeatureStatus.COMPLETE_WORKFLOW=>"BadgeCompleteWorkflow",
        HonestFeatureStatus.REAL_ACTION=>"BadgeRealAction",
        HonestFeatureStatus.REAL_ANALYSIS=>"BadgeRealAnalysis",
        HonestFeatureStatus.REAL_READ_ONLY=>"BadgeReadOnly",
        HonestFeatureStatus.IMPORTED_EVIDENCE_ONLY=>"BadgeExternalImporter",
        HonestFeatureStatus.OFFICIAL_HANDOFF_ONLY=>"BadgeOfficialHandoff",
        HonestFeatureStatus.LICENSE_REQUIRED=>"BadgeLicenseRequired",
        HonestFeatureStatus.CONFIGURATION_REQUIRED=>"BadgeConfigRequired",
        HonestFeatureStatus.HARDWARE_UNAVAILABLE=>"BadgeHardwareUnavailable",
        HonestFeatureStatus.EXTERNAL_QUALIFICATION_REQUIRED=>"BadgeRequiresQualification",
        _=>"BadgeUnavailable"
    }];
    public bool IsSafeRecoveryMode{get=>_isSafeRecoveryMode;private set{if(_isSafeRecoveryMode==value)return;_isSafeRecoveryMode=value;Notify();Notify(nameof(SafeRecoveryModeLabel));}}
    public string SafeRecoveryModeLabel=>IsSafeRecoveryMode?Localization["SafeRecoveryActive"]:Localization["SafeRecoveryStandard"];
    public void EnterSafeRecoveryMode()
    {
        IsSafeRecoveryMode=true;
        Runtime.Automation.EmergencyStop();
        SyncAutomationTimerState();
        Navigate("Emergency Recovery");
        Status=Localization["SafeRecoveryActivatedStatus"];
    }
    public bool IsRouteLimited=>RouteBinding.Support!=RouteSupport.Implemented;
    public string RouteDetail=>RouteBinding.Detail;
    public string LocalizedRouteDetail=>Localization.RouteDetail(Title,RouteDetail);
    public string FeatureId=>Selected?.FeatureId??"";
    public IReadOnlyList<string> RouteFeatures=>Selected?.Features??[];
    public IReadOnlyList<string> LocalizedRouteFeatures=>RouteFeatures.Select(Localization.FeatureChip).ToArray();
    public string Breadcrumb=>Selected is {} page?$"HYPERBOOSTX / {page.Group}":"HYPERBOOSTX / COMMAND CENTER";
    public string LocalizedBreadcrumb=>Selected is {} page?$"HYPERBOOSTX / {Localization.GroupName(page.Group)}":$"HYPERBOOSTX / {Localization.GroupName("COMMAND CENTER")}";
    public string SelectedRouteExternalToolFormatsSummary=>SelectedRouteExternalTool is {} tool?string.Format(Localization["SupportedFormatsFormat"],tool.SupportedFormatsDisplay):"";
    public string SafetyStatus=>Runtime.EnvironmentBlock() is null?Localization["SafetyGuardEnforced"]:Localization["ChangesBlocked"];
    public string SafetyDetail=>Runtime.EnvironmentBlock()??Localization["RegisteredActionsRequireReview"];
    public bool HasDetail=>!string.IsNullOrWhiteSpace(Detail);
    public bool HasFacts=>Facts.Count>0;
    public bool HasFactDetails=>SelectedFact is not null;
    public string FactDetails=>SelectedFact is {} fact
        ?$"{Localization["Observation"]}: {fact.Name}\n{Localization["Value"]}: {fact.Value}\n{Localization["Source"]}: {fact.Source}\n{Localization["Evidence"]}: {fact.Quality}\n{Localization["Availability"]}: {fact.Availability}"
        :"";
    public Fact? SelectedFact
    {
        get=>_selectedFact;
        set
        {
            if(_selectedFact==value)return;
            _selectedFact=value;
            Notify();
            Notify(nameof(HasFactDetails));
            Notify(nameof(FactDetails));
        }
    }
    public string FactFilter
    {
        get=>_factFilter;
        set
        {
            if(_factFilter==value)return;
            _factFilter=value??"";
            Notify();
            FactsView.Refresh();
            if(SelectedFact is {} selected&&!MatchesFact(selected))SelectedFact=null;
        }
    }
    public bool HasSearchQuery=>!string.IsNullOrWhiteSpace(_search);
    public bool HasNoSearchResults=>HasSearchQuery&&SidebarNavigation.Count==0;
    public ICommand ClearSearchCommand {get;}
    public ICommand SelectFirstSearchResultCommand {get;}
    public string Search
    {
        get=>_search;
        set
        {
            _search=value??"";
            Notify();
            Notify(nameof(HasSearchQuery));
            var q=_search.Trim();
            Navigation.Clear();
            foreach(var n in AllNavigation.Where(n=>(n.Name+" "+Localization.RouteTitle(n.Name)+" "+Localization.RouteDescription(n.Name,n.Description)+" "+n.Aliases+" "+n.Group+" "+Localization.GroupName(n.Group)+" "+FeatureContractRegistry.WorkspaceFor(n.Name)).Contains(q,StringComparison.OrdinalIgnoreCase)))
                Navigation.Add(n);
            RebuildSidebarNavigation();
        }
    }
    private void RebuildSidebarNavigation()
    {
        SidebarNavigation.Clear();
        var q=_search.Trim();
        IEnumerable<Navigation> items;
        if(q.Length>0)
            items=Navigation;
        else if(ShowAllFeatures)
            items=AllNavigation;
        else
            items=FeatureContractRegistry.PrimaryWorkspaceRoutes.Select(name=>AllNavigation.First(n=>n.Name==name));
        foreach(var n in items)SidebarNavigation.Add(n);
        Notify(nameof(SidebarSelectedRoute));
        Notify(nameof(HasNoSearchResults));
        CommandManager.InvalidateRequerySuggested();
    }
    public Navigation? Selected{get=>_selected;set{if(value==null||value==_selected||Busy)return;if(_selected is not null&&!_isHistoryNavigating){_backStack.Add(_selected.Name);if(_backStack.Count>MaxNavHistory)_backStack.RemoveAt(0);_forwardStack.Clear();}_selected=value;Runtime.Journal.SetSetting("last-page",value.Name);Runtime.Journal.SetSetting("last-feature",value.FeatureId);Notify();Notify(nameof(CanGoBack));Notify(nameof(CanGoForward));LoadPage();}}
    public ActionInfo? SelectedAction{get=>_selectedAction;set{_selectedAction=value;Notify();Notify(nameof(ActionDescription));CommandManager.InvalidateRequerySuggested();}}
    public PowerPlan? SelectedPlan{get=>_selectedPlan;set{_selectedPlan=value;Notify();}}
    public StartupEntry? SelectedStartup{get=>_selectedStartup;set{_selectedStartup=value;Notify();}}
    public Change? SelectedChange{get=>_selectedChange;set{_selectedChange=value;Notify();if(value!=null)Detail=$"{value.ActionId}\nTarget: {value.Target}\nBefore: {value.Before}\nRequested: {value.Desired}\nObserved: {value.Observed}\n{value.Message}";CommandManager.InvalidateRequerySuggested();}}
    public Handoff? SelectedHandoff{get=>_selectedHandoff;set{_selectedHandoff=value;Notify();CommandManager.InvalidateRequerySuggested();}}
    public string Title=>Selected?.Name??"Dashboard";
    public string LocalizedTitle=>Localization.RouteTitle(Title);
    public string Subtitle=>Selected?.Description??"";
    public string LocalizedSubtitle=>Localization.RouteDescription(Title,Subtitle);
    public string ActionDescription=>SelectedAction==null?Localization["SelectChangeToReview"]:$"{SelectedAction.Description}\n{Localization["Scope"]}: {SelectedAction.Scope} · {Localization["Risk"]}: {SelectedAction.Risk} · {Localization["Restart"]}: {SelectedAction.Restart}";
    public bool IsDashboard=>Title=="Dashboard";
    public bool IsNotDashboard=>!IsDashboard;
    public bool ShowRightContextRail=>IsNotDashboard&&!IsNarrowLayout;
    public bool ShowBottomContextRail=>IsNotDashboard&&IsNarrowLayout;
    public bool HasActions=>Actions.Count>0;
    public bool HasTools=>Tools.Count>0;
    public bool IsPower=>SurfaceTitle=="Power";
    public bool IsStartup=>SurfaceTitle=="Startup"&&Title!="Boot Optimizer";
    public bool IsNetwork=>SurfaceTitle=="Network"&&RouteBinding.Support!=RouteSupport.Unsupported;
    public bool IsRestore=>SurfaceTitle=="Restore";
    public bool IsSettings=>SurfaceTitle=="Settings";
    public bool IsReports=>SurfaceTitle=="Reports";
    public bool IsTestCenter=>SurfaceTitle is "Test Center" or "Application Health";
    public bool IsFileAnalysis=>Title=="Duplicate & Large Files";
    public bool IsAppLoadOptimizer=>Title=="App Load Optimizer";
    public bool IsLcdGuard=>Title=="LCD Performance Guard";
    public bool IsNetworkProfiles=>Title=="Network Profiles";
    public IReadOnlyList<string> NetworkProfileModes=>NetworkProfileDiagnostics.Modes;
    public string NetworkProfileMode{get=>_networkProfileMode;set{_networkProfileMode=NetworkProfileDiagnostics.Modes.Contains(value,StringComparer.Ordinal)?value:"Balanced";Notify();}}
    public IReadOnlyList<string> DnsPresets=>DnsProfileAction.Presets;
    public DnsAdapterOption? SelectedDnsAdapter{get=>_selectedDnsAdapter;set{_selectedDnsAdapter=value;Notify();CommandManager.InvalidateRequerySuggested();}}
    public string SelectedDnsPreset{get=>_selectedDnsPreset;set{_selectedDnsPreset=DnsProfileAction.Presets.Contains(value,StringComparer.Ordinal)?value:"automatic";Notify();}}
    public double LcdCpuThreshold{get=>_lcdCpuThreshold;set{_lcdCpuThreshold=Math.Clamp(value,0,100);Notify();}}
    public long LcdMemoryThresholdMiB{get=>_lcdMemoryThresholdMiB;set{_lcdMemoryThresholdMiB=Math.Clamp(value,1,1_048_576);Notify();}}
    public bool LcdGamingOnly{get=>_lcdGamingOnly;set{_lcdGamingOnly=value;Notify();}}
    public string FileAnalysisRoot{get=>_fileAnalysisRoot;set{_fileAnalysisRoot=value??"";Notify();CommandManager.InvalidateRequerySuggested();}}
    public string FileAnalysisExclusions{get=>_fileAnalysisExclusions;set{_fileAnalysisExclusions=value??"";Runtime.Journal.SetSetting("file-analysis-exclusions",_fileAnalysisExclusions);Notify();}}
    public string MemoryGuardExclusions{get=>_memoryGuardExclusions;set{_memoryGuardExclusions=value??"";Runtime.Journal.SetSetting("memory-guard-exclusions",_memoryGuardExclusions);Notify();}}
    public long MinimumLargeFileMiB{get=>_minimumLargeFileMiB;set{_minimumLargeFileMiB=Math.Clamp(value,1,1_048_576);Notify();}}
    public string FileAnalysisStatus{get=>_fileAnalysisProgress;private set{_fileAnalysisProgress=value;Notify();}}
    public string AppLoadExecutable{get=>_appLoadExecutable;set{_appLoadExecutable=value??"";Notify();CommandManager.InvalidateRequerySuggested();}}
    public SafeTestRun? SelectedTestRun
    {
        get=>_selectedTestRun;
        set
        {
            if(_selectedTestRun==value)return;
            _selectedTestRun=value;TestResults.Clear();
            if(value is not null)foreach(var result in value.Results)TestResults.Add(result);
            SelectedTestResult=TestResults.FirstOrDefault();
            Notify();Notify(nameof(TestRunSummary));
        }
    }
    public SafeTestResult? SelectedTestResult
    {
        get=>_selectedTestResult;
        set{_selectedTestResult=value;Notify();Notify(nameof(TestResultDetails));}
    }
    public string TestRunSummary=>SelectedTestRun?.Summary??Localization["NoTestRuns"];
    public string TestResultDetails=>SelectedTestResult is {} result
        ?$"{result.TestId}\n{result.Name}\n{result.Result} · {result.StartedAt.ToLocalTime():G} · {result.DurationMilliseconds} ms\n{result.ErrorCode}\n{result.Evidence}"
        :"";
    public bool IsDiagnostic=>Diagnostics.Centers.Contains(SurfaceTitle);
    public bool HasFindings=>Findings.Count>0;
    public string ObservationSummary=>(IsReports?_report:_pageReport) is {} report?$"{report.Center} · {report.Summary}":Localization["NoScanYet"];
    public string DataLocation=>Runtime.Journal.Root;
    public ICommand ScanCommand{get;}
    public ICommand CancelCommand{get;}
    public ICommand ApplyCommand{get;}
    public ICommand RollbackCommand{get;}
    public ICommand VerifyCommand{get;}
    public ICommand ExportCommand{get;}
    public ICommand SupportCommand{get;}
    public ICommand PingCommand{get;}
    public ICommand ResolveDnsCommand{get;}
    public ICommand OpenToolCommand{get;}
    public ICommand BackupCommand{get;}
    public ICommand RunSafeTestsCommand{get;}
    public ICommand ExportSettingsCommand{get;}
    public ICommand ImportSettingsCommand{get;}
    public ICommand ResetSettingsCommand{get;}
    public ICommand SmartScanCommand{get;}
    public ICommand OptimizeCommand{get;}
    public ICommand RestoreCommand{get;}
    public ICommand ToggleSidebarCommand{get;}
    public ICommand NotificationsCommand{get;}
    public ICommand HelpCommand{get;}
    public ICommand AboutCommand{get;}
    public ICommand SelectFileAnalysisFolderCommand{get;}
    public ICommand RunFileAnalysisCommand{get;}
    public ICommand SelectAppLoadExecutableCommand{get;}
    public ICommand MeasureAppLoadCommand{get;}
    public ICommand ExportCurrentRouteEvidenceCommand{get;}
    public ICommand RelaunchSafeRecoveryCommand{get;}
    public ICommand ToggleAllFeaturesCommand{get;}
    public ICommand InvokePrimaryActionCommand{get;}
    public ICommand NavigateRouteCommand{get;}
    public ICommand GoBackCommand{get;}
    public ICommand GoForwardCommand{get;}
    public ShellViewModel(Runtime runtime)
    {
        Runtime=runtime;_theme=runtime.Journal.GetSetting("theme","Dark");_goal=runtime.Journal.GetSetting("goal","Everyday");_mode=runtime.Journal.GetSetting("mode","Beginner");
        _fileAnalysisExclusions=runtime.Journal.GetSetting("file-analysis-exclusions","*.tmp, node_modules, .git");
        _memoryGuardExclusions=runtime.Journal.GetSetting("memory-guard-exclusions","");
        _showAllFeatures=bool.TryParse(runtime.Journal.GetSetting("show-all-features"),out var allFeat)&&allFeat;
        var savedLanguage=runtime.Journal.GetSetting("language","id-ID");
        var startupLanguage=LocalizationService.Languages.Any(language=>string.Equals(language.Code,savedLanguage,StringComparison.OrdinalIgnoreCase))?savedLanguage:"id-ID";
        Localization=new LocalizationService(startupLanguage);
        _language=Localization.Language;
        _status=Localization["ReadyStatus"];
        _sidebarCollapsed=bool.TryParse(runtime.Journal.GetSetting("sidebar-collapsed"),out var collapsed)&&collapsed;
        _reducedMotion=bool.TryParse(runtime.Journal.GetSetting("reduced-motion"),out var rm)&&rm;
        NavigationView=CollectionViewSource.GetDefaultView(Navigation);NavigationView.GroupDescriptions?.Add(new PropertyGroupDescription("Group"));
        SidebarNavigationView=CollectionViewSource.GetDefaultView(SidebarNavigation);SidebarNavigationView.GroupDescriptions?.Add(new PropertyGroupDescription("Group"));
        FactsView=CollectionViewSource.GetDefaultView(Facts);FactsView.Filter=MatchesFact;
        ActionsView=CollectionViewSource.GetDefaultView(Actions);ActionsView.Filter=MatchesAction;
        HistoryView=CollectionViewSource.GetDefaultView(History);HistoryView.Filter=MatchesHistory;
        Facts.CollectionChanged+=(_,_)=>Notify(nameof(HasFacts));
        ScanCommand=new Command(()=>Run(Scan),()=>!Busy&&IsDiagnostic&&RouteBinding.Support!=RouteSupport.Unsupported);
        CancelCommand=new Command(()=>_cts?.Cancel(),()=>Busy);
        ApplyCommand=new Command(()=>Run(Apply),()=>!Busy&&RouteBinding.Support!=RouteSupport.Unsupported&&SelectedAction!=null&&(!IsStartup||(SelectedAction.Id=="startup.folder.disable"?SelectedStartupFolderItem!=null:SelectedStartup!=null))&&(!IsPower||SelectedPlan!=null)&&(!IsCleanup||SelectedCleanup!=null)&&(!IsProcesses||SelectedSafeProcess!=null)&&(!IsWindowsServices||SelectedService!=null)&&(!IsScheduledTasks||SelectedTask!=null));
        RollbackCommand=new Command(()=>Run(Rollback),()=>!Busy&&SelectedChange?.Recoverable==true);
        VerifyCommand=new Command(()=>Run(Verify),()=>!Busy&&SelectedChange!=null);
        ExportCommand=new Command(Export,()=>!Busy&&_report!=null);
        SupportCommand=new Command(Support,()=>!Busy);
        PingCommand=new Command(()=>Run(async t=>{var report=await Diagnostics.PingAsync(Host.Trim(),t);t.ThrowIfCancellationRequested();Runtime.Journal.SaveReport(report);Show(report);Status=Localization["NetworkMeasurementComplete"];}),()=>!Busy&&IsNetwork);
        ResolveDnsCommand=new Command(()=>Run(async t=>{var report=await Diagnostics.ResolveDnsAsync(Host.Trim(),t);t.ThrowIfCancellationRequested();Runtime.Journal.SaveReport(report);Show(report);Status=Localization["DnsResultRecorded"];}),()=>!Busy&&IsNetwork);
        OpenToolCommand=new Command(()=>{try{if(SelectedHandoff!=null){Handoffs.Open(SelectedHandoff);Status=Localization["ExternalWindowsToolOpened"];}}catch(Exception e){Status=e.Message;}},()=>!Busy&&RouteBinding.Support!=RouteSupport.Unsupported&&SelectedHandoff!=null);
        BackupCommand=new Command(()=>Run(async _=>{await Task.Run(Runtime.Journal.Backup);Status=Localization["LocalDbBackupCompleted"];}),()=>!Busy);
        ExportSettingsCommand=new Command(()=>Run(_=>ExportUserSettings()),()=>!Busy);
        ImportSettingsCommand=new Command(()=>Run(ImportUserSettings),()=>!Busy);
        ResetSettingsCommand=new Command(()=>Run(ResetUserSettings),()=>!Busy);
        RunSafeTestsCommand=new Command(()=>Run(async token=>
        {
            var run=await TestCenterRunner.RunAsync(Runtime,token,()=>Busy);
            RefreshTestHistory(run.Id);
            Status=run.Summary;
        }),()=>!Busy&&IsTestCenter);
        SmartScanCommand=new Command(()=>{Navigate("Smart Scan");Run(Scan);},()=>!Busy);
        OptimizeCommand=new Command(()=>Navigate("Optimize"),()=>!Busy);
        RestoreCommand=new Command(()=>Navigate("Restore"),()=>!Busy);
        ToggleSidebarCommand=new Command(()=>SidebarCollapsed=!SidebarCollapsed,()=>!Busy);
        NotificationsCommand=new Command(()=>Navigate("Notifications"),()=>!Busy);
        HelpCommand=new Command(()=>Navigate("Knowledge Base"),()=>!Busy);
        AboutCommand=new Command(()=>Navigate("License Center"),()=>!Busy);
        SelectFileAnalysisFolderCommand=new Command(SelectFileAnalysisFolder,()=>!Busy&&IsFileAnalysis);
        RunFileAnalysisCommand=new Command(()=>Run(RunFileAnalysis),()=>!Busy&&IsFileAnalysis&&Directory.Exists(FileAnalysisRoot));
        SelectAppLoadExecutableCommand=new Command(SelectAppLoadExecutable,()=>!Busy&&IsAppLoadOptimizer);
        MeasureAppLoadCommand=new Command(ConfirmAndMeasureAppLoad,()=>!Busy&&IsAppLoadOptimizer&&File.Exists(AppLoadExecutable));
        ExportCurrentRouteEvidenceCommand=new Command(ExportCurrentRouteEvidence,()=>!Busy);
        RelaunchSafeRecoveryCommand=new Command(EnterSafeRecoveryMode,()=>!Busy);
        ToggleAllFeaturesCommand=new Command(()=>ShowAllFeatures=!ShowAllFeatures,()=>!Busy);
        InvokePrimaryActionCommand=new Command(InvokePrimaryAction,()=>!Busy);
        NavigateRouteCommand=new Command(()=>{if(Selected is {} cur)LoadPage();},()=>!Busy);
        GoBackCommand=new Command(GoBack,()=>CanGoBack);
        GoForwardCommand=new Command(GoForward,()=>CanGoForward);
        ClearSearchCommand=new Command(()=>{Search="";});
        SelectFirstSearchResultCommand=new Command(()=>{if(SidebarNavigation.FirstOrDefault() is {} first){Selected=first;Search="";}},()=>!Busy&&SidebarNavigation.Count>0);
        Command.UnhandledException=ex=>
        {
            Status=ReportExport.Redact(ex.Message);
            Detail=Expert?ReportExport.Redact(ex.ToString()):Localization["OperationFailedHint"];
            App.WriteCrashLog(Runtime.Journal.Root,ex,out _);
            _=ObserveBackgroundTask(RecordOperationFailure(ex),"SyncCommand");
        };
        RebuildSidebarNavigation();
        InitializeLegacyFeatures();
        InitializeIntegrations();
        InitializeExternalTools();
        InitializeAutomation();
        InitializeUpdateCenter();
        InitializePluginManager();
        InitializeEnhancements();
        InitializeMemoryGuard();
        InitializeStandaloneStudio();
        InitializeRouteWorkflows();
        InitializePrototypeUxAndUpgradedRoutes();
        InitializeActiveRoutesWorkflows();
        _selected=AllNavigation.FirstOrDefault(page=>page.FeatureId==runtime.Journal.GetSetting("last-feature"))??
                  AllNavigation.FirstOrDefault(page=>page.Name==runtime.Journal.GetSetting("last-page"))??AllNavigation[0];LoadPage();
        if(runtime.Journal.RecoveryNotice!="")Status=runtime.Journal.RecoveryNotice;
    }
    public void Initialize()
    {
        if(Runtime.Journal.GetSetting("onboarding")!="complete")
        {
            MessageBox.Show("Selamat datang di HyperBoostX v3.\n\n• Scan berjalan on-demand agar aplikasi tetap ringan saat idle.\n• Setiap perubahan memerlukan preview dan persetujuan.\n• Backup dan rollback disimpan untuk pengguna Windows ini.\n• Data tersimpan lokal; cloud, AI, analytics, dan upload tidak aktif.\n\nBuild ini belum memenuhi seluruh gate Stable dalam spesifikasi. Fitur yang belum selesai tidak ditampilkan sebagai fitur siap pakai.","Mulai menggunakan HyperBoostX",MessageBoxButton.OK,MessageBoxImage.Information);
            Runtime.Journal.SetSetting("onboarding","complete");
        }
        var incomplete=Runtime.Journal.History().Count(c=>c.NeedsRecovery);
        if(incomplete>0)Status=string.Format(Localization["PendingRecoveryNotice"],incomplete);
        else if(Runtime.GamingSessions.Active)Status=Localization["PendingGamingSessionNotice"];
    }
    private void InvokePrimaryAction()
    {
        var cmdName=CurrentRouteActionMeta.PrimaryCommand;
        var prop=GetType().GetProperty(cmdName);
        if(prop?.GetValue(this) is ICommand cmd && cmd.CanExecute(null))
        {
            cmd.Execute(null);
            return;
        }
        if(ScanCommand.CanExecute(null)) ScanCommand.Execute(null);
        else Status=$"{Title}: pilih target atau gunakan tombol panel di bawah untuk menjalankan '{PrimaryActionLabel}'.";
    }
    public void Navigate(string name)
    {
        var target=name switch
        {
            "Optimize"=>"One Click Boost","Gaming"=>"Game Boost Engine","Processes"=>"Process & Task Manager",
            "Hardware"=>"Hardware Inventory","GPU"=>"GPU Center","Storage"=>"Storage Center","Cleanup"=>"Cleanup Center",
            "Network"=>"Network Center","Startup"=>"Startup Manager","Apps"=>"Debloat Center","Devices"=>"Device Manager",
            "Security"=>"Security Health","Windows"=>"Windows Optimization","Power"=>"Power Optimization","Creator"=>"Streaming Center",
            "Reliability"=>"Application Health","Repair"=>"Repair & Troubleshooting","Restore"=>"Restore & Rollback",
            "Reports"=>"Reports Center","Notifications"=>"Activity & Notifications","AI Center"=>"AI Assistant",
            "Benchmark Lab"=>"Benchmark Center",_=>name
        };
        Selected=AllNavigation.First(n=>n.Name==target);
    }
    private void GoBack()
    {
        if(!CanGoBack||_selected is null)return;
        var prev=_backStack[^1];_backStack.RemoveAt(_backStack.Count-1);
        _forwardStack.Add(_selected.Name);
        if(_forwardStack.Count>MaxNavHistory)_forwardStack.RemoveAt(0);
        _isHistoryNavigating=true;
        try{Navigate(prev);}finally{_isHistoryNavigating=false;Notify(nameof(CanGoBack));Notify(nameof(CanGoForward));CommandManager.InvalidateRequerySuggested();}
    }
    private void GoForward()
    {
        if(!CanGoForward||_selected is null)return;
        var next=_forwardStack[^1];_forwardStack.RemoveAt(_forwardStack.Count-1);
        _backStack.Add(_selected.Name);
        if(_backStack.Count>MaxNavHistory)_backStack.RemoveAt(0);
        _isHistoryNavigating=true;
        try{Navigate(next);}finally{_isHistoryNavigating=false;Notify(nameof(CanGoBack));Notify(nameof(CanGoForward));CommandManager.InvalidateRequerySuggested();}
    }
    private void LoadPage()
    {
        FactFilter="";ActionFilter="";SelectedFact=null;_pageReport=null;Facts.Clear();Findings.Clear();Actions.Clear();Tools.Clear();Detail="";
        var surface=SurfaceTitle;
        if(Title!="Boot Optimizer")
            foreach(var action in Runtime.Engine.Actions.Where(a=>a.Center==surface&&(a.Id!="network.dns.set_profile"||Title=="Network Profiles")&&(!a.Id.StartsWith("windows.service.",StringComparison.Ordinal)||Title=="Windows Services")&&(!a.Id.StartsWith("windows.task.",StringComparison.Ordinal)||Title=="Scheduled Tasks")))
                Actions.Add(action);
        SelectedAction=Actions.FirstOrDefault();
        if(RouteBinding.Support!=RouteSupport.Unsupported)
            foreach(var tool in Handoffs.For(surface))Tools.Add(tool);
        SelectedHandoff=Tools.FirstOrDefault();
        if(IsPower){Plans.Clear();try{foreach(var p in PowerAction.Plans())Plans.Add(p);SelectedPlan=Plans.FirstOrDefault(p=>p.Id==PowerAction.Current());}catch(Exception e){Status=e.Message;}}
        if(IsStartup){StartupItems.Clear();try{foreach(var s in Diagnostics.StartupEntries().Where(s=>s.CanDisable&&!s.Protected))StartupItems.Add(s);SelectedStartup=StartupItems.FirstOrDefault();}catch(Exception e){Status=e.Message;}}
        if(IsNetworkProfiles){DnsAdapters.Clear();try{foreach(var adapter in DnsProfileAction.Adapters())DnsAdapters.Add(adapter);SelectedDnsAdapter=DnsAdapters.FirstOrDefault();}catch(Exception e){Status=e.Message;}}
        if(IsRestore)RefreshHistory();
        if(IsReports){Reports.Clear();foreach(var report in Runtime.Journal.Reports())Reports.Add(report);if(Reports.FirstOrDefault() is {} latest)SelectedReport=latest;else{_report=null;Notify(nameof(SelectedReport));}}
        if(IsTestCenter)RefreshTestHistory();
        if(IsSmartMemoryGuard)RefreshMemoryAlerts();
        if(surface=="Knowledge Base")LoadKnowledge();
        if(surface=="Repair")
        {
            Facts.Add(new(Localization["RepairGuideSfcDismLabel"],Localization["RepairGuideSfcDismValue"],"Batas implementasi","Guidance"));
            Facts.Add(new(Localization["RepairGuideBeforeLabel"],Localization["RepairGuideBeforeValue"],"Panduan pemulihan","Guidance"));
            Facts.Add(new(Localization["RepairGuideRecoveryLabel"],Localization["RepairGuideRecoveryValue"],"Action journal","Guidance"));
        }
        if(surface is "Knowledge Base" or "Repair")Show(new DiagnosticReport(surface,DateTimeOffset.UtcNow,Facts.ToArray(),[]));
        LoadLegacyPage();
        ShowFrameCapturePanel=Title is "FPS & Frame Time" or "Stutter Analyzer";
        Notify(nameof(ShowFrameCapturePanel));
        LoadAutomationPage();
        LoadUpdateCenterPage();
        LoadEnhancementsPage();
        LoadExternalToolsPage();
        LoadRouteWorkflowState();
        LoadPrototypeUxPage();
        LoadActiveRoutesWorkflowPage();
        WorkspaceSubRoutes=FeatureContractRegistry.RoutesInWorkspace(ActiveWorkspace).ToArray();
        _selectedWorkspaceSubRoute=null;
        Notify(nameof(WorkspaceSubRoutes));
        Notify(nameof(SelectedWorkspaceSubRoute));
        _selectedWorkspaceSubRoute=Selected;
        Notify(nameof(SelectedWorkspaceSubRoute));
        Notify(nameof(SidebarSelectedRoute));
        Notify(nameof(Selected));
        if(_routeReportCache.TryGetValue(Title,out var cached)&&surface is not ("Knowledge Base" or "Repair" or "Reports"))
            Show(cached);
        Notify(nameof(ObservationSummary));
        foreach(var name in new[]{nameof(Title),nameof(LocalizedTitle),nameof(Subtitle),nameof(LocalizedSubtitle),nameof(Breadcrumb),nameof(LocalizedBreadcrumb),nameof(SurfaceTitle),nameof(ActiveWorkspace),nameof(LocalizedActiveWorkspace),nameof(CurrentRouteActionMeta),nameof(PrimaryActionLabel),nameof(RouteActionMetaSummary),nameof(RouteBinding),nameof(RouteStatus),nameof(RouteBehaviorBadge),nameof(RouteSubfeatureBreakdown),nameof(RouteDetail),nameof(LocalizedRouteDetail),nameof(FeatureId),nameof(RouteFeatures),nameof(LocalizedRouteFeatures),nameof(SelectedRouteExternalToolFormatsSummary),nameof(SafeRecoveryModeLabel),nameof(IsRouteLimited),nameof(IsDashboard),nameof(IsNotDashboard),nameof(ShowRightContextRail),nameof(ShowBottomContextRail),nameof(IsSmartMemoryGuard),nameof(IsSmartScan),nameof(IsRepair),nameof(IsFrameTime),nameof(IsBenchmark),nameof(IsStutterAnalyzer),nameof(IsResearchMode),nameof(IsExternalToolsSurface),nameof(IsStreamingCenter),nameof(IsStorageCenter),nameof(HasActions),nameof(HasTools),nameof(IsPower),nameof(IsStartup),nameof(IsNetwork),nameof(IsRestore),nameof(IsSettings),nameof(IsReports),nameof(IsTestCenter),nameof(IsFileAnalysis),nameof(IsAppLoadOptimizer),nameof(IsLcdGuard),nameof(IsNetworkProfiles),nameof(IsAutomation),nameof(IsUpdateCenter),nameof(IsPluginManager),nameof(IsDiagnostic),nameof(HasFindings),nameof(CurrentRouteGroupEyebrow),nameof(CurrentRouteCapabilityCount),nameof(CurrentRouteProviderDisplay),nameof(CurrentRoutePrimaryActionIdDisplay),nameof(CurrentRouteRollbackDisplay)})Notify(name);
        CommandManager.InvalidateRequerySuggested();
    }
    private void ExportCurrentRouteEvidence()
    {
        var dialog=new SaveFileDialog{Filter="JSON evidence (*.json)|*.json|CSV (*.csv)|*.csv",FileName=$"HyperBoostX-{FeatureRouteCatalog.Slug(Title)}-evidence-{DateTime.Now:yyyyMMdd-HHmm}.json"};
        if(dialog.ShowDialog()!=true)return;
        var contract=FeatureContractRegistry.For(Title);
        var currentReport=_pageReport??new DiagnosticReport(Title,DateTimeOffset.UtcNow,Facts.ToArray(),Findings.ToArray());
        var sanitized=ReportExport.Sanitize(currentReport);
        if(dialog.FileName.EndsWith(".csv",StringComparison.OrdinalIgnoreCase))
            File.WriteAllText(dialog.FileName,ReportExport.Csv(sanitized),new UTF8Encoding(false));
        else
        {
            var payload=new{Route=Title,FeatureId,BehaviorBadge=RouteBehaviorBadge,HonestStatus=contract.HonestStatus.ToString(),Subfeatures=RouteSubfeatureBreakdown,ExportedUtc=DateTimeOffset.UtcNow,Report=sanitized};
            File.WriteAllText(dialog.FileName,Json.Write(payload),new UTF8Encoding(false));
        }
        Status=$"Evidence untuk '{Title}' diekspor secara aman (redacted).";
    }
    private void SelectFileAnalysisFolder()
    {
        var dialog=new OpenFolderDialog{Title="Pilih folder lokal untuk pencarian duplikat dan file besar",Multiselect=false};
        if(dialog.ShowDialog()==true)FileAnalysisRoot=dialog.FolderName;
    }
    public async Task RunFileAnalysis(CancellationToken token)
    {
        DuplicateGroups.Clear();LargeFiles.Clear();FileAnalysisIssues.Clear();
        var finished=false;
        var progress=new Progress<FileAnalysisProgress>(value=>{if(!finished)FileAnalysisStatus=$"{value.FilesExamined:N0} file diperiksa · {FileAnalysisFormatting.Size(value.BytesHashed)} di-hash"+(string.IsNullOrWhiteSpace(value.CurrentPath)?"":$" · {value.CurrentPath}");});
        var threshold=checked(MinimumLargeFileMiB*1024L*1024L);
        var excludePatterns=FileAnalysis.ParseExclusionPatterns(FileAnalysisExclusions);
        var result=await FileAnalysis.ScanAsync(FileAnalysisRoot,threshold,progress,token,excludePatterns);
        finished=true;
        foreach(var group in result.Duplicates)DuplicateGroups.Add(group);
        foreach(var file in result.LargeFiles)LargeFiles.Add(file);
        foreach(var issue in result.Issues)FileAnalysisIssues.Add(issue);
        FileAnalysisStatus=$"Selesai: {result.FilesExamined:N0} file, {result.ExcludedCount:N0} dikecualikan, {result.Duplicates.Count:N0} grup duplikat, {result.LargeFiles.Count:N0} file besar, potensi duplikat {FileAnalysisFormatting.Size(result.Duplicates.Sum(group=>group.PotentialDuplicateBytes))}. "+
            (result.CoverageComplete?"Cakupan lengkap.":$"Cakupan tidak lengkap: skipped={result.Skipped}, truncated={result.Truncated}, cancelled={result.Cancelled}.");
        Status="Analisis file selesai. Tidak ada file yang diubah atau dihapus.";
    }
    private void SelectAppLoadExecutable()
    {
        var dialog=new OpenFileDialog{Title="Pilih aplikasi yang akan diluncurkan dan diukur",Filter="Windows executable (*.exe)|*.exe",CheckFileExists=true,Multiselect=false};
        if(dialog.ShowDialog()==true)AppLoadExecutable=dialog.FileName;
    }
    private void ConfirmAndMeasureAppLoad()
    {
        string executable;
        try{executable=ApplicationLaunchMeasurement.ValidateExecutable(AppLoadExecutable);}
        catch(Exception exception) when(exception is HbxException or IOException or UnauthorizedAccessException or ArgumentException){Status=exception.Message;return;}
        if(!Confirm($"HyperBoostX akan meluncurkan aplikasi berikut tanpa argumen:\n\n{executable}\n\nAplikasi tidak akan ditutup atau diubah oleh HyperBoostX. Simpan pekerjaan bila aplikasi tersebut mungkin membuka instance baru.\n\nLanjutkan pengukuran?","Konfirmasi peluncuran aplikasi"))return;
        Run(token=>RunAppLoadMeasurement(executable,token));
    }
    public async Task RunAppLoadMeasurement(string executable,CancellationToken token)
    {
        Status="Meluncurkan aplikasi dan mengukur kesiapan awal…";
        var result=await ApplicationLaunchMeasurement.MeasureAsync(executable,token);
        var report=ApplicationLaunchMeasurement.ToReport(result);
        Runtime.Journal.SaveReport(report);Show(report);
        Status=result.ExitedDuringMeasurement
            ?$"Pengukuran selesai: {Path.GetFileName(executable)} keluar selama pengambilan sampel."
            :$"Pengukuran selesai. {Path.GetFileName(executable)} tetap berjalan dan tidak diubah HyperBoostX.";
    }
    private bool MatchesAction(object item)
    {
        if(item is not ActionInfo action)return false;
        var filter=_actionFilter.Trim();
        return filter.Length==0||
               action.Name.Contains(filter,StringComparison.OrdinalIgnoreCase)||
               action.Id.Contains(filter,StringComparison.OrdinalIgnoreCase)||
               action.Center.Contains(filter,StringComparison.OrdinalIgnoreCase)||
               action.Risk.Contains(filter,StringComparison.OrdinalIgnoreCase)||
               action.Description.Contains(filter,StringComparison.OrdinalIgnoreCase);
    }
    private bool MatchesFact(object item)
    {
        if(item is not Fact fact)return false;
        var filter=_factFilter.Trim();
        return filter.Length==0||
               fact.Name.Contains(filter,StringComparison.OrdinalIgnoreCase)||
               fact.Value.Contains(filter,StringComparison.OrdinalIgnoreCase)||
               fact.Source.Contains(filter,StringComparison.OrdinalIgnoreCase)||
               fact.Quality.Contains(filter,StringComparison.OrdinalIgnoreCase)||
               fact.Availability.Contains(filter,StringComparison.OrdinalIgnoreCase);
    }
    private void LoadKnowledge()
    {
        string[][] articles=[
            ["Game Mode","Windows mengatur prioritas sumber daya game. Evaluasi dengan beban game yang sama; bukan jaminan FPS."],
            ["Game capture","Mematikan preferensi capture mengurangi fitur rekam Windows. Aplikasi OBS/Discord mempunyai pengaturan terpisah."],
            ["HAGS","Ketersediaan bergantung pada GPU dan driver. Gunakan Graphics Settings; bandingkan beberapa sesi sebelum menyimpulkan manfaat."],
            ["DLSS / FSR / XeSS","Upscaling tersedia melalui implementasi game dan dukungan GPU. HyperBoostX tidak dapat mengaktifkannya secara universal."],
            ["Frame Generation / AFMF","Frame tambahan tidak sama dengan peningkatan respons input. Dukungan bergantung pada game, GPU, dan driver."],
            ["Reflex / HYPR-RX","Gunakan kontrol yang tersedia di game atau aplikasi vendor. HyperBoostX tidak melakukan patch driver."],
            ["VRR / FreeSync / G-SYNC / V-Sync","Sinkronisasi bergantung pada monitor, koneksi dan driver. Tinjau pengaturan display dan game; bukan optimasi universal."],
            ["Resizable BAR","Dukungan memerlukan kombinasi perangkat, firmware, dan driver. HyperBoostX tidak mengubah BIOS."],
            ["Power plans","Plan performance dapat meningkatkan panas dan konsumsi baterai. Pilih plan yang benar-benar tersedia dan simpan kondisi sebelumnya."],
            ["RAM usage vs pressure","RAM terpakai tinggi tidak selalu bermasalah. Cache membantu kinerja. Jangan mengosongkan standby atau menutup proses sembarangan."],
            ["Startup","Disable hanya entri yang dipahami. Keamanan, driver dan utilitas kontrol perangkat dilindungi. Gunakan Restore untuk mengembalikan entri yang dikelola aplikasi."],
            ["Shader cache","Pembersihan cache dapat menambah stutter saat kompilasi ulang. Gunakan sebagai troubleshooting yang beralasan."],
            ["Rollback / drift","Rollback membandingkan kondisi saat ini dengan kondisi yang pernah diterapkan. Konflik berarti state eksternal dipertahankan."],
            ["Unknown is valid","Unavailable berarti provider tidak menyediakan nilai. Itu tidak berarti suhu 0°C atau kesehatan 100%."],
            ["Measured improvement","Bandingkan beban, driver, resolusi, dan versi metode yang sama. Perbedaan satu tes tidak membuktikan sebab akibat."]];
        foreach(var a in articles)Facts.Add(new(a[0],a[1],"Local KB v1 · reviewed 2026-09-29 · Windows 10/11 · verify availability in Windows/vendor UI","Guidance"));
    }
    private void RefreshTestHistory(string? selectedId=null)
    {
        try
        {
            var runs=Runtime.Documents.Read("test-history",new List<SafeTestRun>());
            TestRuns.Clear();foreach(var run in runs.OrderByDescending(run=>run.StartedAt))TestRuns.Add(run);
            SelectedTestRun=TestRuns.FirstOrDefault(run=>run.Id==selectedId)??TestRuns.FirstOrDefault();
        }
        catch(Exception exception) when(exception is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException or InvalidDataException or HbxException)
        {
            TestRuns.Clear();TestResults.Clear();SelectedTestRun=null;
            Status=$"Test history could not be read: {ReportExport.Redact(exception.Message)}";
        }
    }
    private async Task Scan(CancellationToken token)
    {
        var center=SurfaceTitle;Status=$"Membaca {Title}…";
        var report=Title switch{
            "Dashboard"=>await RouteDiagnostics.ScanDashboardAsync(Runtime,token),
            "Smart Scan"=>await Runtime.Diagnostics.ScanSmartAsync(SmartScanScope,token),
            "HyperBoost Score"=>await SystemHealthScore.MeasureAsync(token),
            "One Click Boost" or "Safe Tweak Library"=>await RouteDiagnostics.ScanSafeTweakLibraryAsync(Runtime,token),
            "Smart Memory Guard"=>await RouteDiagnostics.ScanSmartMemoryGuardAsync(token),
            "Power Optimization"=>await RouteDiagnostics.ScanPowerOptimizationAsync(Runtime,token),
            "CPU Optimization"=>await RouteDiagnostics.ScanCpuOptimizationAsync(token),
            "Process & Task Manager"=>await RouteDiagnostics.ScanProcessManagerAsync(Runtime,token),
            "Hardware Inventory"=>await RouteDiagnostics.ScanHardwareInventoryAsync(Runtime,token),
            "GPU Center"=>await RouteDiagnostics.ScanGpuCenterAsync(Runtime,token),
            "Laptop & Battery"=>await RouteDiagnostics.ScanLaptopBatteryAsync(token),
            "Game Boost Engine" or "Auto Gaming Mode"=>await RouteDiagnostics.ScanGameBoostEngineAsync(Runtime,token),
            "FPS & Frame Time"=>await RouteDiagnostics.ScanFpsFrameTimeAsync(token),
            "Storage Center"=>await RouteDiagnostics.ScanStorageCenterAsync(Runtime,token),
            "Network Center" or "DNS & Latency"=>await RouteDiagnostics.ScanNetworkCenterAsync(Runtime,token),
            "Security Health"=>await RouteDiagnostics.ScanSecurityHealthAsync(Runtime,token),
            "Startup Manager"=>await RouteDiagnostics.ScanStartupManagerAsync(Runtime,token),
            "Windows Optimization"=>await RouteDiagnostics.ScanWindowsOptimizationAsync(Runtime,token),
            "Streaming Center"=>await RouteDiagnostics.ScanStreamingCenterAsync(token),
            "Audio & DJ Performance"=>await RouteDiagnostics.ScanAudioDjAsync(token),
            "Webcam Diagnostics"=>await RouteDiagnostics.ScanWebcamDiagnosticsAsync(token),
            "Privacy Center"=>await RouteDiagnostics.ScanPrivacyCenterAsync(token),
            "RGB Software Detector"=>await VendorSoftwareDetection.ScanRgbAsync(token),
            "Hardware Vendor Center"=>await VendorSoftwareDetection.ScanHardwareVendorsAsync(token),
            "Overlay Conflict Detector"=>await OverlaySoftwareDetection.ScanAsync(token),
            "Boot Optimizer"=>await BootDiagnostics.ScanAsync(token),
            "Drive Optimization"=>await DriveDiagnostics.ScanAsync(token),
            "LCD Performance Guard"=>await LcdPerformanceDetection.ScanAsync(LcdCpuThreshold,LcdMemoryThresholdMiB,LcdGamingOnly,Runtime.GamingSessions.Active,token),
            "App Load Optimizer"=>await InstalledApplicationDetection.ScanAsync(token),
            "MSI Safe Optimizer"=>await MsiSoftwareDetection.ScanAsync(token),
            "Network Profiles"=>await NetworkProfileDiagnostics.ScanAsync(NetworkProfileMode,token),
            "Driver Health"=>await AdvancedDiagnostics.ScanDriverHealthAsync(token),
            "Device Manager"=>await AdvancedDiagnostics.ScanDeviceManagerAsync(token),
            "CPU Turbo Diagnostics"=>await AdvancedDiagnostics.ScanCpuTurboTimelineAsync(token),
            "Hardware Tuner"=>await SystemManagementProviders.ScanHardwareTunerAsync(token),
            "Advanced Tweaks"=>await SystemManagementProviders.ScanAdvancedTweaksAsync(Runtime,token),
            "Windows Update"=>await AdvancedDiagnostics.ScanWindowsUpdateHistoryAsync(token),
            "Windows Services"=>await AdvancedDiagnostics.ScanWindowsServicesOnlyAsync(token),
            "Scheduled Tasks"=>await AdvancedDiagnostics.ScanScheduledTasksOnlyAsync(token),
            "GPU AI Assistant"=>await AdvancedDiagnostics.ScanGpuWorkloadAdvisoryAsync(token),
            _=>await Runtime.Diagnostics.ScanAsync(center,token)
        };
        token.ThrowIfCancellationRequested();Runtime.Journal.SaveReport(report);
        _routeReportCache[Title]=report;
        if(Title=="HyperBoost Score")UpdateDashboardScore(report);
        else if(Title=="Dashboard")
        {
            try
            {
                var scoreReport=await SystemHealthScore.MeasureAsync(token);
                UpdateDashboardScore(scoreReport);
            }
            catch(OperationCanceledException){throw;}
            catch(Exception scoreEx){ApplyDashboardScoreFailure(scoreEx);}
        }
        if(SurfaceTitle==center){Show(report);RefreshTargets();}Status=$"{Title}: {report.Facts.Count} observasi terbaca. Tidak ada konfigurasi Windows yang diubah.";
    }
    private void Show(DiagnosticReport report)
    {
        _report=report;_pageReport=report;SelectedFact=null;Facts.Clear();foreach(var f in report.Facts)Facts.Add(f);Findings.Clear();foreach(var f in report.Findings.OrderBy(f=>Goal=="Gaming"&&f.ActionId?.StartsWith("gaming.",StringComparison.Ordinal)==true?0:1))Findings.Add(f);
        Notify(nameof(HasFindings));Notify(nameof(ObservationSummary));CommandManager.InvalidateRequerySuggested();
    }
    private async Task Apply(CancellationToken token)
    {
        if(SelectedAction==null)return;var a=SelectedAction;var target=a.Id switch{"windows.power.set_plan"=>SelectedPlan?.Id??"","cpu.processor.min_state.set"=>"5","cpu.processor.max_state.set"=>"100","cpu.processor.boost_mode.set"=>SelectedCpuBoostMode,"startup.current_user.disable"=>SelectedStartup?.Name??"","startup.folder.disable"=>SelectedStartupFolderItem?.FullPath??"","storage.temp.quarantine"=>SelectedCleanup?.Path??"","storage.duplicate.quarantine"=>SelectedDuplicateGroup is {Files.Count:>=2} dg?dg.Files[^1].Path:"","network.dns.set_profile"=>DnsProfileAction.Target(SelectedDnsAdapter?.Id??"",SelectedDnsPreset),"process.priority.set"=>SelectedSafeProcess is {} sp?ProcessPriorityAction.Target(sp.Pid,sp.StartTimeUtcTicks,sp.SessionId,SelectedPriorityClass):"","process.affinity.set"=>SelectedSafeProcess is {} sp2?ProcessAffinityAction.Target(sp2.Pid,sp2.StartTimeUtcTicks,sp2.SessionId,SelectedAffinityPreset):"","memory.process.trim_working_set"=>SelectedSafeProcess is {} sp3?ProcessWorkingSetTrimAction.Target(sp3.Pid,sp3.StartTimeUtcTicks,sp3.SessionId):"","windows.service.start" or "windows.service.stop" or "windows.service.restart"=>SelectedService?.Name??"","windows.service.set_startup"=>SelectedService is {} svc?$"{svc.Name}|Manual":"","windows.task.enable" or "windows.task.disable" or "windows.task.run"=>SelectedTask?.Path??"","windows.task.restore_xml"=>"","application.snapshot.create"=>"Dashboard Baseline","backup.snapshot.restore"=>SelectedSnapshot?.Id??"","application.config.repair"=>"normalize","debloat.exclusion.toggle"=>!string.IsNullOrWhiteSpace(NewDebloatExclusion)?NewDebloatExclusion.Trim():(SelectedClassifiedApp?.Name??""),"memory.guard.policy.apply"=>$"{MemoryGuardEnabled}|{MemoryGuardThreshold}|{MemoryGuardCooldownMinutes}","settings.preferences.apply"=>$"{Theme}|{Goal}|{Mode}|{Language}|{SidebarCollapsed}","notifications.state.mark_read"=>SelectedNotification?.Id??"","trust.integrity.audit_repair"=>"","graphics.gpu_preference.set"=>ResolveGpuPreferenceTarget(),_=>""};
        if(a.Id=="graphics.gpu_preference.set"&&string.IsNullOrWhiteSpace(target))return;
        var preview=await Task.Run(()=>Runtime.Engine.PreviewAsync(a.Id,target,token),token);
        if(!Confirm($"{a.Name}\n\n{a.Description}\n\nScope: {a.Scope}\nRisk: {a.Risk}\nTarget: {(target==""?"Current user's Windows preference":target)}\nBefore: {preview.Before}\nAfter: {preview.Desired}\nRestart: {a.Restart}\n\nBackup disimpan sebelum perubahan. Tidak ada klaim kenaikan FPS.\n\nTerapkan perubahan ini?","Preview perubahan"))return;
        Change result;
        if(a.RequiresElevation)result=await ApplyElevated(a,target,preview,token);
        else result=await Task.Run(()=>Runtime.Engine.ApplyAsync(preview.Token,true,null,token),token);
        Status=$"{result.Status}: {result.Message}";Detail=Json.Write(result);RefreshHistory();RefreshTargets();
        Facts.Clear();Findings.Clear();_pageReport=null;Notify(nameof(HasFindings));Notify(nameof(ObservationSummary));
    }
    private string ResolveGpuPreferenceTarget()
    {
        var dialog=new OpenFileDialog{Title="Select local application (.exe) for Windows High Performance GPU preference",Filter="Windows executable (*.exe)|*.exe",CheckFileExists=true,Multiselect=false};
        return dialog.ShowDialog()==true?$"{dialog.FileName}|HighPerformance":"";
    }
    private async Task Rollback(CancellationToken token)
    {
        if(SelectedChange is not {} c)return;
        if(!Confirm($"Pulihkan {c.ActionId}?\n\nTarget: {c.Target}\nDiterapkan: {c.Desired}\nKembali ke: {c.Before}\n\nJika ada perubahan di luar aplikasi, pemulihan diblokir.","Konfirmasi restore"))return;
        var action=Runtime.Engine.Actions.FirstOrDefault(action=>action.Id==c.ActionId);
        Change result;
        if(action?.RequiresElevation==true)
        {
            EnsureDefaultElevatedDataRoot();await using var worker=await PrivilegedWorkerClient.StartAsync(WorkerPath(),true,token);
            result=ReadWorkerBody<Change>(await worker.RollbackActionAsync(c.Id,true,token));
        }
        else result=await Task.Run(()=>Runtime.Engine.RollbackAsync(c.Id,true,token),token);
        Status=$"{result.Status}: {result.Message}";RefreshHistory();
    }

    private async Task<Change> ApplyElevated(ActionInfo action,string target,Preview reviewed,CancellationToken token)
    {
        EnsureDefaultElevatedDataRoot();Status="Menunggu persetujuan Administrator Windowsâ€¦";
        await using var worker=await PrivilegedWorkerClient.StartAsync(WorkerPath(),true,token);
        var workerPreview=ReadWorkerBody<Preview>(await worker.PreviewActionAsync(action.Id,target,token));
        PrivilegedActionDispatcher.ValidateReviewedPreview(reviewed,workerPreview);
        return ReadWorkerBody<Change>(await worker.ApplyActionAsync(workerPreview.Token,true,null,token));
    }
    private string WorkerPath()
    {
        var path=Path.Combine(AppContext.BaseDirectory,"HyperBoostX.Worker.exe");
        if(!File.Exists(path))throw new HbxException("HBX-WORKER-MISSING: The packaged privileged worker is unavailable.");
        return path;
    }
    private void EnsureDefaultElevatedDataRoot()
    {
        var expected=Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HyperBoostX","v3"));
        if(!string.Equals(Path.GetFullPath(Runtime.Journal.Root),expected,StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-WORKER-DATA: Elevated actions are disabled for isolated data-directory sessions.");
    }
    private static T ReadWorkerBody<T>(PrivilegedResponseEnvelope response)
    {
        if(!response.Success)throw new HbxException($"{response.Code}: {response.Message}");
        return Json.Read<T>(response.Body);
    }
    private async Task Verify(CancellationToken token)
    {
        if(SelectedChange is not {} c)return;var state=await Task.Run(()=>Runtime.Engine.VerifyAsync(c.Id,token),token);
        Detail=$"Action: {c.ActionId}\nOriginal: {c.Before}\nApplied: {c.Desired}\nCurrent: {state}\n\n"+(state==c.Desired?"Current state matches the applied value.":state==c.Before?"Current state matches the original value.":"External change detected. State preserved.");Status="Kondisi terkini dibaca. Tidak ada perubahan.";
    }
    private void RefreshHistory(){var id=SelectedChange?.Id;History.Clear();foreach(var c in Runtime.Journal.History(10000))History.Add(c);HistoryView.Refresh();SelectedChange=History.FirstOrDefault(c=>c.Id==id)??History.FirstOrDefault();}
    private void RefreshTargets()
    {
        if(IsCleanup){foreach(var item in CleanupItems.Where(i=>!File.Exists(i.Path)).ToArray())CleanupItems.Remove(item);SelectedCleanup=CleanupItems.FirstOrDefault();}
        if(IsStartup){var name=SelectedStartup?.Name;StartupItems.Clear();foreach(var s in Diagnostics.StartupEntries().Where(s=>s.CanDisable&&!s.Protected))StartupItems.Add(s);SelectedStartup=StartupItems.FirstOrDefault(s=>s.Name==name)??StartupItems.FirstOrDefault();}
        if(IsPower){Plans.Clear();foreach(var p in PowerAction.Plans())Plans.Add(p);SelectedPlan=Plans.FirstOrDefault(p=>p.Id==PowerAction.Current());}
        CommandManager.InvalidateRequerySuggested();
    }
    private void Export()
    {
        if(_report==null)return;var dialog=new SaveFileDialog{Title="Ekspor laporan lokal",FileName=$"HyperBoostX-{_report.Center.Replace(' ','-')}-{DateTime.Now:yyyyMMdd-HHmmss}",Filter="JSON|*.json|Markdown|*.md|CSV|*.csv|HTML|*.html",AddExtension=true};
        if(dialog.ShowDialog()!=true)return;
        try{var text=dialog.FilterIndex switch{2=>ReportExport.Markdown(_report),3=>ReportExport.Csv(_report),4=>ReportExport.Html(_report),_=>Json.Write(ReportExport.Sanitize(_report))};File.WriteAllText(dialog.FileName,text,new UTF8Encoding(false));Status="Laporan diekspor: "+dialog.FileName;}
        catch(Exception e){Status="Ekspor gagal: "+e.Message;}
    }
    public static UserSettingsDocument ValidateSettingsDocument(UserSettingsDocument settings)
    {
        if(settings.SchemaVersion!=1)throw new HbxException("HBX-CONFIG-0001: Unsupported settings schema version.");
        if(settings.Theme is not ("Dark" or "Light")||
           settings.Goal is not ("Everyday" or "Gaming" or "Streaming" or "Music Production" or "Video Editing" or "Battery Life" or "Troubleshooting")||
           settings.Mode is not ("Beginner" or "Advanced" or "Expert")||
           !LocalizationService.Languages.Any(language=>string.Equals(language.Code,settings.Language,StringComparison.OrdinalIgnoreCase)))
            throw new HbxException("HBX-CONFIG-0002: Settings document contains an unsupported value.");
        return settings;
    }
    public static string SerializeSettingsDocument(UserSettingsDocument settings)=>Json.Write(ValidateSettingsDocument(settings));
    public static UserSettingsDocument DeserializeSettingsDocument(string json)=>ValidateSettingsDocument(Json.Read<UserSettingsDocument>(json));
    private UserSettingsDocument CurrentSettings()=>new(1,Theme,Goal,Mode,Language,SidebarCollapsed);
    private Task ExportUserSettings()
    {
        var dialog=new SaveFileDialog{Title=Localization["ExportSettings"],FileName="HyperBoostX-settings-v1.json",Filter="HyperBoostX settings|*.json",AddExtension=true};
        if(dialog.ShowDialog()!=true)return Task.CompletedTask;
        File.WriteAllText(dialog.FileName,SerializeSettingsDocument(CurrentSettings()),new UTF8Encoding(false));
        Status=Localization["SettingsExportedStatus"];
        return Task.CompletedTask;
    }
    private Task ImportUserSettings(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var dialog=new OpenFileDialog{Title=Localization["ImportSettings"],Filter="HyperBoostX settings|*.json",CheckFileExists=true};
        if(dialog.ShowDialog()!=true)return Task.CompletedTask;
        if(new FileInfo(dialog.FileName).Length>1024*1024)throw new HbxException("HBX-CONFIG-0003: Settings file exceeds 1 MiB.");
        var imported=DeserializeSettingsDocument(File.ReadAllText(dialog.FileName));
        var current=CurrentSettings();
        var diff=$"{Localization["Appearance"]}: {current.Theme} → {imported.Theme}\n{Localization["YourGoal"]}: {current.Goal} → {imported.Goal}\n{Localization["DetailLevelSafety"]}: {current.Mode} → {imported.Mode}\n{Localization["Language"]}: {current.Language} → {imported.Language}\n{Localization["SidebarPreference"]}: {current.SidebarCollapsed} → {imported.SidebarCollapsed}";
        if(!Confirm($"{Localization["SettingsImportConfirmation"]}\n\n{diff}\n\n{Localization["SettingsDataScope"]}",Localization["ImportSettings"]))return Task.CompletedTask;
        ApplySettingsDocument(imported);
        Status=Localization["SettingsImportedStatus"];
        return Task.CompletedTask;
    }
    private Task ResetUserSettings(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(!Confirm(Localization["SettingsResetConfirmation"],Localization["ResetPreferences"]))return Task.CompletedTask;
        ApplySettingsDocument(new UserSettingsDocument(1,"Dark","Everyday","Beginner","id-ID",false),true);
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(()=>Navigate("Dashboard")));
        Status=Localization["SettingsResetStatus"];
        return Task.CompletedTask;
    }
    private void ApplySettingsDocument(UserSettingsDocument settings,bool resetNavigation=false)
    {
        var values=new Dictionary<string,string>
        {
            ["theme"]=settings.Theme,["goal"]=settings.Goal,["mode"]=settings.Mode,
            ["language"]=settings.Language,["sidebar-collapsed"]=settings.SidebarCollapsed.ToString()
        };
        if(resetNavigation)
        {
            values["last-page"]="Dashboard";
            values["last-feature"]=AllNavigation[0].FeatureId;
        }
        Runtime.Journal.SetSettings(values);
        var wasReady=string.Equals(_status,Localization["ReadyStatus"],StringComparison.Ordinal);
        _theme=settings.Theme;App.SetTheme(_theme);Notify(nameof(Theme));
        _goal=settings.Goal;Notify(nameof(Goal));
        _mode=settings.Mode;Notify(nameof(Mode));Notify(nameof(Expert));
        Localization.SetLanguage(settings.Language);_language=Localization.Language;Notify(nameof(Language));
        if(wasReady)Status=Localization["ReadyStatus"];
        _sidebarCollapsed=settings.SidebarCollapsed;Notify(nameof(SidebarCollapsed));Notify(nameof(SidebarWidth));
        CommandManager.InvalidateRequerySuggested();
    }
    private void Support()
    {
        if(!Confirm("Bundle berisi versi aplikasi/Windows dan ringkasan status 50 perubahan terakhir (ID, status, waktu). Tidak berisi command startup, backup mentah, token, report scan, atau file pribadi.\n\nSimpan ZIP lokal?","Preview support bundle"))return;
        var dialog=new SaveFileDialog{Filter="ZIP|*.zip",FileName=$"HyperBoostX-support-{DateTime.Now:yyyyMMdd-HHmmss}.zip"};if(dialog.ShowDialog()!=true)return;
        try
        {
            using var stream=new FileStream(dialog.FileName,FileMode.Create);using var zip=new ZipArchive(stream,ZipArchiveMode.Create);
            using var writer=new StreamWriter(zip.CreateEntry("support.json").Open());
            writer.Write(Json.Write(new{App="HyperBoostX 3.0.0",Release="Development — Stable gates pending",OS=Environment.OSVersion.VersionString,Changes=Runtime.Journal.History(50).Select(c=>new{c.Id,c.ActionId,c.Status,c.StartedAt,c.CompletedAt})}));
            Status="Support bundle disimpan lokal.";
        }catch(Exception e){Status="Support bundle gagal: "+e.Message;}
    }
    private static bool Confirm(string text,string title)=>MessageBox.Show(text,title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    public string? LastUnhandledTaskError { get; private set; }
    private Task? _lastObservedTask;
    internal Task RunAsync(Func<CancellationToken,Task> task)=>Execute(task);
    private void Run(Func<CancellationToken,Task> task)=>ObserveBackgroundTask(Execute(task),"ShellCommand");
    private Task ObserveBackgroundTask(Task task,string source)
    {
        _lastObservedTask=task;
        _ = task.ContinueWith(t =>
        {
            if (t.Exception is null) return;
            var baseEx = t.Exception.GetBaseException();
            LastUnhandledTaskError = ReportExport.Redact($"HBX-ASYNC-{source.ToUpperInvariant()}: {baseEx.GetType().Name}: {baseEx.Message}");
            System.Diagnostics.Trace.TraceError($"[HyperBoostX] {LastUnhandledTaskError}");
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is not null && !dispatcher.HasShutdownStarted)
                dispatcher.BeginInvoke(() => { Status = LastUnhandledTaskError; Notify(nameof(LastUnhandledTaskError)); });
        }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return task;
    }
    private async Task Execute(Func<CancellationToken,Task> task)
    {
        if(Busy)return;Busy=true;using var cts=new CancellationTokenSource(TimeSpan.FromMinutes(3));_cts=cts;
        try{await task(cts.Token);}catch(OperationCanceledException){Status=Localization["OperationCancelledSafe"];RouteWorkflowStatus=$"Error: {Status}";}catch(Exception e){Status=ReportExport.Redact(e.Message);RouteWorkflowStatus=$"Error: {Status}";Detail=Expert?ReportExport.Redact(e.ToString()):Localization["OperationFailedHint"];await RecordOperationFailure(e);}
        finally{_cts=null;Busy=false;}
    }
    public void Stop(){_cts?.Cancel();_gameWatchCts?.Cancel();_automationEvalCts?.Cancel();}
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify([CallerMemberName]string? name=null)=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(name));
}
