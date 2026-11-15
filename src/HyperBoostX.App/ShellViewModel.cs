using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Microsoft.Win32;

namespace HyperBoostX.App;

public sealed class Command(Action execute,Func<bool>? can=null):ICommand
{
    public bool CanExecute(object? parameter)=>can?.Invoke()??true;
    public void Execute(object? parameter)=>execute();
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
    private ActionInfo? _selectedAction;
    private Fact? _selectedFact;
    private PowerPlan? _selectedPlan;
    private StartupEntry? _selectedStartup;
    private Change? _selectedChange;
    private Handoff? _selectedHandoff;
    private string _theme;
    private string _goal;
    private string _mode;
    private string _language;
    private string _host="1.1.1.1";
    private string _detail="";
    public static IReadOnlyList<Navigation> AllNavigation {get;}=FeatureRouteCatalog.All;
    public ObservableCollection<Navigation> Navigation {get;}=new(AllNavigation);
    public ICollectionView NavigationView {get;}
    public ObservableCollection<Fact> Facts {get;}=[];
    public ICollectionView FactsView {get;}
    public ObservableCollection<Finding> Findings {get;}=[];
    public ObservableCollection<ActionInfo> Actions {get;}=[];
    public ObservableCollection<PowerPlan> Plans {get;}=[];
    public ObservableCollection<StartupEntry> StartupItems {get;}=[];
    public ObservableCollection<Change> History {get;}=[];
    public ObservableCollection<DiagnosticReport> Reports {get;}=[];
    public DiagnosticReport? SelectedReport{get=>_report;set{if(value==null)return;Show(value);Notify();}}
    public ObservableCollection<Handoff> Tools {get;}=[];
    public LocalizationService Localization {get;}
    public IReadOnlyList<LanguageOption> LanguageOptions=>LocalizationService.Languages;
    public string[] Themes {get;}=["Dark","Light"];
    public string[] Goals {get;}=["Everyday","Gaming","Streaming","Music Production","Video Editing","Battery Life","Troubleshooting"];
    public string[] Modes {get;}=["Beginner","Advanced","Expert"];
    public string Theme{get=>_theme;set{_theme=value;Runtime.Journal.SetSetting("theme",value);App.SetTheme(value);Notify();}}
    public string Goal{get=>_goal;set{_goal=value;Runtime.Journal.SetSetting("goal",value);Notify();}}
    public string Mode{get=>_mode;set{_mode=value;Runtime.Journal.SetSetting("mode",value);Notify();Notify(nameof(Expert));}}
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
            foreach(var name in new[]{nameof(RouteStatus),nameof(SafetyStatus),nameof(SafetyDetail),nameof(ActionDescription),nameof(ObservationSummary),nameof(FactDetails),nameof(LiveCpu),nameof(LiveMemory),nameof(LiveNetwork),nameof(LiveUptime),nameof(UptimeText),nameof(TelemetryStatus)})Notify(name);
        }
    }
    public bool Expert=>Mode=="Expert";
    public string Host{get=>_host;set{_host=value;Notify();}}
    public bool Busy{get=>_busy;private set{_busy=value;Notify();CommandManager.InvalidateRequerySuggested();}}
    public string Status{get=>_status;set{_status=value;Notify();}}
    public string Detail{get=>_detail;set{_detail=value;Notify();Notify(nameof(HasDetail));}}
    public bool SidebarCollapsed{get=>_sidebarCollapsed;private set{if(_sidebarCollapsed==value)return;_sidebarCollapsed=value;Runtime.Journal.SetSetting("sidebar-collapsed",value.ToString());Notify();Notify(nameof(SidebarWidth));}}
    public GridLength SidebarWidth=>new(SidebarCollapsed?64:252);
    public string SurfaceTitle=>FeatureRouteCatalog.BindingFor(Title).Surface;
    public NativeRouteBinding RouteBinding=>FeatureRouteCatalog.BindingFor(Title);
    public string RouteStatus=>Localization[RouteBinding.Support switch{RouteSupport.Implemented=>"ImplementedStatus",RouteSupport.Limited=>"LimitedStatus",_=>"UnavailableStatus"}];
    public bool IsRouteLimited=>RouteBinding.Support!=RouteSupport.Implemented;
    public string RouteDetail=>RouteBinding.Detail;
    public string FeatureId=>Selected?.FeatureId??"";
    public IReadOnlyList<string> RouteFeatures=>Selected?.Features??[];
    public string Breadcrumb=>Selected is {} page?$"HYPERBOOSTX / {page.Group}":"HYPERBOOSTX / COMMAND CENTER";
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
    public string Search{get=>_search;set{_search=value;Notify();Navigation.Clear();foreach(var n in AllNavigation.Where(n=>(n.Name+" "+n.Aliases+" "+n.Group).Contains(value,StringComparison.OrdinalIgnoreCase)))Navigation.Add(n);}}
    public Navigation? Selected{get=>_selected;set{if(value==null||value==_selected||Busy)return;_selected=value;Runtime.Journal.SetSetting("last-page",value.Name);Runtime.Journal.SetSetting("last-feature",value.FeatureId);Notify();LoadPage();}}
    public ActionInfo? SelectedAction{get=>_selectedAction;set{_selectedAction=value;Notify();Notify(nameof(ActionDescription));CommandManager.InvalidateRequerySuggested();}}
    public PowerPlan? SelectedPlan{get=>_selectedPlan;set{_selectedPlan=value;Notify();}}
    public StartupEntry? SelectedStartup{get=>_selectedStartup;set{_selectedStartup=value;Notify();}}
    public Change? SelectedChange{get=>_selectedChange;set{_selectedChange=value;Notify();if(value!=null)Detail=$"{value.ActionId}\nTarget: {value.Target}\nBefore: {value.Before}\nRequested: {value.Desired}\nObserved: {value.Observed}\n{value.Message}";CommandManager.InvalidateRequerySuggested();}}
    public Handoff? SelectedHandoff{get=>_selectedHandoff;set{_selectedHandoff=value;Notify();CommandManager.InvalidateRequerySuggested();}}
    public string Title=>Selected?.Name??"Dashboard";
    public string Subtitle=>Selected?.Description??"";
    public string ActionDescription=>SelectedAction==null?Localization["SelectChangeToReview"]:$"{SelectedAction.Description}\n{Localization["Scope"]}: {SelectedAction.Scope} · {Localization["Risk"]}: {SelectedAction.Risk} · {Localization["Restart"]}: {SelectedAction.Restart}";
    public bool IsDashboard=>SurfaceTitle=="Dashboard";
    public bool HasActions=>Actions.Count>0;
    public bool HasTools=>Tools.Count>0;
    public bool IsPower=>SurfaceTitle=="Power";
    public bool IsStartup=>SurfaceTitle=="Startup";
    public bool IsNetwork=>SurfaceTitle=="Network"&&RouteBinding.Support!=RouteSupport.Unsupported;
    public bool IsRestore=>SurfaceTitle=="Restore";
    public bool IsSettings=>SurfaceTitle=="Settings";
    public bool IsReports=>SurfaceTitle=="Reports";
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
    public ICommand SmartScanCommand{get;}
    public ICommand OptimizeCommand{get;}
    public ICommand RestoreCommand{get;}
    public ICommand ToggleSidebarCommand{get;}
    public ICommand NotificationsCommand{get;}
    public ICommand HelpCommand{get;}
    public ICommand AboutCommand{get;}
    public ShellViewModel(Runtime runtime)
    {
        Runtime=runtime;_theme=runtime.Journal.GetSetting("theme","Dark");_goal=runtime.Journal.GetSetting("goal","Everyday");_mode=runtime.Journal.GetSetting("mode","Beginner");
        var savedLanguage=runtime.Journal.GetSetting("language","id-ID");
        var startupLanguage=LocalizationService.Languages.Any(language=>string.Equals(language.Code,savedLanguage,StringComparison.OrdinalIgnoreCase))?savedLanguage:"id-ID";
        Localization=new LocalizationService(startupLanguage);
        _language=Localization.Language;
        _status=Localization["ReadyStatus"];
        _sidebarCollapsed=bool.TryParse(runtime.Journal.GetSetting("sidebar-collapsed"),out var collapsed)&&collapsed;
        NavigationView=CollectionViewSource.GetDefaultView(Navigation);NavigationView.GroupDescriptions?.Add(new PropertyGroupDescription("Group"));
        FactsView=CollectionViewSource.GetDefaultView(Facts);FactsView.Filter=MatchesFact;
        Facts.CollectionChanged+=(_,_)=>Notify(nameof(HasFacts));
        ScanCommand=new Command(()=>Run(Scan),()=>!Busy&&IsDiagnostic&&RouteBinding.Support!=RouteSupport.Unsupported);
        CancelCommand=new Command(()=>_cts?.Cancel(),()=>Busy);
        ApplyCommand=new Command(()=>Run(Apply),()=>!Busy&&RouteBinding.Support!=RouteSupport.Unsupported&&SelectedAction!=null&&(!IsStartup||SelectedStartup!=null)&&(!IsPower||SelectedPlan!=null)&&(!IsCleanup||SelectedCleanup!=null));
        RollbackCommand=new Command(()=>Run(Rollback),()=>!Busy&&SelectedChange?.Recoverable==true);
        VerifyCommand=new Command(()=>Run(Verify),()=>!Busy&&SelectedChange!=null);
        ExportCommand=new Command(Export,()=>!Busy&&_report!=null);
        SupportCommand=new Command(Support,()=>!Busy);
        PingCommand=new Command(()=>Run(async t=>{var report=await Diagnostics.PingAsync(Host.Trim(),t);t.ThrowIfCancellationRequested();Runtime.Journal.SaveReport(report);Show(report);Status="Pengukuran selesai. Tidak ada pengaturan jaringan yang diubah.";}),()=>!Busy&&IsNetwork);
        ResolveDnsCommand=new Command(()=>Run(async t=>{var report=await Diagnostics.ResolveDnsAsync(Host.Trim(),t);t.ThrowIfCancellationRequested();Runtime.Journal.SaveReport(report);Show(report);Status=Localization["DnsResultRecorded"];}),()=>!Busy&&IsNetwork);
        OpenToolCommand=new Command(()=>{try{if(SelectedHandoff!=null){Handoffs.Open(SelectedHandoff);Status="Alat Windows dibuka. Hasil perubahan di alat eksternal belum diverifikasi HyperBoostX.";}}catch(Exception e){Status=e.Message;}},()=>!Busy&&RouteBinding.Support!=RouteSupport.Unsupported&&SelectedHandoff!=null);
        BackupCommand=new Command(()=>Run(async _=>{await Task.Run(Runtime.Journal.Backup);Status="Backup database lokal selesai.";}),()=>!Busy);
        SmartScanCommand=new Command(()=>{Navigate("Smart Scan");Run(Scan);},()=>!Busy);
        OptimizeCommand=new Command(()=>Navigate("Optimize"),()=>!Busy);
        RestoreCommand=new Command(()=>Navigate("Restore"),()=>!Busy);
        ToggleSidebarCommand=new Command(()=>SidebarCollapsed=!SidebarCollapsed,()=>!Busy);
        NotificationsCommand=new Command(()=>Navigate("Notifications"),()=>!Busy);
        HelpCommand=new Command(()=>Navigate("Knowledge Base"),()=>!Busy);
        AboutCommand=new Command(()=>Navigate("License Center"),()=>!Busy);
        InitializeLegacyFeatures();
        InitializeIntegrations();
        _selected=AllNavigation.FirstOrDefault(page=>page.FeatureId==runtime.Journal.GetSetting("last-feature"))??
                  AllNavigation.FirstOrDefault(page=>page.Name==runtime.Journal.GetSetting("last-page"))??AllNavigation[0];LoadPage();
        if(runtime.Journal.RecoveryNotice!="")Status=runtime.Journal.RecoveryNotice;
    }
    public async void Initialize()
    {
        if(Runtime.Journal.GetSetting("onboarding")!="complete")
        {
            MessageBox.Show("Selamat datang di HyperBoostX v3.\n\n• Scan membaca kondisi PC tanpa optimasi otomatis.\n• Setiap perubahan memerlukan preview dan persetujuan.\n• Backup dan rollback disimpan untuk pengguna Windows ini.\n• Data tersimpan lokal; cloud, AI, analytics, dan upload tidak aktif.\n\nBuild ini belum memenuhi seluruh gate Stable dalam spesifikasi. Fitur yang belum selesai tidak ditampilkan sebagai fitur siap pakai.","Mulai menggunakan HyperBoostX",MessageBoxButton.OK,MessageBoxImage.Information);
            Runtime.Journal.SetSetting("onboarding","complete");
        }
        await Execute(Scan);
        var incomplete=Runtime.Journal.History().Count(c=>c.Status is "Applying" or "IntentPersisted" or "RecoveryRequired" or "RollingBack");
        if(incomplete>0)Status=$"{incomplete} operasi belum selesai ditemukan. Buka Restore untuk memeriksa atau memulihkan.";
        if(Runtime.GamingSessions.Active)Status="Sesi gaming sebelumnya belum dipulihkan. Buka Game Library > Restore session.";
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
    private void LoadPage()
    {
        FactFilter="";SelectedFact=null;_pageReport=null;Facts.Clear();Findings.Clear();Actions.Clear();Tools.Clear();Detail="";
        var surface=SurfaceTitle;
        foreach(var action in Runtime.Engine.Actions.Where(a=>a.Center==surface))Actions.Add(action);SelectedAction=Actions.FirstOrDefault();
        if(RouteBinding.Support!=RouteSupport.Unsupported)
            foreach(var tool in Handoffs.For(surface))Tools.Add(tool);
        SelectedHandoff=Tools.FirstOrDefault();
        if(IsPower){Plans.Clear();try{foreach(var p in PowerAction.Plans())Plans.Add(p);SelectedPlan=Plans.FirstOrDefault(p=>p.Id==PowerAction.Current());}catch(Exception e){Status=e.Message;}}
        if(IsStartup){StartupItems.Clear();try{foreach(var s in Diagnostics.StartupEntries().Where(s=>s.CanDisable&&!s.Protected))StartupItems.Add(s);SelectedStartup=StartupItems.FirstOrDefault();}catch(Exception e){Status=e.Message;}}
        if(IsRestore)RefreshHistory();
        if(IsReports){Reports.Clear();foreach(var report in Runtime.Journal.Reports())Reports.Add(report);if(Reports.FirstOrDefault() is {} latest)SelectedReport=latest;else{_report=null;Notify(nameof(SelectedReport));}}
        if(surface=="Knowledge Base")LoadKnowledge();
        if(surface=="Repair")
        {
            Facts.Add(new("SFC / DISM","Gunakan pemulihan Windows untuk pemeriksaan dan perbaikan sistem. Build ini belum mengeksekusi repair elevated otomatis.","Batas implementasi","Guidance"));
            Facts.Add(new("Sebelum repair","Simpan pekerjaan, periksa backup dan kunci pemulihan BitLocker, gunakan daya AC pada laptop. Jangan hentikan servis keamanan.","Panduan pemulihan","Guidance"));
            Facts.Add(new("Pemulihan HyperBoostX","Perubahan yang dibuat HyperBoostX tersedia pada Restore, terpisah dari Windows System Restore.","Action journal","Guidance"));
        }
        if(surface is "Knowledge Base" or "Repair")Show(new DiagnosticReport(surface,DateTimeOffset.UtcNow,Facts.ToArray(),[]));
        LoadLegacyPage();
        Notify(nameof(ObservationSummary));
        foreach(var name in new[]{nameof(Title),nameof(Subtitle),nameof(Breadcrumb),nameof(SurfaceTitle),nameof(RouteBinding),nameof(RouteStatus),nameof(RouteDetail),nameof(FeatureId),nameof(RouteFeatures),nameof(IsRouteLimited),nameof(IsDashboard),nameof(HasActions),nameof(HasTools),nameof(IsPower),nameof(IsStartup),nameof(IsNetwork),nameof(IsRestore),nameof(IsSettings),nameof(IsReports),nameof(IsDiagnostic),nameof(HasFindings)})Notify(name);
        CommandManager.InvalidateRequerySuggested();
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
    private async Task Scan(CancellationToken token)
    {
        var center=SurfaceTitle;Status=$"Membaca {Title}…";
        var report=await Runtime.Diagnostics.ScanAsync(center,token);token.ThrowIfCancellationRequested();Runtime.Journal.SaveReport(report);
        if(SurfaceTitle==center){Show(report);RefreshTargets();}Status=$"{Title}: {report.Facts.Count} observasi terbaca. Tidak ada konfigurasi Windows yang diubah.";
    }
    private void Show(DiagnosticReport report)
    {
        _report=report;_pageReport=report;SelectedFact=null;Facts.Clear();foreach(var f in report.Facts)Facts.Add(f);Findings.Clear();foreach(var f in report.Findings.OrderBy(f=>Goal=="Gaming"&&f.ActionId?.StartsWith("gaming.",StringComparison.Ordinal)==true?0:1))Findings.Add(f);
        Notify(nameof(HasFindings));Notify(nameof(ObservationSummary));CommandManager.InvalidateRequerySuggested();
    }
    private async Task Apply(CancellationToken token)
    {
        if(SelectedAction==null)return;var a=SelectedAction;var target=a.Id switch{"windows.power.set_plan"=>SelectedPlan?.Id??"","startup.current_user.disable"=>SelectedStartup?.Name??"","storage.temp.quarantine"=>SelectedCleanup?.Path??"",_=>""};
        var preview=await Task.Run(()=>Runtime.Engine.PreviewAsync(a.Id,target,token),token);
        if(!Confirm($"{a.Name}\n\n{a.Description}\n\nScope: {a.Scope}\nRisk: {a.Risk}\nTarget: {(target==""?"Current user's Windows preference":target)}\nBefore: {preview.Before}\nAfter: {preview.Desired}\nRestart: {a.Restart}\n\nBackup disimpan sebelum perubahan. Tidak ada klaim kenaikan FPS.\n\nTerapkan perubahan ini?","Preview perubahan"))return;
        var result=await Task.Run(()=>Runtime.Engine.ApplyAsync(preview.Token,true,null,token),token);Status=$"{result.Status}: {result.Message}";Detail=Json.Write(result);RefreshHistory();RefreshTargets();
        Facts.Clear();Findings.Clear();_pageReport=null;Notify(nameof(HasFindings));Notify(nameof(ObservationSummary));
    }
    private async Task Rollback(CancellationToken token)
    {
        if(SelectedChange is not {} c)return;
        if(!Confirm($"Pulihkan {c.ActionId}?\n\nTarget: {c.Target}\nDiterapkan: {c.Desired}\nKembali ke: {c.Before}\n\nJika ada perubahan di luar aplikasi, pemulihan diblokir.","Konfirmasi restore"))return;
        var result=await Task.Run(()=>Runtime.Engine.RollbackAsync(c.Id,true,token),token);Status=$"{result.Status}: {result.Message}";RefreshHistory();
    }
    private async Task Verify(CancellationToken token)
    {
        if(SelectedChange is not {} c)return;var state=await Task.Run(()=>Runtime.Engine.VerifyAsync(c.Id,token),token);
        Detail=$"Action: {c.ActionId}\nOriginal: {c.Before}\nApplied: {c.Desired}\nCurrent: {state}\n\n"+(state==c.Desired?"Current state matches the applied value.":state==c.Before?"Current state matches the original value.":"External change detected. State preserved.");Status="Kondisi terkini dibaca. Tidak ada perubahan.";
    }
    private void RefreshHistory(){var id=SelectedChange?.Id;History.Clear();foreach(var c in Runtime.Journal.History(10000))History.Add(c);SelectedChange=History.FirstOrDefault(c=>c.Id==id)??History.FirstOrDefault();}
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
    private async void Run(Func<CancellationToken,Task> task)=>await Execute(task);
    private async Task Execute(Func<CancellationToken,Task> task)
    {
        if(Busy)return;Busy=true;using var cts=new CancellationTokenSource(TimeSpan.FromMinutes(3));_cts=cts;
        try{await task(cts.Token);}catch(OperationCanceledException){Status="Operasi dibatalkan pada batas aman. Periksa Restore jika perubahan sempat dimulai.";}catch(Exception e){Status=ReportExport.Redact(e.Message);Detail=Expert?ReportExport.Redact(e.ToString()):"Periksa target dan izin Windows, lalu ulangi scan. Tidak ada keberhasilan yang diasumsikan.";await RecordOperationFailure(e);}
        finally{_cts=null;Busy=false;}
    }
    public void Stop()=>_cts?.Cancel();
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify([CallerMemberName]string? name=null)=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(name));
}
