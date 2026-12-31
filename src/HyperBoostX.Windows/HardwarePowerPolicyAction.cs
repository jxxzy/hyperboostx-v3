using System.Globalization;
using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Native Win32 PowrProf.dll reversible hardware device power policy actions (zero shell).
/// Supports active power scheme PCIe Link State Power Management (ASPM: 0=Off, 1=Moderate, 2=Maximum)
/// and USB Selective Suspend (0=Disabled, 1=Enabled).
/// </summary>
public sealed class HardwarePowerPolicyAction : ISystemAction
{
    public enum SettingKind { PcieAspm, UsbSelectiveSuspend }

    private static readonly Guid SubPciExpress = new("501a4d13-42af-4429-9fd1-a8218c268e20");
    private static readonly Guid PcieAspmSetting = new("ee12f906-d277-404b-b6da-e5fa1a576df5");
    private static readonly Guid SubUsb = new("2a737441-1930-4402-8d77-b2bebba308a3");
    private static readonly Guid UsbSelectiveSuspendSetting = new("48e6b7a6-50f5-4782-a5d4-53bb8f07e226");

    private readonly SettingKind _kind;
    private readonly Guid _subGroupGuid;
    private readonly Guid _settingGuid;
    private readonly uint _maxValue;

    public ActionInfo Info { get; }

    public HardwarePowerPolicyAction(SettingKind kind)
    {
        _kind = kind;
        switch (kind)
        {
            case SettingKind.PcieAspm:
                _subGroupGuid = SubPciExpress;
                _settingGuid = PcieAspmSetting;
                _maxValue = 2;
                Info = new("power.pcie_aspm.set", "Set PCIe Link State Power Management (ASPM)", "Hardware",
                    "Configure active Windows power scheme PCIe ASPM policy (0=Off, 1=Moderate power savings, 2=Maximum power savings) via native PowrProf.dll. Fully reversible via backup & rollback.",
                    "Current user", "Low · reversible", "Immediate", "Win32 PowrProf.dll (SUB_PCIEXPRESS)");
                break;
            default:
                _subGroupGuid = SubUsb;
                _settingGuid = UsbSelectiveSuspendSetting;
                _maxValue = 1;
                Info = new("power.usb_suspend.set", "Set USB selective suspend policy", "Hardware",
                    "Configure active Windows power scheme USB Selective Suspend policy (0=Disabled, 1=Enabled) via native PowrProf.dll. Fully reversible via backup & rollback.",
                    "Current user", "Low · reversible", "Immediate", "Win32 PowrProf.dll (SUB_USB)");
                break;
        }
    }

    public static string Target(uint acValue, uint dcValue) => $"AC={acValue}|DC={dcValue}";

    public (uint Ac, uint Dc) ParseTarget(string target)
    {
        if (string.IsNullOrWhiteSpace(target))
            throw new HbxException($"HBX-HWPWR-0001: Target must be '<value>' or 'AC=<n>|DC=<m>' within [0..{_maxValue}].");
        if (uint.TryParse(target.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var single))
        {
            if (single > _maxValue)
                throw new HbxException($"HBX-HWPWR-0002: Value {single} out of safe range [0..{_maxValue}].");
            return (single, single);
        }
        var parts = target.Split('|', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !parts[0].StartsWith("AC=", StringComparison.OrdinalIgnoreCase) || !parts[1].StartsWith("DC=", StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-HWPWR-0001: Target format must be 'AC=<n>|DC=<m>'.");
        if (!uint.TryParse(parts[0][3..], NumberStyles.None, CultureInfo.InvariantCulture, out var ac) ||
            !uint.TryParse(parts[1][3..], NumberStyles.None, CultureInfo.InvariantCulture, out var dc) ||
            ac > _maxValue || dc > _maxValue)
            throw new HbxException($"HBX-HWPWR-0002: AC/DC values must be within [0..{_maxValue}].");
        return (ac, dc);
    }

    public void Validate(string target)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19045))
            throw new HbxException("HBX-HWPWR-0003: Windows build unsupported.");
        _ = ParseTarget(target);
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var scheme = GetActiveSchemeGuid();
        var sub = _subGroupGuid;
        var set = _settingGuid;
        var rcAc = PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, out var ac);
        var rcDc = PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, out var dc);
        if (rcAc != 0 || rcDc != 0)
            throw new HbxException($"HBX-HWPWR-0004: PowrProf could not read {_kind} (AC=0x{rcAc:X}, DC=0x{rcDc:X}).");
        return Task.FromResult(new State(true, "PowerIndex", $"{scheme:D}|AC={ac}|DC={dc}"));
    }

    public State Desired(string target, State before)
    {
        var (ac, dc) = ParseTarget(target);
        var scheme = before.Exists && before.Value.Contains('|') ? before.Value.Split('|')[0] : GetActiveSchemeGuid().ToString("D");
        return new State(true, "PowerIndex", $"{scheme}|AC={ac}|DC={dc}");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        if (!state.Exists || state.Kind != "PowerIndex")
            throw new HbxException("HBX-HWPWR-0005: Invalid hardware power policy state.");
        var segs = state.Value.Split('|');
        if (segs.Length != 3 || !Guid.TryParse(segs[0], out var scheme))
            throw new HbxException("HBX-HWPWR-0005: Malformed power scheme state.");
        var (ac, dc) = ParseTarget($"{segs[1]}|{segs[2]}");
        var sub = _subGroupGuid;
        var set = _settingGuid;
        var wAc = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, ac);
        var wDc = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, dc);
        if (wAc != 0 || wDc != 0)
            throw new HbxException($"HBX-HWPWR-0006: PowrProf write failed for {_kind} (AC=0x{wAc:X}, DC=0x{wDc:X}).");
        _ = PowerSetActiveScheme(IntPtr.Zero, ref scheme);
        return Task.CompletedTask;
    }

    private static Guid GetActiveSchemeGuid()
    {
        var rc = PowerGetActiveScheme(IntPtr.Zero, out var ptr);
        if (rc != 0 || ptr == IntPtr.Zero)
            throw new HbxException($"HBX-HWPWR-0007: Unable to query active Windows power scheme (0x{rc:X}).");
        try { return Marshal.PtrToStructure<Guid>(ptr); }
        finally { LocalFree(ptr); }
    }

    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);
    [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, out uint acValueIndex);
    [DllImport("powrprof.dll")] private static extern uint PowerReadDCValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, out uint dcValueIndex);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, uint acValueIndex);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteDCValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, uint dcValueIndex);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr hMem);
}
