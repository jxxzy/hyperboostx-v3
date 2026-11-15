using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using HyperBoostX.Windows;
using HyperBoostX.Core;

namespace HyperBoostX.App;

public partial class App:System.Windows.Application
{
    private Mutex? _mutex;
    private string? _root;
    protected override void OnStartup(StartupEventArgs e)
    {
        System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        base.OnStartup(e);
        string? qaRoot=e.Args.Length==2&&e.Args[0]=="--data-dir"?Path.GetFullPath(e.Args[1]):null;
        var mutexName=qaRoot is null?"Local\\HyperBoostX.v3.Desktop":
            "Local\\HyperBoostX.v3.Desktop.QA."+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(qaRoot.ToUpperInvariant()))[..8]);
        _mutex=new Mutex(true,mutexName,out var created);
        if(!created){MessageBox.Show("HyperBoostX sudah terbuka di sesi Windows ini.","HyperBoostX");Shutdown();return;}
        DispatcherUnhandledException+=(_,args)=>{Log(args.Exception);MessageBox.Show(ReportExport.Redact(args.Exception.Message),"HyperBoostX — operation failed");args.Handled=true;};
        try
        {
            // Explicit isolated directory for QA; never changes Windows state by itself.
            var runtime=new Runtime(qaRoot);_root=runtime.Journal.Root;
            SetTheme(runtime.Journal.GetSetting("theme","Dark"));
            var vm=new ShellViewModel(runtime);var window=new MainWindow(vm);MainWindow=window;window.Show();
        }
        catch(Exception ex){Log(ex);MessageBox.Show("Aplikasi belum dapat dibuka. "+ReportExport.Redact(ex.Message)+"\nData recovery tetap dipertahankan. Gunakan hbx.exe untuk diagnosis.","HyperBoostX",MessageBoxButton.OK,MessageBoxImage.Error);Shutdown(1);}
    }
    public static void SetTheme(string theme)
    {
        var r=Current.Resources;
        if(SystemParameters.HighContrast)
        {
            r["BackgroundBrush"]=SystemColors.WindowBrush;r["SurfaceBrush"]=SystemColors.WindowBrush;r["PanelBrush"]=SystemColors.WindowBrush;
            r["TextBrush"]=SystemColors.WindowTextBrush;r["MutedBrush"]=SystemColors.WindowTextBrush;r["BorderBrush"]=SystemColors.WindowTextBrush;
            r["AccentBrush"]=SystemColors.HighlightBrush;r["AccentForegroundBrush"]=SystemColors.HighlightTextBrush;
            r["AccentSurfaceBrush"]=SystemColors.HighlightBrush;r["BlueBrush"]=SystemColors.HighlightBrush;
            r["WarningBrush"]=SystemColors.WindowTextBrush;r["DangerBrush"]=SystemColors.WindowTextBrush;return;
        }
        var light=theme=="Light";
        void Set(string key,string color)=>r[key]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        Set("BackgroundBrush",light?"#EEF3F8":"#0B1017");Set("SurfaceBrush",light?"#FFFFFF":"#111923");Set("PanelBrush",light?"#F5F8FB":"#151F2B");
        Set("TextBrush",light?"#172333":"#E8F0F7");Set("MutedBrush",light?"#526679":"#8DA1B4");Set("BorderBrush",light?"#D8E2EC":"#273647");
        Set("AccentBrush",light?"#087E72":"#5EEAD4");Set("AccentForegroundBrush",light?"#FFFFFF":"#062622");Set("AccentSurfaceBrush",light?"#DEF6EF":"#173C3B");
        Set("BlueBrush",light?"#1769BC":"#67A9FF");Set("WarningBrush",light?"#98600A":"#F6C16B");Set("DangerBrush",light?"#B32642":"#FC8493");
    }
    private void Log(Exception e)
    {
        try{if(_root==null)return;var p=SafePaths.Under(_root,"application.log");if(File.Exists(p)&&new FileInfo(p).Length>1024*1024)File.Move(p,p+".previous",true);File.AppendAllText(p,$"{DateTimeOffset.UtcNow:O} HBX-APP-0001 {ReportExport.Redact(e.ToString())}\n");}catch(IOException){}
    }
    protected override void OnExit(ExitEventArgs e){_mutex?.Dispose();base.OnExit(e);}
}
