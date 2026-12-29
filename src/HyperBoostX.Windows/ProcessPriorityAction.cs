using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record SafeProcessOption(int Pid, string Name, long StartTimeUtcTicks, int SessionId, string Priority, double MemoryMiB, string Executable)
{
    public override string ToString() => $"{Name} (PID {Pid} · {Priority} · {MemoryMiB:F1} MiB)";
}

public sealed class ProcessPriorityAction : ISystemAction
{
    public static readonly string[] AllowedPriorities = ["BelowNormal", "Normal", "AboveNormal"];

    public ActionInfo Info { get; } = new(
        "process.priority.set",
        "Set safe process priority",
        "Processes",
        "Adjust CPU scheduling priority (BelowNormal, Normal, or AboveNormal) for a selected non-protected current-session process. Validated by PID, process start time, and session ID. RealTime priority and system/security/anti-cheat/cooling processes are blocked.",
        "Selected current-session process (runtime only)",
        "Medium · reversible",
        "Applies until process exits or is restored",
        "Windows Process API (PriorityClass)");

    public static string Target(int pid, long startTimeUtcTicks, int sessionId, string priorityClass)
    {
        if (pid <= 4 || startTimeUtcTicks <= 0 || sessionId < 0 || !AllowedPriorities.Contains(priorityClass, StringComparer.Ordinal))
            throw new HbxException("HBX-PROC-0001: Invalid process target or priority class.");
        return $"{pid}|{startTimeUtcTicks}|{sessionId}|{priorityClass}";
    }

    public static IReadOnlyList<SafeProcessOption> ListSafeTargets()
    {
        var currentSession = Process.GetCurrentProcess().SessionId;
        var list = new List<SafeProcessOption>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id <= 4 || process.SessionId != currentSession) continue;
                    string? path = null;
                    try { path = process.MainModule?.FileName; } catch { }
                    if (SafetyGuard.ProtectedProcess(process.ProcessName, path)) continue;
                    var priority = process.PriorityClass.ToString();
                    list.Add(new(process.Id, process.ProcessName, process.StartTime.ToUniversalTime().Ticks, process.SessionId, priority, process.WorkingSet64 / 1048576d, path ?? ""));
                }
                catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
        }
        return list.OrderByDescending(item => item.MemoryMiB).Take(100).ToArray();
    }

    public void Validate(string target)
    {
        var (pid, ticks, sessionId, _) = Parse(target);
        using var process = OpenVerified(pid, ticks, sessionId);
        _ = process.PriorityClass;
    }

    public void ValidateRestore(string target, State before)
    {
        if (!before.Exists || before.Kind != "ProcessPriorityClass" || !Enum.TryParse<ProcessPriorityClass>(before.Value, false, out var parsed) || parsed == ProcessPriorityClass.RealTime)
            throw new HbxException("HBX-PROC-0004: Saved process priority state is invalid.");
        var (pid, ticks, sessionId, _) = Parse(target);
        using var process = OpenVerified(pid, ticks, sessionId);
        _ = process.PriorityClass;
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (pid, ticks, sessionId, _) = Parse(target);
        using var process = OpenVerified(pid, ticks, sessionId);
        return Task.FromResult(new State(true, "ProcessPriorityClass", process.PriorityClass.ToString()));
    }

    public State Desired(string target, State before)
    {
        var (_, _, _, priority) = Parse(target);
        return new(true, "ProcessPriorityClass", priority);
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!state.Exists || state.Kind != "ProcessPriorityClass" || !Enum.TryParse<ProcessPriorityClass>(state.Value, false, out var parsed) || parsed == ProcessPriorityClass.RealTime)
            throw new HbxException("HBX-PROC-0004: Requested process priority is unsupported or blocked.");
        var (pid, ticks, sessionId, _) = Parse(target);
        using var process = OpenVerified(pid, ticks, sessionId);
        process.PriorityClass = parsed;
        return Task.CompletedTask;
    }

    private static (int Pid, long StartTicks, int SessionId, string Priority) Parse(string target)
    {
        if (string.IsNullOrWhiteSpace(target) || target.Length > 128) throw Invalid();
        var parts = target.Split('|');
        if (parts.Length != 4 ||
            !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid) || pid <= 4 ||
            !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks) || ticks <= 0 ||
            !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sessionId) || sessionId < 0 ||
            !AllowedPriorities.Contains(parts[3], StringComparer.Ordinal))
            throw Invalid();
        return (pid, ticks, sessionId, parts[3]);
        static HbxException Invalid() => new("HBX-PROC-0001: Invalid process target or priority class.");
    }

    private static Process OpenVerified(int pid, long expectedStartTicks, int expectedSessionId)
    {
        Process process;
        try { process = Process.GetProcessById(pid); }
        catch (ArgumentException) { throw new HbxException("HBX-PROC-0002: Target process is no longer running."); }
        try
        {
            var currentSession = Process.GetCurrentProcess().SessionId;
            if (process.SessionId != currentSession || process.SessionId != expectedSessionId)
                throw new HbxException("HBX-PROC-0003: Process session mismatch; operation blocked.");
            if (process.StartTime.ToUniversalTime().Ticks != expectedStartTicks)
                throw new HbxException("HBX-PROC-0003: Process identity changed (PID reuse detected); operation blocked.");
            string? path = null;
            try { path = process.MainModule?.FileName; } catch { }
            if (SafetyGuard.ProtectedProcess(process.ProcessName, path))
                throw new HbxException("HBX-SAFE-0008: System, security, driver, anti-cheat, or cooling process is protected.");
            return process;
        }
        catch
        {
            process.Dispose();
            throw;
        }
    }
}
