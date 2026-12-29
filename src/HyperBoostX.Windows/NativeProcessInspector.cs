using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Native Windows process tree and resource inspector (read-only Process Explorer equivalent).
/// Builds parent-child relationships via Win32_Process without external dependencies.
/// </summary>
public static class NativeProcessInspector
{
    public sealed record ProcessTreeNode(
        int Pid,
        int ParentPid,
        string Name,
        string ExecutablePath,
        double WorkingSetMiB,
        uint ThreadCount,
        uint HandleCount,
        bool Protected,
        int ChildCount,
        string ParentName);

    public static Task<DiagnosticReport> ScanProcessTreeAsync(CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        var facts = new List<Fact>();
        var raw = new List<(int Pid, int ParentPid, string Name, string Path, double MemMiB, uint Threads, uint Handles)>();

        try
        {
            using var searcher = new ManagementObjectSearcher(
                new ManagementScope(@"root\cimv2"),
                new ObjectQuery("SELECT ProcessId,ParentProcessId,Name,ExecutablePath,WorkingSetSize,ThreadCount,HandleCount FROM Win32_Process"),
                new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(8), ReturnImmediately = false, Rewindable = false });
            using var rows = searcher.Get();
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    var pid = Convert.ToInt32(row["ProcessId"] ?? 0);
                    var ppid = Convert.ToInt32(row["ParentProcessId"] ?? 0);
                    var name = row["Name"]?.ToString() ?? $"PID {pid}";
                    var exePath = row["ExecutablePath"]?.ToString() ?? "";
                    var ws = Convert.ToDouble(row["WorkingSetSize"] ?? 0) / 1_048_576d;
                    var threads = Convert.ToUInt32(row["ThreadCount"] ?? 0);
                    var handles = Convert.ToUInt32(row["HandleCount"] ?? 0);
                    raw.Add((pid, ppid, name, exePath, ws, threads, handles));
                }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Process tree", "Unavailable: " + ex.GetType().Name, "Win32_Process", "Unavailable", "Unavailable"));
            return new DiagnosticReport("Native Process Tree", DateTimeOffset.UtcNow, facts, []);
        }

        var byPid = raw.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());
        var childCounts = raw.GroupBy(p => p.ParentPid).ToDictionary(g => g.Key, g => g.Count());
        var nodes = raw.Select(p =>
        {
            var shortName = Path.GetFileNameWithoutExtension(p.Name);
            var isProtected = SafetyGuard.ProtectedProcess(shortName);
            var parentName = byPid.TryGetValue(p.ParentPid, out var parent) ? $"{parent.Name} ({parent.Pid})" : $"PID {p.ParentPid} (exited/root)";
            return new ProcessTreeNode(p.Pid, p.ParentPid, p.Name, p.Path, p.MemMiB, p.Threads, p.Handles, isProtected, childCounts.GetValueOrDefault(p.Pid), parentName);
        }).ToArray();

        var protectedCount = nodes.Count(n => n.Protected);
        var rootCount = nodes.Count(n => !byPid.ContainsKey(n.ParentPid));
        facts.Add(new("Process tree summary", $"{nodes.Length:N0} processes · {rootCount:N0} root node(s) · {protectedCount:N0} protected system/security/anti-cheat process(es)", "Win32_Process", "Measured", "Available"));

        foreach (var node in nodes.OrderByDescending(n => n.WorkingSetMiB).Take(40))
        {
            var tag = node.Protected ? "Protected" : "Standard";
            var pathNote = string.IsNullOrWhiteSpace(node.ExecutablePath) ? "Path unavailable" : ReportExport.Redact(node.ExecutablePath);
            facts.Add(new($"Tree · {node.Name} (PID {node.Pid})",
                string.Create(CultureInfo.InvariantCulture, $"Parent: {node.ParentName} · Children: {node.ChildCount} · RAM {node.WorkingSetMiB:F1} MiB · Threads {node.ThreadCount} · Handles {node.HandleCount} · {tag} · {pathNote}"),
                "Win32_Process", "Direct", "Available"));
        }

        return new DiagnosticReport("Native Process Tree", DateTimeOffset.UtcNow, facts, []);
    }, token);
}
