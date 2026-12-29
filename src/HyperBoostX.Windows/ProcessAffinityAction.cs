using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed class ProcessAffinityAction : ISystemAction
{
    public static readonly string[] AllowedPresets = ["All Cores", "First Half", "Second Half", "Exclude Core 0"];

    public ActionInfo Info { get; } = new(
        "process.affinity.set",
        "Set safe process CPU affinity",
        "Processes",
        "Adjust logical-processor affinity mask for a selected non-protected current-session process. Validated by PID, start time, and session ID. System, security, anti-cheat, and cooling processes are blocked.",
        "Selected current-session process (runtime only)",
        "Medium · reversible",
        "Applies until process exits or is restored",
        "Windows Process API (ProcessorAffinity)");

    public static long MaskForPreset(string preset, int? processorCount = null)
    {
        var count = Math.Clamp(processorCount ?? Environment.ProcessorCount, 1, 63);
        var all = (1L << count) - 1;
        if (count == 1) return 1L;
        var half = Math.Max(1, count / 2);
        return preset switch
        {
            "All Cores" => all,
            "First Half" => (1L << half) - 1,
            "Second Half" => all ^ ((1L << half) - 1),
            "Exclude Core 0" => all & ~1L,
            _ => throw new HbxException("HBX-AFF-0001: Unsupported CPU affinity preset.")
        };
    }

    public static string Target(int pid, long startTimeUtcTicks, int sessionId, string preset)
    {
        if (pid <= 4 || startTimeUtcTicks <= 0 || sessionId < 0 || !AllowedPresets.Contains(preset, StringComparer.Ordinal))
            throw new HbxException("HBX-AFF-0001: Invalid process target or CPU affinity preset.");
        var mask = MaskForPreset(preset);
        return $"{pid}|{startTimeUtcTicks}|{sessionId}|{mask}";
    }

    public void Validate(string target)
    {
        var (pid, ticks, sessionId, mask) = Parse(target);
        ValidateMask(mask);
        using var process = OpenVerified(pid, ticks, sessionId);
        _ = process.ProcessorAffinity;
    }

    public void ValidateRestore(string target, State before)
    {
        if (!before.Exists || before.Kind != "ProcessorAffinityMask" || !long.TryParse(before.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mask))
            throw new HbxException("HBX-AFF-0004: Saved CPU affinity state is invalid.");
        ValidateMask(mask);
        var (pid, ticks, sessionId, _) = Parse(target);
        using var process = OpenVerified(pid, ticks, sessionId);
        _ = process.ProcessorAffinity;
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (pid, ticks, sessionId, _) = Parse(target);
        using var process = OpenVerified(pid, ticks, sessionId);
        return Task.FromResult(new State(true, "ProcessorAffinityMask", process.ProcessorAffinity.ToInt64().ToString(CultureInfo.InvariantCulture)));
    }

    public State Desired(string target, State before)
    {
        var (_, _, _, mask) = Parse(target);
        ValidateMask(mask);
        return new(true, "ProcessorAffinityMask", mask.ToString(CultureInfo.InvariantCulture));
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!state.Exists || state.Kind != "ProcessorAffinityMask" || !long.TryParse(state.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mask))
            throw new HbxException("HBX-AFF-0004: Requested CPU affinity mask is invalid.");
        ValidateMask(mask);
        var (pid, ticks, sessionId, _) = Parse(target);
        using var process = OpenVerified(pid, ticks, sessionId);
        process.ProcessorAffinity = new IntPtr(mask);
        return Task.CompletedTask;
    }

    private static void ValidateMask(long mask)
    {
        var count = Math.Clamp(Environment.ProcessorCount, 1, 63);
        var max = (1L << count) - 1;
        if (mask <= 0 || (mask & ~max) != 0)
            throw new HbxException($"HBX-AFF-0003: CPU affinity mask 0x{mask:X} is out of bounds for {count} logical processors.");
    }

    private static (int Pid, long StartTicks, int SessionId, long Mask) Parse(string target)
    {
        if (string.IsNullOrWhiteSpace(target) || target.Length > 128) throw Invalid();
        var parts = target.Split('|');
        if (parts.Length != 4 ||
            !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid) || pid <= 4 ||
            !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks) || ticks <= 0 ||
            !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sessionId) || sessionId < 0 ||
            !long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mask) || mask <= 0)
            throw Invalid();
        return (pid, ticks, sessionId, mask);
        static HbxException Invalid() => new("HBX-AFF-0001: Invalid process target or CPU affinity mask.");
    }

    private static Process OpenVerified(int pid, long expectedStartTicks, int expectedSessionId)
    {
        Process process;
        try { process = Process.GetProcessById(pid); }
        catch (ArgumentException) { throw new HbxException("HBX-AFF-0002: Target process is no longer running."); }
        try
        {
            var currentSession = Process.GetCurrentProcess().SessionId;
            if (process.SessionId != currentSession || process.SessionId != expectedSessionId)
                throw new HbxException("HBX-AFF-0005: Target process session mismatch.");
            if (process.StartTime.ToUniversalTime().Ticks != expectedStartTicks)
                throw new HbxException("HBX-AFF-0006: Target process identity changed (PID reuse detected).");
            string? path = null;
            try { path = process.MainModule?.FileName; } catch { }
            if (SafetyGuard.ProtectedProcess(process.ProcessName, path))
                throw new HbxException("HBX-SAFE-0008: Protected system, security, anti-cheat, or cooling process cannot be modified.");
            return process;
        }
        catch
        {
            process.Dispose();
            throw;
        }
    }
}
