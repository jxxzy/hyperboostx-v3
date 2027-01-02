using Microsoft.Win32;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed class RegistryAction(string id,string name,string center,string path,string value,int desired,string explanation):ISystemAction
{
    public ActionInfo Info {get;}=new(id,name,center,explanation,"Current user","Low · reversible","Sign out or restart affected app if needed","Windows HKCU Registry");
    public static IEnumerable<RegistryAction> CreateAll()
    {
        yield return new("windows.visual.transparency.disable","Disable transparency","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","EnableTransparency",0,"Turn off Windows transparency. This changes appearance; an FPS gain is not promised.");
        yield return new("windows.visual.transparency.enable","Enable transparency","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","EnableTransparency",1,"Enable Windows transparency for this user.");
        yield return new("windows.visual.taskbar_animations.disable","Disable taskbar animations","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","TaskbarAnimations",0,"Disable taskbar hover and movement animations for this user. Visual preference only; FPS gain is not promised.");
        yield return new("windows.visual.taskbar_animations.enable","Enable taskbar animations","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","TaskbarAnimations",1,"Enable taskbar animations for this user.");
        yield return new("gaming.capture.disable","Disable game capture preference","Gaming",@"Software\Microsoft\Windows\CurrentVersion\GameDVR","AppCaptureEnabled",0,"Disable the current user's game capture preference. Other capture applications remain independent. Restart the game to evaluate behavior.");
        yield return new("gaming.capture.enable","Enable game capture preference","Gaming",@"Software\Microsoft\Windows\CurrentVersion\GameDVR","AppCaptureEnabled",1,"Enable the current user's Windows game capture preference.");
        yield return new("windows.gamemode.enable","Enable Windows Game Mode","Gaming",@"Software\Microsoft\GameBar","AutoGameModeEnabled",1,"Enable Windows Game Mode preference for this user. Actual frame-time effect depends on the game and hardware.");
        yield return new("windows.gamemode.disable","Disable Windows Game Mode","Gaming",@"Software\Microsoft\GameBar","AutoGameModeEnabled",0,"Disable Windows Game Mode preference for this user.");
        yield return new("windows.privacy.advertising_id.disable","Disable Windows advertising ID","Security",@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo","Enabled",0,"Disable the per-user Windows advertising ID preference. Does not weaken Defender, Firewall, or Windows Update.");
        yield return new("windows.privacy.advertising_id.enable","Enable Windows advertising ID","Security",@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo","Enabled",1,"Re-enable the per-user Windows advertising ID preference.");
        yield return new("windows.privacy.tailored_experiences.disable","Disable Windows tailored experiences","Security",@"Software\Microsoft\Windows\CurrentVersion\Privacy","TailoredExperiencesWithDiagnosticDataEnabled",0,"Disable per-user tailored tips and recommendations based on diagnostic data. Does not weaken Windows security.");
        yield return new("windows.privacy.tailored_experiences.enable","Enable Windows tailored experiences","Security",@"Software\Microsoft\Windows\CurrentVersion\Privacy","TailoredExperiencesWithDiagnosticDataEnabled",1,"Re-enable per-user Windows tailored experiences.");
        yield return new("windows.privacy.app_launch_tracking.disable","Disable Start app launch tracking","Security",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","Start_TrackProgs",0,"Disable tracking of app launches to improve Start and search results for this user.");
        yield return new("windows.privacy.app_launch_tracking.enable","Enable Start app launch tracking","Security",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","Start_TrackProgs",1,"Re-enable Start app launch tracking for this user.");
        yield return new("windows.privacy.online_speech.disable","Disable online speech recognition","Security",@"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy","HasAccepted",0,"Disable per-user cloud-based online speech recognition preference.");
        yield return new("windows.privacy.online_speech.enable","Enable online speech recognition","Security",@"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy","HasAccepted",1,"Re-enable per-user cloud-based online speech recognition preference.");
        yield return new("windows.notifications.tips.disable","Disable Windows tips & suggestions","Optimize",@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SubscribedContent-338389Enabled",0,"Disable Windows tips, tricks, and suggestions notifications for this user. Preference only; no FPS gain is promised.");
        yield return new("windows.notifications.tips.enable","Enable Windows tips & suggestions","Optimize",@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SubscribedContent-338389Enabled",1,"Re-enable Windows tips and suggestions notifications for this user.");
        yield return new("windows.gaming.gamebar_tips.disable","Disable Game Bar startup tips","Gaming",@"Software\Microsoft\GameBar","ShowStartupPanel",0,"Hide the Windows Game Bar startup tips banner for this user. Does not remove Game Bar.");
        yield return new("windows.gaming.gamebar_tips.enable","Enable Game Bar startup tips","Gaming",@"Software\Microsoft\GameBar","ShowStartupPanel",1,"Re-enable the Windows Game Bar startup tips banner for this user.");
        yield return new("windows.storage.storage_sense.enable","Enable Windows Storage Sense","Storage",@"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy","01",1,"Enable Windows Storage Sense per-user policy so Windows manages temporary storage according to your Windows Settings.");
        yield return new("windows.storage.storage_sense.disable","Disable Windows Storage Sense","Storage",@"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy","01",0,"Disable Windows Storage Sense per-user policy.");
        yield return new("windows.visual.selection_shadow.disable","Disable translucent selection rectangle","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","ListviewAlphaSelect",0,"Disable translucent File Explorer selection rectangle for this user. Visual preference only; no FPS gain is promised.");
        yield return new("windows.visual.selection_shadow.enable","Enable translucent selection rectangle","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","ListviewAlphaSelect",1,"Re-enable translucent File Explorer selection rectangle for this user.");
        yield return new("windows.explorer.sync_notifications.disable","Disable File Explorer sync provider notifications","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","ShowSyncProviderNotifications",0,"Disable promotional sync provider banners inside File Explorer for this user. Does not disable OneDrive sync.");
        yield return new("windows.explorer.sync_notifications.enable","Enable File Explorer sync provider notifications","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","ShowSyncProviderNotifications",1,"Re-enable File Explorer sync provider notifications for this user.");
        yield return new("gaming.background_recording.disable","Disable Game DVR background recording","Gaming",@"System\GameConfigStore","GameDVR_Enabled",0,"Disable Windows Game DVR background recording flag for this user. Independent capture tools remain unaffected.");
        yield return new("gaming.background_recording.enable","Enable Game DVR background recording","Gaming",@"System\GameConfigStore","GameDVR_Enabled",1,"Enable Windows Game DVR background recording flag for this user.");
        yield return new("windows.explorer.snap_assist.disable","Disable Snap Assist suggestions","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","SnapAssist",0,"Disable Snap Assist window suggestion grid when snapping windows for this user.");
        yield return new("windows.explorer.snap_assist.enable","Enable Snap Assist suggestions","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","SnapAssist",1,"Re-enable Snap Assist window suggestion grid for this user.");
        yield return new("windows.privacy.lockscreen_tips.disable","Disable lock screen tips & fun facts","Security",@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","RotatingLockScreenOverlayEnabled",0,"Disable per-user lock screen promotional tips and overlays without affecting lock screen security.");
        yield return new("windows.privacy.lockscreen_tips.enable","Enable lock screen tips & fun facts","Security",@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","RotatingLockScreenOverlayEnabled",1,"Re-enable per-user lock screen tips and overlays.");
        yield return new("windows.privacy.settings_suggestions.disable","Disable Windows Settings suggested content","Security",@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SubscribedContent-338393Enabled",0,"Disable per-user suggested content cards inside the Windows Settings app.");
        yield return new("windows.privacy.settings_suggestions.enable","Enable Windows Settings suggested content","Security",@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SubscribedContent-338393Enabled",1,"Re-enable per-user suggested content cards inside Windows Settings.");
        yield return new("windows.storage.storage_sense_temp.enable","Enable Storage Sense temporary file cleanup","Storage",@"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy","04",1,"Allow Windows Storage Sense to clean unused app temporary files per Windows policy.");
        yield return new("windows.storage.storage_sense_temp.disable","Disable Storage Sense temporary file cleanup","Storage",@"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy","04",0,"Disable automatic temporary file cleanup in Windows Storage Sense.");
        yield return new("windows.explorer.file_extensions.show","Show known file extensions in Explorer","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","HideFileExt",0,"Show file name extensions for known file types in File Explorer (safer visibility against disguised executables). Fully reversible.");
        yield return new("windows.explorer.file_extensions.hide","Hide known file extensions in Explorer","Optimize",@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","HideFileExt",1,"Hide file name extensions for known file types in File Explorer.");
    }
    public void Validate(string target)
    {
        if(target!="")throw new HbxException("HBX-REG-0001: This action does not accept a custom registry target.");
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,19045))throw new HbxException("HBX-REG-0002: Windows build unsupported.");
        using var policy=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\GameDVR");
        if(center=="Gaming" && policy?.GetValue("AllowGameDVR")!=null)throw new HbxException("HBX-REG-0003: Game capture is managed by Windows policy.");
    }
    public Task<State> ReadAsync(string target,CancellationToken token)
    {
        Validate(target);token.ThrowIfCancellationRequested();using var key=Registry.CurrentUser.OpenSubKey(path);
        if(key?.GetValue(value)==null)throw new HbxException("HBX-CAP-0001: Windows does not expose this preference. Use Windows Settings; no value will be invented.");
        if(key.GetValueKind(value)!=RegistryValueKind.DWord)throw new HbxException("HBX-REG-0004: Unexpected preference type.");
        return Task.FromResult(new State(true,"DWord",Convert.ToString(key.GetValue(value),System.Globalization.CultureInfo.InvariantCulture)!));
    }
    public State Desired(string target,State before)=>new(true,"DWord",desired.ToString(System.Globalization.CultureInfo.InvariantCulture));
    public Task WriteAsync(string target,State state,CancellationToken token)
    {
        Validate(target);token.ThrowIfCancellationRequested();
        // Desired values are fixed by the registered action. Rollback must also
        // restore the exact original DWORD, which may contain other bit patterns.
        if(!state.Exists||state.Kind!="DWord"||!int.TryParse(state.Value,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out var number))throw new HbxException("HBX-REG-0005: Invalid preference state.");
        using var key=Registry.CurrentUser.OpenSubKey(path,true)??throw new HbxException("HBX-REG-0006: Preference key disappeared.");
        key.SetValue(value,number,RegistryValueKind.DWord);key.Flush();return Task.CompletedTask;
    }
}

public sealed class StartupDisableAction:ISystemAction
{
    public const string RunPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool ValidName(string target)=>!string.IsNullOrWhiteSpace(target)&&target.Length<=255&&!target.Any(char.IsControl);
    public ActionInfo Info {get;}=new("startup.current_user.disable","Disable selected startup entry","Startup","Remove the selected HKCU Run value after backing up its exact command and type. Restore is blocked if another program recreates it differently.","Current user","Medium · reversible","Next sign-in","HKCU Run");
    public void Validate(string target)
    {
        if(!ValidName(target))throw new HbxException("HBX-START-0001: Invalid startup value name.");
        if(SafetyGuard.ProtectedStartup(target,""))throw new HbxException("HBX-SAFE-0007: This startup entry may support security, drivers or hardware control and is protected.");
    }
    public Task<State> ReadAsync(string target,CancellationToken token)
    {
        Validate(target);token.ThrowIfCancellationRequested();using var key=Registry.CurrentUser.OpenSubKey(RunPath);
        var value=key?.GetValue(target,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
        if(value==null)return Task.FromResult(new State(false,"String",""));
        if(value is not string command||key!.GetValueKind(target) is not (RegistryValueKind.String or RegistryValueKind.ExpandString))throw new HbxException("HBX-START-0002: Unsupported startup value type.");
        if(SafetyGuard.ProtectedStartup(target,command))throw new HbxException("HBX-SAFE-0007: Security, driver and hardware-control startup entries are protected.");
        return Task.FromResult(new State(true,key!.GetValueKind(target).ToString(),command));
    }
    public State Desired(string target,State before)=>new(false,"String","");
    public Task WriteAsync(string target,State state,CancellationToken token)
    {
        Validate(target);token.ThrowIfCancellationRequested();
        if(state.Exists && (state.Kind is not ("String" or "ExpandString")||state.Value.Length>32767||SafetyGuard.ProtectedStartup(target,state.Value)))throw new HbxException("HBX-START-0003: Invalid or protected backup.");
        using var key=Registry.CurrentUser.CreateSubKey(RunPath,true);
        var current=key.GetValue(target)?.ToString()??"";
        if(SafetyGuard.ProtectedStartup(target,current))throw new HbxException("HBX-SAFE-0007: Entry became protected.");
        if(state.Exists)key.SetValue(target,state.Value,Enum.Parse<RegistryValueKind>(state.Kind));else key.DeleteValue(target,false);
        key.Flush();return Task.CompletedTask;
    }
}
