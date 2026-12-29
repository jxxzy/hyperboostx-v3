using System.Diagnostics;
using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public enum ProcessControlOperation
{
    Suspend,
    Resume,
    Terminate
}

public sealed record ProcessControlRequest(
    int Pid,
    DateTime ExpectedStartTimeUtc,
    ProcessControlOperation Operation,
    bool ExplicitUserConfirmation);

public sealed record ProcessControlOutcome(
    bool Succeeded,
    string Status,
    int Pid,
    string ProcessName,
    ProcessControlOperation Operation,
    string Message);

/// <summary>
/// Guarded Process Manager suspend/resume/terminate controller with strict PID + StartTimeUtc
/// anti-PID-reuse verification, current-session isolation, SafetyGuard protected/anti-cheat
/// hard blocking, and explicit confirmation enforcement.
/// </summary>
public static class ProcessControlGuard
{
    private const uint ProcessSuspendResume = 0x0800;

    public static ProcessControlOutcome Execute(ProcessControlRequest request, Action<string>? auditLog = null)
    {
        if (!request.ExplicitUserConfirmation)
            return new(false, "ConfirmationRequired", request.Pid, "", request.Operation, "Explicit user confirmation is required before suspend/resume/terminate.");
        if (request.Pid <= 4 || request.Pid == Environment.ProcessId)
            return new(false, "BlockedProtectedTarget", request.Pid, "", request.Operation, "System Idle/Kernel or HyperBoostX self-process cannot be modified.");

        Process proc;
        try { proc = Process.GetProcessById(request.Pid); }
        catch (ArgumentException)
        {
            return new(false, "TargetExited", request.Pid, "", request.Operation, $"Process PID {request.Pid} has already exited.");
        }

        using (proc)
        {
            var name = proc.ProcessName;
            if (SafetyGuard.ProtectedProcess(name))
            {
                auditLog?.Invoke($"BLOCKED {request.Operation} on protected process {name} (PID {request.Pid})");
                return new(false, "BlockedProtectedTarget", request.Pid, name, request.Operation, $"Process '{name}' is protected by SafetyGuard (Windows critical, security, anti-cheat, or cooling process).");
            }

            try
            {
                var currentSession = Process.GetCurrentProcess().SessionId;
                if (proc.SessionId != currentSession)
                    return new(false, "BlockedCrossSession", request.Pid, name, request.Operation, "Cross-session system/service processes cannot be suspended or terminated from user session.");

                var actualStart = proc.StartTime.ToUniversalTime();
                if (Math.Abs((actualStart - request.ExpectedStartTimeUtc).TotalSeconds) > 2.0)
                    return new(false, "PidReuseDetected", request.Pid, name, request.Operation, $"PID reuse detected for PID {request.Pid}: start time mismatch.");
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return new(false, "PermissionRequired", request.Pid, name, request.Operation, $"Cannot verify process identity ({e.GetType().Name}); protected or elevated process.");
            }

            if (request.Operation == ProcessControlOperation.Terminate)
            {
                try
                {
                    proc.Kill(entireProcessTree: false);
                    auditLog?.Invoke($"TERMINATED user process {name} (PID {request.Pid}) with explicit consent");
                    return new(true, "Terminated", request.Pid, name, request.Operation, $"Terminated user process '{name}' (PID {request.Pid}).");
                }
                catch (Exception e)
                {
                    return new(false, "Failed", request.Pid, name, request.Operation, $"Terminate failed: {e.Message}");
                }
            }

            var handle = OpenProcess(ProcessSuspendResume, false, request.Pid);
            if (handle == IntPtr.Zero)
                return new(false, "PermissionRequired", request.Pid, name, request.Operation, $"OpenProcess(PROCESS_SUSPEND_RESUME) denied for '{name}' (PID {request.Pid}).");

            try
            {
                var ntStatus = request.Operation == ProcessControlOperation.Suspend
                    ? NtSuspendProcess(handle)
                    : NtResumeProcess(handle);
                if (ntStatus != 0)
                    return new(false, "Failed", request.Pid, name, request.Operation, $"NTSTATUS 0x{ntStatus:X8} returned for {request.Operation} on '{name}'.");

                auditLog?.Invoke($"{request.Operation.ToString().ToUpperInvariant()} user process {name} (PID {request.Pid}) with explicit consent");
                return new(true, request.Operation == ProcessControlOperation.Suspend ? "Suspended" : "Resumed", request.Pid, name, request.Operation, $"{request.Operation} succeeded for '{name}' (PID {request.Pid}).");
            }
            finally
            {
                CloseHandle(handle);
            }
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr processHandle);

    [DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(IntPtr processHandle);
}
