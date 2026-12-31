using Microsoft.Win32;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Real reversible per-application Windows DirectX GPU preference action
/// (HKCU\Software\Microsoft\DirectX\UserGpuPreferences).
/// Target format: "&lt;local-exe-path&gt;|&lt;HighPerformance|PowerSaving|SystemDefault&gt;".
/// </summary>
public sealed class UserGpuPreferenceAction : ISystemAction
{
    public const string RegistrySubKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
    public ActionInfo Info { get; } = new(
        "graphics.gpu_preference.set",
        "Set Windows per-app GPU preference",
        "GPU",
        "Configure Windows DirectX per-application GPU preference (HighPerformance, PowerSaving, or SystemDefault) in HKCU\\Software\\Microsoft\\DirectX\\UserGpuPreferences. Fully reversible via backup & rollback.",
        "Current user",
        "Low · reversible",
        "Restart target application to apply GPU preference",
        "Windows DirectX UserGpuPreferences (HKCU)");

    public static (string ExePath, string Mode, string RegistryValue) ParseTarget(string target)
    {
        if (string.IsNullOrWhiteSpace(target))
            throw new HbxException("HBX-GPU-PREF-0001: Target must be '<local-exe-path>|<HighPerformance|PowerSaving|SystemDefault>'.");
        var parts = target.Split('|', StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
            throw new HbxException("HBX-GPU-PREF-0001: Target must be '<local-exe-path>|<HighPerformance|PowerSaving|SystemDefault>'.");
        var fullExe = SafePaths.Local(parts[0]);
        if (!string.Equals(Path.GetExtension(fullExe), ".exe", StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-GPU-PREF-0002: GPU preference target must be a local .exe file.");
        var regValue = parts[1] switch
        {
            "HighPerformance" => "GpuPreference=2;",
            "PowerSaving" => "GpuPreference=1;",
            "SystemDefault" => "GpuPreference=0;",
            _ => throw new HbxException("HBX-GPU-PREF-0003: Mode must be HighPerformance, PowerSaving, or SystemDefault.")
        };
        return (fullExe, parts[1], regValue);
    }

    public void Validate(string target)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19045))
            throw new HbxException("HBX-GPU-PREF-0004: Windows build unsupported.");
        var (exe, _, _) = ParseTarget(target);
        if (!File.Exists(exe))
            throw new HbxException("HBX-GPU-PREF-0005: Target executable does not exist.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var (exe, _, _) = ParseTarget(target);
        using var key = Registry.CurrentUser.OpenSubKey(RegistrySubKey);
        var existing = key?.GetValue(exe) as string;
        return Task.FromResult(existing is null
            ? new State(false, "String", "")
            : new State(true, "String", existing));
    }

    public State Desired(string target, State before)
    {
        var (_, _, regValue) = ParseTarget(target);
        return new State(true, "String", regValue);
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var (exe, _, _) = ParseTarget(target);
        using var key = Registry.CurrentUser.CreateSubKey(RegistrySubKey, true)
            ?? throw new HbxException("HBX-GPU-PREF-0006: Unable to open UserGpuPreferences registry key.");
        if (state.Exists)
        {
            if (state.Kind != "String" || string.IsNullOrWhiteSpace(state.Value) || !state.Value.Contains("GpuPreference=", StringComparison.Ordinal))
                throw new HbxException("HBX-GPU-PREF-0007: Invalid GPU preference registry payload.");
            key.SetValue(exe, state.Value, RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(exe, false);
        }
        key.Flush();
        return Task.CompletedTask;
    }

    public sealed record GpuAppPreferenceRow(string ExecutablePath, string PreferenceLabel, string RawValue);

    public static IReadOnlyList<GpuAppPreferenceRow> ListCurrentPreferences()
    {
        var list = new List<GpuAppPreferenceRow>();
        if (!OperatingSystem.IsWindows()) return list;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistrySubKey);
            if (key is null) return list;
            foreach (var name in key.GetValueNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                var raw = key.GetValue(name)?.ToString() ?? "";
                var label = raw.Contains("GpuPreference=2", StringComparison.OrdinalIgnoreCase) ? "HighPerformance"
                    : raw.Contains("GpuPreference=1", StringComparison.OrdinalIgnoreCase) ? "PowerSaving"
                    : raw.Contains("GpuPreference=0", StringComparison.OrdinalIgnoreCase) ? "SystemDefault"
                    : "Custom";
                list.Add(new GpuAppPreferenceRow(name, label, raw));
            }
        }
        catch { }
        return list.AsReadOnly();
    }
}
