using System.ComponentModel;
using Drawing=System.Drawing;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using HyperBoostX.Core;
using WinForms=System.Windows.Forms;

namespace HyperBoostX.App;

public sealed class InverseBoolConverter:IValueConverter
{
    public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>value is not true;
    public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>value is not true;
}
public sealed class SafeIntConverter:IValueConverter
{
    public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>value is int i?i.ToString(CultureInfo.InvariantCulture):value?.ToString()??"";
    public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>int.TryParse(value?.ToString()?.Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out var parsed)?parsed:Binding.DoNothing;
}
public sealed class SafeLongConverter:IValueConverter
{
    public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>value is long l?l.ToString(CultureInfo.InvariantCulture):value?.ToString()??"";
    public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>long.TryParse(value?.ToString()?.Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out var parsed)?parsed:Binding.DoNothing;
}
public sealed class SafeDoubleConverter:IValueConverter
{
    public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>value is double d?d.ToString(CultureInfo.InvariantCulture):value?.ToString()??"";
    public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>double.TryParse(value?.ToString()?.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out var parsed)&&double.IsFinite(parsed)?parsed:Binding.DoNothing;
}
internal sealed class FriendlyActionNameConverter:IMultiValueConverter
{
    public object Convert(object[] values,Type targetType,object parameter,CultureInfo culture)
    {
        var actionId=values.Length>0?values[0] as string??"":"";
        if(values.Length>2&&values[2] is ShellViewModel vm)return vm.FormatFriendlyActionName(actionId);
        return ShellViewModel.HumanizeActionId(actionId);
    }
    public object[] ConvertBack(object value,Type[] targetTypes,object parameter,CultureInfo culture)=>throw new NotSupportedException();
}
internal readonly record struct WindowPosition(double Left,double Top,double Width,double Height,bool Maximized);
internal static class WindowBoundsHelper
{
    public static bool TryRestoreBounds(WindowPosition saved,Rect virtualScreen,double minWidth,double minHeight,out Rect clamped,out bool maximized)
    {
        clamped=Rect.Empty;maximized=false;
        if(!double.IsFinite(saved.Left)||!double.IsFinite(saved.Top)||!double.IsFinite(saved.Width)||!double.IsFinite(saved.Height))return false;
        if(virtualScreen.IsEmpty||!double.IsFinite(virtualScreen.Left)||!double.IsFinite(virtualScreen.Top)||!double.IsFinite(virtualScreen.Width)||!double.IsFinite(virtualScreen.Height))return false;
        if(virtualScreen.Width<minWidth||virtualScreen.Height<minHeight)return false;
        if(saved.Width<minWidth||saved.Height<minHeight)return false;
        var width=Math.Min(saved.Width,virtualScreen.Width);
        var height=Math.Min(saved.Height,virtualScreen.Height);
        var left=Math.Clamp(saved.Left,virtualScreen.Left,virtualScreen.Right-width);
        var top=Math.Clamp(saved.Top,virtualScreen.Top,virtualScreen.Bottom-height);
        clamped=new Rect(left,top,width,height);
        maximized=saved.Maximized;
        return true;
    }
}
public partial class MainWindow:Window
{
    private readonly ShellViewModel _vm;
    private WinForms.ContextMenuStrip? _trayMenu;
    private Drawing.Icon? _trayImage;
    private WinForms.NotifyIcon? _trayIcon;
    public MainWindow(ShellViewModel vm,bool initializeOnLoad=true)
    {
        _vm=vm;InitializeComponent();DataContext=vm;
        vm.Localization.PropertyChanged+=RefreshTrayLabels;
        vm.PropertyChanged+=OnViewModelPropertyChanged;
        try
        {
            var state=vm.Runtime.Journal.GetSetting("window");
            if(state!="")
            {
                var saved=Json.Read<WindowPosition>(state);
                var desktop=new Rect(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenTop,SystemParameters.VirtualScreenWidth,SystemParameters.VirtualScreenHeight);
                if(WindowBoundsHelper.TryRestoreBounds(saved,desktop,MinWidth,MinHeight,out var restored,out var maximized))
                {WindowStartupLocation=WindowStartupLocation.Manual;Left=restored.Left;Top=restored.Top;Width=restored.Width;Height=restored.Height;if(maximized)WindowState=WindowState.Maximized;}
            }
        }catch(Exception e)when(e is System.Text.Json.JsonException or ArgumentException){}
        if(initializeOnLoad)Loaded+=(_,_)=>{EnsureTrayInitialized();vm.Initialize();vm.StartTelemetry();};
        Closed+=(_,_)=>{vm.StopTelemetry();vm.PropertyChanged-=OnViewModelPropertyChanged;vm.Localization.PropertyChanged-=RefreshTrayLabels;if(_trayIcon is not null){_trayIcon.Visible=false;_trayIcon.Dispose();_trayIcon=null;}_trayMenu?.Dispose();_trayMenu=null;_trayImage?.Dispose();_trayImage=null;};
        PreviewKeyDown+=(_,e)=>
        {
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            if(key==Key.K&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){SearchBox.Focus();SearchBox.SelectAll();e.Handled=true;}
            else if(key==Key.P&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)&&vm.OpenCommandPaletteCommand.CanExecute(null)){vm.OpenCommandPaletteCommand.Execute(null);e.Handled=true;}
            else if(key==Key.Left&&Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)&&vm.GoBackCommand.CanExecute(null)){vm.GoBackCommand.Execute(null);e.Handled=true;}
            else if(key==Key.Right&&Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)&&vm.GoForwardCommand.CanExecute(null)){vm.GoForwardCommand.Execute(null);e.Handled=true;}
            else if(key==Key.F5&&!vm.Busy&&vm.IsDiagnostic&&vm.ScanCommand.CanExecute(null)){vm.ScanCommand.Execute(null);e.Handled=true;}
            else if(key==Key.Escape&&vm.IsCommandPaletteOpen){vm.CloseCommandPaletteCommand.Execute(null);e.Handled=true;}
            else if(key==Key.Escape&&SearchBox.IsKeyboardFocusWithin&&vm.HasSearchQuery){vm.ClearSearchCommand.Execute(null);e.Handled=true;}
            else if(key==Key.Enter&&SearchBox.IsKeyboardFocusWithin&&!vm.IsCommandPaletteOpen&&vm.SelectFirstSearchResultCommand.CanExecute(null)){vm.SelectFirstSearchResultCommand.Execute(null);e.Handled=true;}
            else if(key==Key.Enter&&vm.IsCommandPaletteOpen&&vm.ExecuteCommandPaletteSelectionCommand.CanExecute(null)){vm.ExecuteCommandPaletteSelectionCommand.Execute(null);e.Handled=true;}
        };
        SizeChanged+=(_,e)=>vm.ApplyResponsiveWidth(e.NewSize.Width);
        Closing+=(_,e)=>
        {
            if(vm.Busy){e.Cancel=true;vm.Stop();vm.Status=vm.Localization["ClosingWhileBusyStatus"];return;}
            if(vm.HasGamingSession&&MessageBox.Show("Sesi gaming belum dipulihkan. Menutup aplikasi menghentikan auto-restore. Pilih No lalu Game Library > Restore session untuk memulihkan sekarang.\n\nTetap tutup dan simpan recovery untuk sesi berikutnya?","Gaming session",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes){e.Cancel=true;return;}
            var raw=RestoreBounds;
            var b=(double.IsFinite(raw.Left)&&double.IsFinite(raw.Top)&&double.IsFinite(raw.Width)&&double.IsFinite(raw.Height)&&raw.Width>0&&raw.Height>0)
                ?raw:new Rect(Left,Top,ActualWidth,ActualHeight);
            if(double.IsFinite(b.Left)&&double.IsFinite(b.Top)&&double.IsFinite(b.Width)&&double.IsFinite(b.Height)&&b.Width>0&&b.Height>0)
            {
                try{vm.Runtime.Journal.SetSetting("window",Json.Write(new WindowPosition(b.Left,b.Top,b.Width,b.Height,WindowState==WindowState.Maximized)));}
                catch(Exception){/* Closing must remain available if settings storage fails. */}
            }
        };
    }
    private void EnsureTrayInitialized()
    {
        if(_trayIcon is not null)return;
        _trayImage=Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath??throw new InvalidOperationException("The application executable path is unavailable."))
            ??throw new InvalidOperationException("The application icon could not be loaded for the system tray.");
        _trayMenu=new WinForms.ContextMenuStrip();
        _trayMenu.Items.Add(_vm.Localization["TrayShow"],null,(_,_)=>RestoreFromTray());
        _trayMenu.Items.Add(new WinForms.ToolStripSeparator());
        _trayMenu.Items.Add(_vm.Localization["TrayExit"],null,(_,_)=>Close());
        _trayIcon=new WinForms.NotifyIcon{Icon=_trayImage,Text="HyperBoostX V3",ContextMenuStrip=_trayMenu,Visible=true};
        _trayIcon.DoubleClick+=(_,_)=>RestoreFromTray();
    }
    private void RestoreFromTray()
    {
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Show();Activate();
    }
    private void OnViewModelPropertyChanged(object? sender,PropertyChangedEventArgs e)
    {
        if(e.PropertyName is nameof(ShellViewModel.Selected) or nameof(ShellViewModel.ActiveRouteTab))
            MainContentScrollViewer?.ScrollToTop();
        else if(e.PropertyName==nameof(ShellViewModel.IsCommandPaletteOpen)&&_vm.IsCommandPaletteOpen)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(()=>{CommandPaletteInput.Focus();CommandPaletteInput.SelectAll();}));
    }
    private void CommandPaletteBackdrop_MouseLeftButtonDown(object sender,MouseButtonEventArgs e)
    {
        if(ReferenceEquals(e.OriginalSource,sender)&&_vm.IsCommandPaletteOpen)
            _vm.CloseCommandPaletteCommand.Execute(null);
    }
    private void CommandPaletteResults_MouseDoubleClick(object sender,MouseButtonEventArgs e)
    {
        if(_vm.ExecuteCommandPaletteSelectionCommand.CanExecute(null))
            _vm.ExecuteCommandPaletteSelectionCommand.Execute(null);
    }
    private void RefreshTrayLabels(object? sender,PropertyChangedEventArgs e)
    {
        if(e.PropertyName is not ("Language" or "Item[]")||_trayMenu is null||_trayMenu.Items.Count<3)return;
        _trayMenu.Items[0].Text=_vm.Localization["TrayShow"];
        _trayMenu.Items[2].Text=_vm.Localization["TrayExit"];
    }
}
