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
