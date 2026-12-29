using Microsoft.Win32;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Real reversible Windows Communications Audio Ducking preference
/// (HKCU\Software\Microsoft\Multimedia\Audio\UserDuckingPreference).
/// 3 = Do nothing (prevents Windows from lowering game/DAW/DJ audio by 80% during voice calls);
/// 1 = Reduce volume of other sounds by 80% (Windows default).
/// </summary>
public sealed class AudioDuckingAction(bool disableDucking) : ISystemAction
{
    public const string RegistrySubKey = @"Software\Microsoft\Multimedia\Audio";
    public const string ValueName = "UserDuckingPreference";

    public ActionInfo Info { get; } = disableDucking
        ? new(
            "audio.communications_ducking.disable",
            "Disable Windows communications audio ducking",
            "Creator",
            "Set Windows Communications Audio Ducking to 'Do nothing' (UserDuckingPreference=3) so voice calls do not reduce DAW, DJ, streaming, or game audio volume. Fully reversible.",
            "Current user",
            "Low · reversible",
            "Immediate on next communications session",
            "Windows Multimedia Audio Registry (HKCU)")
        : new(
            "audio.communications_ducking.enable",
            "Restore Windows communications audio ducking (80%)",
            "Creator",
            "Restore Windows Communications Audio Ducking to reduce other sounds by 80% during communications activity (UserDuckingPreference=1).",
            "Current user",
            "Low · reversible",
            "Immediate on next communications session",
            "Windows Multimedia Audio Registry (HKCU)");

    public void Validate(string target)
    {
        if (target != "")
            throw new HbxException("HBX-AUDIO-0001: This action does not accept a custom target.");
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19045))
            throw new HbxException("HBX-AUDIO-0002: Windows build unsupported.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        using var key = Registry.CurrentUser.OpenSubKey(RegistrySubKey);
        var raw = key?.GetValue(ValueName);
        if (raw is null) return Task.FromResult(new State(false, "DWord", ""));
        if (key!.GetValueKind(ValueName) != RegistryValueKind.DWord)
            throw new HbxException("HBX-AUDIO-0003: Unexpected UserDuckingPreference registry type.");
        return Task.FromResult(new State(true, "DWord", Convert.ToString(raw, System.Globalization.CultureInfo.InvariantCulture)!));
    }

    public State Desired(string target, State before) =>
        new(true, "DWord", disableDucking ? "3" : "1");

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        using var key = Registry.CurrentUser.CreateSubKey(RegistrySubKey, true)
            ?? throw new HbxException("HBX-AUDIO-0004: Unable to open Multimedia Audio registry key.");
        if (state.Exists)
        {
            if (state.Kind != "DWord" || !int.TryParse(state.Value, out var n) || n is < 0 or > 3)
                throw new HbxException("HBX-AUDIO-0005: Invalid UserDuckingPreference value (expected 0..3).");
            key.SetValue(ValueName, n, RegistryValueKind.DWord);
        }
        else
        {
            key.DeleteValue(ValueName, false);
        }
        key.Flush();
        return Task.CompletedTask;
    }
}
