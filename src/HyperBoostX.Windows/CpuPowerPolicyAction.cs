using System.Globalization;
using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Native Win32 PowrProf.dll reversible CPU power policy actions (zero cmd.exe / zero arbitrary shell).
/// Supports active power scheme PROCTHROTTLEMIN (5..100%), PROCTHROTTLEMAX (50..100%),
/// and PERFBOOSTMODE (0=Disabled, 1=Enabled, 2=Aggressive, 3=EfficientEnabled, 4=EfficientAggressive).
/// </summary>
public sealed class CpuPowerPolicyAction : ISystemAction
{
    public enum SettingKind { MinProcessorState, MaxProcessorState, ProcessorBoostMode }

    private static readonly Guid SubProcessor = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid ProcThrottleMin = new("893dee8e-2bef-41e0-89c6-b55d0929964c");
    private static readonly Guid ProcThrottleMax = new("bc5038f7-23e0-4960-96da-33abaf5935ec");
    private static readonly Guid PerfBoostMode = new("be337238-0d82-4146-a960-4f3749d470c7");

    private readonly SettingKind _kind;
    private readonly Guid _settingGuid;
    private readonly uint _minValue;
    private readonly uint _maxValue;

    public ActionInfo Info { get; }

    public CpuPowerPolicyAction(SettingKind kind)
    {
        _kind = kind;
        switch (kind)
        {
            case SettingKind.MinProcessorState:
                _settingGuid = ProcThrottleMin; _minValue = 5; _maxValue = 100;
                Info = new("cpu.processor.min_state.set", "Set CPU minimum processor state (%)", "Power",
                    "Configure active Windows power scheme Minimum Processor State (PROCTHROTTLEMIN, 5–100%) via native PowrProf.dll. Fully reversible via backup & rollback.",
                    "Current user", "Low · reversible", "Immediate", "Win32 PowrProf.dll (SUB_PROCESSOR)");
                break;
            case SettingKind.MaxProcessorState:
                _settingGuid = ProcThrottleMax; _minValue = 50; _maxValue = 100;
                Info = new("cpu.processor.max_state.set", "Set CPU maximum processor state (%)", "Power",
                    "Configure active Windows power scheme Maximum Processor State (PROCTHROTTLEMAX, 50–100% safe floor) via native PowrProf.dll. Fully reversible.",
                    "Current user", "Low · reversible", "Immediate", "Win32 PowrProf.dll (SUB_PROCESSOR)");
                break;
            default:
                _settingGuid = PerfBoostMode; _minValue = 0; _maxValue = 4;
                Info = new("cpu.processor.boost_mode.set", "Set CPU processor performance boost mode", "Power",
                    "Configure active Windows power scheme Processor Performance Boost Mode (PERFBOOSTMODE: 0=Disabled, 1=Enabled, 2=Aggressive, 3=EfficientEnabled, 4=EfficientAggressive) via PowrProf.dll. Fully reversible.",
                    "Current user", "Low · reversible", "Immediate", "Win32 PowrProf.dll (SUB_PROCESSOR)");
                break;
        }
    }

    public static string Target(uint acValue, uint dcValue) => $"AC={acValue}|DC={dcValue}";

    public (uint Ac, uint Dc) ParseTarget(string target)
    {
        if (string.IsNullOrWhiteSpace(target))
            throw new HbxException($"HBX-CPU-PWR-0001: Target must be '<value>' or 'AC=<n>|DC=<m>' within [{_minValue}..{_maxValue}].");
        if (uint.TryParse(target.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var single))
        {
            if (single < _minValue || single > _maxValue)
                throw new HbxException($"HBX-CPU-PWR-0002: Value {single} out of safe range [{_minValue}..{_maxValue}].");
            return (single, single);
        }
        var parts = target.Split('|', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !parts[0].StartsWith("AC=", StringComparison.OrdinalIgnoreCase) || !parts[1].StartsWith("DC=", StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-CPU-PWR-0001: Target format must be 'AC=<n>|DC=<m>'.");
        if (!uint.TryParse(parts[0][3..], NumberStyles.None, CultureInfo.InvariantCulture, out var ac) ||
            !uint.TryParse(parts[1][3..], NumberStyles.None, CultureInfo.InvariantCulture, out var dc) ||
            ac < _minValue || ac > _maxValue || dc < _minValue || dc > _maxValue)
            throw new HbxException($"HBX-CPU-PWR-0002: AC/DC values must be within [{_minValue}..{_maxValue}].");
        return (ac, dc);
    }

    public void Validate(string target)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19045))
            throw new HbxException("HBX-CPU-PWR-0003: Windows build unsupported.");
        _ = ParseTarget(target);
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var scheme = GetActiveSchemeGuid();
        var sub = SubProcessor;
        var set = _settingGuid;
        var rcAc = PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, out var ac);
        var rcDc = PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, out var dc);
        if (rcAc != 0 || rcDc != 0)
            throw new HbxException($"HBX-CPU-PWR-0004: PowrProf could not read {_kind} (AC=0x{rcAc:X}, DC=0x{rcDc:X}).");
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
            throw new HbxException("HBX-CPU-PWR-0005: Invalid CPU power policy state.");
        var segs = state.Value.Split('|');
        if (segs.Length != 3 || !Guid.TryParse(segs[0], out var scheme))
            throw new HbxException("HBX-CPU-PWR-0005: Malformed power scheme state.");
        var (ac, dc) = ParseTarget($"{segs[1]}|{segs[2]}");
        var sub = SubProcessor;
        var set = _settingGuid;
        var wAc = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, ac);
        var wDc = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, dc);
        if (wAc != 0 || wDc != 0)
            throw new HbxException($"HBX-CPU-PWR-0006: PowrProf write failed (AC=0x{wAc:X}, DC=0x{wDc:X}).");
        _ = PowerSetActiveScheme(IntPtr.Zero, ref scheme);
        return Task.CompletedTask;
    }

    private static Guid GetActiveSchemeGuid()
    {
        var rc = PowerGetActiveScheme(IntPtr.Zero, out var ptr);
        if (rc != 0 || ptr == IntPtr.Zero)
            throw new HbxException($"HBX-CPU-PWR-0007: Unable to query active Windows power scheme (0x{rc:X}).");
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
