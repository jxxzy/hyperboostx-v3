using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public static class PowerPolicyDiagnostics
{
    private static readonly Guid SubProcessor = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid ProcThrottleMin = new("893dee8e-2bef-41e0-89c6-b55d0929964c");
    private static readonly Guid ProcThrottleMax = new("bc5038f7-23e0-4960-96da-33abaf5935ec");
    private static readonly Guid PerfEpp = new("36687f9e-e3a5-4dbf-b1dc-15eb381c50ef");
    private static readonly Guid SubSleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    private static readonly Guid StandbyIdle = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");

    public static IReadOnlyList<Fact> ReadPowerPolicyAndSource()
    {
        var facts = new List<Fact>();

        // 1. AC/DC power source & battery status via Win32 GetSystemPowerStatus
        if (GetSystemPowerStatus(out var sps))
        {
            var ac = sps.ACLineStatus switch { 0 => "Battery (DC)", 1 => "Plugged in (AC)", _ => "Unknown" };
            var hasBattery = (sps.BatteryFlag & 128) == 0 && sps.BatteryFlag != 255;
            facts.Add(new("Power source", ac, "Win32 GetSystemPowerStatus", "Direct", "Available"));
            if (hasBattery)
            {
                var pct = sps.BatteryLifePercent <= 100 ? $"{sps.BatteryLifePercent}%" : "Unavailable";
                var mins = sps.BatteryLifeTime != uint.MaxValue ? $"{sps.BatteryLifeTime / 60} min remaining" : "Calculating / AC";
                facts.Add(new("Battery charge", $"{pct} · {mins}", "Win32 GetSystemPowerStatus", "Measured", "Available"));
            }
            else
            {
                facts.Add(new("Battery presence", "No system battery detected (desktop PC)", "Win32 GetSystemPowerStatus", "Direct", "Available"));
            }
        }
        else
        {
            facts.Add(new("Power source", "Unavailable", "Win32 GetSystemPowerStatus", "Unavailable", "Unavailable"));
        }

        // 2. Active power scheme AC/DC processor throttle & sleep settings via PowrProf
        if (PowerGetActiveScheme(IntPtr.Zero, out var activePtr) == 0 && activePtr != IntPtr.Zero)
        {
            try
            {
                var scheme = Marshal.PtrToStructure<Guid>(activePtr);
                facts.Add(ReadPolicyPair(scheme, SubProcessor, ProcThrottleMin, "Processor minimum state", "%"));
                facts.Add(ReadPolicyPair(scheme, SubProcessor, ProcThrottleMax, "Processor maximum state", "%"));
                facts.Add(ReadPolicyPair(scheme, SubProcessor, PerfEpp, "Energy Performance Preference (EPP)", "% (0 = Performance, 100 = Power Saver)"));
                facts.Add(ReadPolicyPair(scheme, SubSleep, StandbyIdle, "Sleep after timeout", "s (0 = Never)"));
            }
            finally
            {
                LocalFree(activePtr);
            }
        }
        else
        {
            facts.Add(new("Active power scheme settings", "Unavailable", "PowrProf PowerGetActiveScheme", "Unavailable", "Unavailable"));
        }

        return facts;
    }

    private static Fact ReadPolicyPair(Guid scheme, Guid subgroup, Guid setting, string label, string unit)
    {
        var acOk = PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out var acVal) == 0;
        var dcOk = PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out var dcVal) == 0;
        if (!acOk && !dcOk)
            return new(label, "Unavailable", "PowrProf PowerReadAC/DCValueIndex", "Unavailable", "Unavailable");
        var acText = acOk ? $"{acVal} {unit}" : "Unavailable";
        var dcText = dcOk ? $"{dcVal} {unit}" : "Unavailable";
        return new(label, $"AC: {acText} · DC: {dcText}", "PowrProf PowerReadACValueIndex / PowerReadDCValueIndex", "Direct", "Available");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus lpSystemPowerStatus);

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadACValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, out uint acValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadDCValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, out uint dcValueIndex);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);
}
