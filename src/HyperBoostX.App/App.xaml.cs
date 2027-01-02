using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Interop;
using HyperBoostX.Windows;
using HyperBoostX.Core;

namespace HyperBoostX.App;

public partial class App:System.Windows.Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _activationSignal;
    private CancellationTokenSource? _activationShutdown;
    private string? _root;
    private bool _ownsMutex;
    static App()
    {
        EventManager.RegisterClassHandler(typeof(ScrollBar), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnScrollBarLoaded));
        EventManager.RegisterClassHandler(typeof(RepeatButton), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnRepeatButtonLoaded));
    }

    private static void OnScrollBarLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is DependencyObject root) LabelScrollBarButtons(root);
    }

    private static void OnRepeatButtonLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is RepeatButton rb) LabelRepeatButton(rb);
    }

    private static void LabelRepeatButton(RepeatButton rb)
    {
        if (!string.IsNullOrWhiteSpace(AutomationProperties.GetName(rb))) return;
        var autoId = AutomationProperties.GetAutomationId(rb);
        var key = !string.IsNullOrWhiteSpace(rb.Name) ? rb.Name : autoId;
        var label = key switch
        {
            "PART_LineUpButton" => "Scroll up",
            "PART_LineDownButton" => "Scroll down",
            "PART_LineLeftButton" => "Scroll left",
            "PART_LineRightButton" => "Scroll right",
            "PageUp" => "Page up",
            "PageDown" => "Page down",
            _ => rb.Command == ScrollBar.PageUpCommand ? "Page up"
               : rb.Command == ScrollBar.PageDownCommand ? "Page down"
               : rb.Command == ScrollBar.LineUpCommand ? "Scroll up"
               : rb.Command == ScrollBar.LineDownCommand ? "Scroll down"
               : rb.Command == ScrollBar.LineLeftCommand ? "Scroll left"
               : rb.Command == ScrollBar.LineRightCommand ? "Scroll right"
               : rb.Command == ScrollBar.PageLeftCommand ? "Page left"
               : rb.Command == ScrollBar.PageRightCommand ? "Page right"
               : "Scroll control"
        };
        AutomationProperties.SetName(rb, label);
    }

    private static void LabelScrollBarButtons(DependencyObject node)
    {
        var count = VisualTreeHelper.GetChildrenCount(node);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is RepeatButton rb) LabelRepeatButton(rb);
            LabelScrollBarButtons(child);
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        base.OnStartup(e);
        string? qaRoot=null;var safeMode=false;
        for(var i=0;i<e.Args.Length;i++)
        {
            if(e.Args[i]=="--data-dir"&&i+1<e.Args.Length){qaRoot=Path.GetFullPath(e.Args[++i]);}
            else if(e.Args[i]=="--safe-mode"){safeMode=true;}
        }
        var resolvedRoot=Runtime.ResolveDefaultDataRoot(qaRoot,AppContext.BaseDirectory);
        var instanceSuffix=qaRoot is not null
            ?".QA."+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(qaRoot.ToUpperInvariant()))[..8])
            :Runtime.IsPortableDirectory(AppContext.BaseDirectory)
                ?".PORTABLE."+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(resolvedRoot.ToUpperInvariant()))[..8])
                :"";
        var mutexName="Local\\HyperBoostX.v3.Desktop"+instanceSuffix;
        var activationName="Local\\HyperBoostX.v3.Activate"+instanceSuffix;
        _mutex=new Mutex(false,mutexName);
        try{_ownsMutex=_mutex.WaitOne(0);}
        catch(AbandonedMutexException){_ownsMutex=true;}
        if(!_ownsMutex)
        {
            if(!SignalExistingInstance(activationName))
                MessageBox.Show("HyperBoostX sudah berjalan, tetapi jendela aktif tidak dapat dijangkau. Tidak ada instans kedua yang dibuka.","HyperBoostX");
            Shutdown();return;
        }
        DispatcherUnhandledException+=(_,args)=>{Log(args.Exception);MessageBox.Show(ReportExport.Redact(args.Exception.Message),"HyperBoostX — operation failed");args.Handled=true;};
        try
        {
            _activationSignal=new EventWaitHandle(false,EventResetMode.AutoReset,activationName);
            _activationShutdown=new CancellationTokenSource();
            // Explicit isolated directory for QA; never changes Windows state by itself.
            var runtime=new Runtime(qaRoot);_root=runtime.Journal.Root;
            SetTheme(runtime.Journal.GetSetting("theme","Dark"));
            var vm=new ShellViewModel(runtime);
            if(safeMode)vm.EnterSafeRecoveryMode();
            var window=new MainWindow(vm);MainWindow=window;window.Show();
            _=Task.Run(()=>WaitForActivation(_activationShutdown.Token));
        }
        catch(Exception ex){Log(ex);MessageBox.Show("Aplikasi belum dapat dibuka. "+ReportExport.Redact(ex.Message)+"\nData recovery tetap dipertahankan. Gunakan hbx.exe untuk diagnosis.","HyperBoostX",MessageBoxButton.OK,MessageBoxImage.Error);Shutdown(1);}
    }
    private static bool SignalExistingInstance(string eventName)
    {
        var deadline=DateTime.UtcNow.AddSeconds(2);
        do
        {
            try{using var signal=EventWaitHandle.OpenExisting(eventName);signal.Set();return true;}
            catch(WaitHandleCannotBeOpenedException){Thread.Sleep(50);}
            catch(UnauthorizedAccessException){return false;}
        }while(DateTime.UtcNow<deadline);
        return false;
    }
    private void WaitForActivation(CancellationToken cancellationToken)
    {
        try
        {
            while(!cancellationToken.IsCancellationRequested)
            {
                if(!_activationSignal!.WaitOne(250))continue;
                if(cancellationToken.IsCancellationRequested||Dispatcher.HasShutdownStarted)return;
                try{Dispatcher.BeginInvoke(new Action(ActivateMainWindow));}
                catch(InvalidOperationException)when(cancellationToken.IsCancellationRequested||Dispatcher.HasShutdownStarted){return;}
            }
        }
        catch(ObjectDisposedException)when(cancellationToken.IsCancellationRequested){}
    }
    private void ActivateMainWindow()
    {
        if(MainWindow is not Window window)return;
        if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
        if(!window.IsVisible)window.Show();
        window.Activate();
        var handle=new WindowInteropHelper(window).Handle;
        if(handle!=IntPtr.Zero)SetForegroundWindow(handle);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);
    public static void SetTheme(string theme)
    {
        var r=Current.Resources;
        if(SystemParameters.HighContrast)
        {
            r["BackgroundBrush"]=SystemColors.WindowBrush;r["Background2Brush"]=SystemColors.WindowBrush;r["SidebarBrush"]=SystemColors.WindowBrush;r["SurfaceBrush"]=SystemColors.WindowBrush;r["PanelBrush"]=SystemColors.WindowBrush;r["Surface3Brush"]=SystemColors.WindowBrush;
            r["TextBrush"]=SystemColors.WindowTextBrush;r["SubTextBrush"]=SystemColors.WindowTextBrush;r["MutedBrush"]=SystemColors.WindowTextBrush;r["BorderBrush"]=SystemColors.WindowTextBrush;r["Border2Brush"]=SystemColors.WindowTextBrush;
            r["AccentBrush"]=SystemColors.HighlightBrush;r["AccentForegroundBrush"]=SystemColors.HighlightTextBrush;r["AccentSurfaceBrush"]=SystemColors.HighlightBrush;r["AccentSoftBrush"]=SystemColors.HighlightBrush;
            r["HeroBorderBrush"]=SystemColors.HighlightBrush;r["BlueBrush"]=SystemColors.HighlightBrush;r["CyanBrush"]=SystemColors.HighlightBrush;
            r["GoodBrush"]=SystemColors.WindowTextBrush;r["WarningBrush"]=SystemColors.WindowTextBrush;r["DangerBrush"]=SystemColors.WindowTextBrush;
            r["SafetyCardBackgroundBrush"]=SystemColors.WindowBrush;r["SafetyCardBorderBrush"]=SystemColors.HighlightBrush;r["HeroBackgroundBrush"]=SystemColors.WindowBrush;r["NavActiveBackgroundBrush"]=SystemColors.HighlightBrush;
            r["AvatarBackgroundBrush"]=SystemColors.HighlightBrush;r["AvatarForegroundBrush"]=SystemColors.HighlightTextBrush;r["ModalBackdropBrush"]=SystemColors.WindowBrush;return;
        }
        var light=theme=="Light";
        void Set(string key,string color)=>r[key]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        Set("BackgroundBrush",light?"#F3F6FB":"#07101D");
        Set("Background2Brush",light?"#E8EFF8":"#0B1524");
        Set("SidebarBrush",light?"#FFFFFF":"#091322");
        Set("SurfaceBrush",light?"#FFFFFF":"#0E1929");
        Set("PanelBrush",light?"#F5F8FC":"#111F31");
        Set("Surface3Brush",light?"#EAF0F7":"#17273B");
        Set("BorderBrush",light?"#DCE4EF":"#223249");
        Set("Border2Brush",light?"#CBD7E6":"#263A51");
        Set("TextBrush",light?"#14243B":"#EEF5FF");
        Set("SubTextBrush",light?"#556983":"#A2B2C9");
        Set("MutedBrush",light?"#52667D":"#91A5BC");
        Set("AccentBrush",light?"#168F6E":"#69E3B0");
        Set("AccentForegroundBrush",light?"#FFFFFF":"#062920");
        Set("AccentSurfaceBrush",light?"#E3F5EE":"#112B2D");
        Set("AccentSoftBrush",light?"#140F8F69":"#1C69E3B0");
        Set("HeroBorderBrush",light?"#9FD5C5":"#2A5A5C");
        Set("BlueBrush",light?"#1674D3":"#46A6FF");
        Set("CyanBrush",light?"#1388B6":"#65C9F1");
        Set("GoodBrush",light?"#168F6E":"#69E3B0");
        Set("WarningBrush",light?"#B76E24":"#FFB976");
        Set("DangerBrush",light?"#CF4465":"#FF718D");
        Set("SafetyCardBackgroundBrush",light?"#EBF8F3":"#10242A");
        Set("SafetyCardBorderBrush",light?"#9FD5C5":"#2B5E53");
        Set("AvatarForegroundBrush",light?"#0E4B63":"#95DEF9");
        Set("ModalBackdropBrush",light?"#770F1B2D":"#AA000000");
        var avatarBrush=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,1)};
        avatarBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(light?"#D7F1F6":"#153B48"),0));
        avatarBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(light?"#DCE9F8":"#1D3752"),1));
        r["AvatarBackgroundBrush"]=avatarBrush;
        var heroBrush=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,1)};
        heroBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(light?"#E4F6EF":"#11262D"),0));
        heroBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(light?"#EFF5FB":"#0D1929"),0.58));
        heroBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(light?"#F8FBFF":"#0B1524"),1));
        r["HeroBackgroundBrush"]=heroBrush;
        var navActiveBrush=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
        navActiveBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(light?"#22168F6E":"#2269E3B0"),0));
        navActiveBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(light?"#06168F6E":"#0469E3B0"),1));
        r["NavActiveBackgroundBrush"]=navActiveBrush;
    }
    public static bool CrashLogFallbackUsed { get; private set; }
    public static string? LastCrashLogError { get; private set; }

    internal static bool WriteCrashLog(string? root, Exception e, out string? fallbackPath)
    {
        fallbackPath = null;
        var entry = $"{DateTimeOffset.UtcNow:O} HBX-APP-0001 {ReportExport.Redact(e.ToString())}\n";
        try
        {
            if (root == null) return false;
            var p = SafePaths.Under(root, "application.log");
            if (File.Exists(p) && new FileInfo(p).Length > 1024 * 1024) File.Move(p, p + ".previous", true);
            File.AppendAllText(p, entry);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HbxException)
        {
            CrashLogFallbackUsed = true;
            LastCrashLogError = ReportExport.Redact($"{ex.GetType().Name}: {ex.Message}");
            System.Diagnostics.Trace.TraceError($"[HyperBoostX] application.log write failed ({LastCrashLogError}); using fallback channel. Original error: {ReportExport.Redact(e.Message)}");
            try
            {
                fallbackPath = Path.Combine(Path.GetTempPath(), "HyperBoostX-v3-crash-fallback.log");
                if (File.Exists(fallbackPath) && new FileInfo(fallbackPath).Length > 512 * 1024)
                    File.WriteAllText(fallbackPath, "");
                File.AppendAllText(fallbackPath, $"[FALLBACK primary-log-failed={LastCrashLogError}] {entry}");
                return false;
            }
            catch (Exception fbEx) when (fbEx is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceError($"[HyperBoostX] Fallback crash log also unavailable: {ReportExport.Redact(fbEx.Message)}");
                fallbackPath = null;
                return false;
            }
        }
    }

    private void Log(Exception e) => WriteCrashLog(_root, e, out _);
    protected override void OnExit(ExitEventArgs e)
    {
        _activationShutdown?.Cancel();
        _activationSignal?.Dispose();
        _activationShutdown?.Dispose();
        if(_ownsMutex)_mutex?.ReleaseMutex();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
