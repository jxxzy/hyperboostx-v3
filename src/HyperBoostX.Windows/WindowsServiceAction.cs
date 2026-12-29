using System.Management;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed class WindowsServiceAction : ISystemAction
{
    private readonly bool _start;
    public ActionInfo Info { get; }

    public WindowsServiceAction(bool start)
    {
        _start = start;
        Info = start
            ? new("windows.service.start", "Start selected Windows service", "Windows", "Start a validated non-protected service after administrator approval; protected/security/networking/cooling/anti-cheat services are blocked.", "Administrator · non-protected service", "High · reversible", "Immediate", "Win32_Service / SCM", true, true)
            : new("windows.service.stop", "Stop selected Windows service", "Windows", "Stop a validated non-protected service after administrator approval; protected/security/networking/cooling/anti-cheat services are blocked.", "Administrator · non-protected service", "High · reversible", "Immediate", "Win32_Service / SCM", true, true);
    }

    public void Validate(string target)
    {
        if (string.IsNullOrWhiteSpace(target) || target.Length > 80 || target.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '_' or '-' or '.')))
            throw new HbxException("HBX-SVC-0001: Service name is invalid.");
        var report = ReadService(target);
        if (!report.Exists) throw new HbxException("HBX-SVC-0002: Service does not exist.");
        if (SystemManagementProviders.IsProtectedService(target, report.DisplayName))
            throw new HbxException("HBX-SVC-0003: Protected Windows/security/networking/cooling/anti-cheat service is blocked.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var service = ReadService(target);
        return Task.FromResult(new State(service.Exists, "ServiceState", service.State));
    }

    public State Desired(string target, State before) => new(before.Exists, "ServiceState", _start ? "Running" : "Stopped");

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Validate(target);
        using var service = new ManagementObject($"Win32_Service.Name='{target.Replace("'", "''", StringComparison.Ordinal)}'");
        service.Get();
        var method = string.Equals(state.Value, "Running", StringComparison.OrdinalIgnoreCase) ? "StartService" : "StopService";
        service.InvokeMethod(method, null);
        return Task.CompletedTask;
    }

    private static ServiceState ReadService(string name)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\cimv2", $"SELECT Name,DisplayName,State FROM Win32_Service WHERE Name='{name.Replace("'", "''", StringComparison.Ordinal)}'");
            using var rows = searcher.Get();
            foreach (ManagementObject row in rows)
                using (row)
                    return new(true, row["State"]?.ToString() ?? "Unknown", row["DisplayName"]?.ToString() ?? name);
        }
        catch (Exception exception) when (exception is ManagementException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new HbxException($"HBX-SVC-0004: Service state is unavailable ({exception.GetType().Name}).");
        }
        return new(false, "Absent", name);
    }

    private sealed record ServiceState(bool Exists, string State, string DisplayName);
}

public sealed class WindowsServiceRestartAction : ISystemAction
{
    private long _restartSeq;
    public ActionInfo Info { get; } = new(
        "windows.service.restart",
        "Restart selected Windows service",
        "Windows",
        "Stop and start a validated non-protected Windows service after administrator approval; protected security/networking/cooling/anti-cheat services are blocked.",
        "Administrator · non-protected service",
        "High · reversible",
        "Immediate",
        "Win32_Service / SCM",
        true,
        true);

    public void Validate(string target) => new WindowsServiceAction(true).Validate(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        return Task.FromResult(new State(true, "ServiceRestartSeq", _restartSeq.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    public State Desired(string target, State before) =>
        new(true, "ServiceRestartSeq", (_restartSeq + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

    public async Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        using var service = new ManagementObject($"Win32_Service.Name='{target.Replace("'", "''", StringComparison.Ordinal)}'");
        service.Get();
        service.InvokeMethod("StopService", null);
        await Task.Delay(500, token).ConfigureAwait(false);
        service.InvokeMethod("StartService", null);
        Interlocked.Increment(ref _restartSeq);
    }
}

public sealed class WindowsServiceStartupAction : ISystemAction
{
    private static readonly string[] AllowedModes = ["Manual", "Disabled", "Automatic"];
    public ActionInfo Info { get; } = new(
        "windows.service.set_startup",
        "Change selected Windows service startup type",
        "Windows",
        "Change startup type (Manual, Disabled, Automatic) of a validated non-protected service after administrator approval; backup & rollback preserve prior StartMode.",
        "Administrator · non-protected service",
        "High · reversible",
        "Next reboot or service start",
        "Win32_Service / SCM",
        true,
        true);

    public static (string Name, string Mode) ParseTarget(string target)
    {
        var parts = (target ?? "").Split('|', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !AllowedModes.Contains(parts[1], StringComparer.Ordinal))
            throw new HbxException("HBX-SVC-START-0001: Target must be '<ServiceName>|<Manual|Disabled|Automatic>'.");
        return (parts[0], parts[1]);
    }

    public void Validate(string target)
    {
        var (name, _) = ParseTarget(target);
        new WindowsServiceAction(true).Validate(name);
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (name, _) = ParseTarget(target);
        Validate(target);
        using var service = new ManagementObject($"Win32_Service.Name='{name.Replace("'", "''", StringComparison.Ordinal)}'");
        service.Get();
        var mode = service["StartMode"]?.ToString() ?? "Unknown";
        return Task.FromResult(new State(true, "ServiceStartMode", mode));
    }

    public State Desired(string target, State before)
    {
        var (_, mode) = ParseTarget(target);
        return new State(before.Exists, "ServiceStartMode", mode == "Automatic" ? "Auto" : mode);
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (name, _) = ParseTarget(target);
        Validate(target);
        var wmiMode = state.Value == "Auto" ? "Automatic" : state.Value;
        if (!AllowedModes.Contains(wmiMode, StringComparer.Ordinal))
            throw new HbxException("HBX-SVC-START-0002: Unsupported startup mode.");
        using var service = new ManagementObject($"Win32_Service.Name='{name.Replace("'", "''", StringComparison.Ordinal)}'");
        service.Get();
        var rc = Convert.ToUInt32(service.InvokeMethod("ChangeStartMode", [wmiMode]) ?? 1u);
        if (rc != 0) throw new HbxException($"HBX-SVC-START-0003: ChangeStartMode failed with WMI return code {rc}.");
        return Task.CompletedTask;
    }
}
