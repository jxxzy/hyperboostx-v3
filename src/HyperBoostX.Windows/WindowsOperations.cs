using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Allowlisted, typed Windows diagnostic operations using trusted system paths and ProcessStartInfo.ArgumentList.
/// Zero arbitrary shell execution, zero cmd.exe /c, zero user-input interpolation.
/// </summary>
public static class WindowsOperations
{
    private const int MaxOutputChars = 16_384;

    public static bool IsElevated()
    {
        if (!OperatingSystem.IsWindows()) return false;
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static Task<DiagnosticReport> RunDismCheckHealthAsync(CancellationToken token) =>
        RunAllowlistedDismAsync("DISM CheckHealth", ["/Online", "/Cleanup-Image", "/CheckHealth"], TimeSpan.FromMinutes(3), token);

    public static Task<DiagnosticReport> RunDismScanHealthAsync(CancellationToken token) =>
        RunAllowlistedDismAsync("DISM ScanHealth", ["/Online", "/Cleanup-Image", "/ScanHealth"], TimeSpan.FromMinutes(10), token);

    public static Task<DiagnosticReport> RunDismRestoreHealthAsync(CancellationToken token) =>
        RunAllowlistedDismAsync("DISM RestoreHealth", ["/Online", "/Cleanup-Image", "/RestoreHealth"], TimeSpan.FromMinutes(30), token);

    public static Task<DiagnosticReport> RunSfcVerifyOnlyAsync(CancellationToken token) =>
        RunAllowlistedExecutableAsync("SFC VerifyOnly", Path.Combine(Environment.SystemDirectory, "sfc.exe"), ["/verifyonly"], TimeSpan.FromMinutes(10), token);

    private static async Task<DiagnosticReport> RunAllowlistedDismAsync(string operationName, string[] args, TimeSpan timeout, CancellationToken token)
    {
        var dismPath = Path.Combine(Environment.SystemDirectory, "dism.exe");
        if (!File.Exists(dismPath))
        {
            return new DiagnosticReport(operationName, DateTimeOffset.UtcNow,
            [
                new("Operation", operationName, "WindowsOperations allowlist", "Direct", "Available"),
                new("Status", "Unavailable: dism.exe not found in System32", dismPath, "Unavailable", "Unavailable")
            ], []);
        }

        if (!IsElevated())
        {
            return new DiagnosticReport(operationName, DateTimeOffset.UtcNow,
            [
                new("Operation", operationName, "WindowsOperations allowlist", "Direct", "Available"),
                new("Status", "PermissionRequired: DISM requires Administrator privileges.", "Windows UAC boundary", "Unavailable", "Unavailable"),
                new("Safe manual command", $"dism.exe {string.Join(' ', args)}", "Run in elevated Windows Terminal if desired", "Guidance", "Available"),
                new("Cancellation policy", "HyperBoostX never auto-elevates or runs destructive repairs without explicit consent.", "Safety Guard", "Guidance", "Available")
            ], []);
        }

        var psi = new ProcessStartInfo(dismPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in args) psi.ArgumentList.Add(arg);

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        linked.CancelAfter(timeout);

        try
        {
            using var proc = Process.Start(psi) ?? throw new HbxException("Failed to start dism.exe.");
            var stdoutTask = ReadBoundedAsync(proc.StandardOutput, linked.Token);
            var stderrTask = ReadBoundedAsync(proc.StandardError, linked.Token);
            await proc.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);

            var facts = new List<Fact>
            {
                new("Operation", operationName, "WindowsOperations allowlist (read-only)", "Direct", "Available"),
                new("Exit code", proc.ExitCode.ToString(), dismPath, "Measured", "Available"),
                new("Output", string.IsNullOrWhiteSpace(stdout) ? "(no stdout)" : stdout.Trim(), "dism.exe stdout (bounded 16 KiB)", "Direct", "Available")
            };
            if (!string.IsNullOrWhiteSpace(stderr))
                facts.Add(new("Errors", stderr.Trim(), "dism.exe stderr (bounded 16 KiB)", "Direct", "Available"));
            return new DiagnosticReport(operationName, DateTimeOffset.UtcNow, facts, []);
        }
        catch (OperationCanceledException)
        {
            return new DiagnosticReport(operationName, DateTimeOffset.UtcNow,
            [
                new("Operation", operationName, "WindowsOperations allowlist", "Direct", "Available"),
                new("Status", token.IsCancellationRequested ? "Cancelled by user (note: avoid interrupting active image repairs)." : "Timed out waiting for dism.exe.", dismPath, "Unavailable", "Unavailable")
            ], []);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return new DiagnosticReport(operationName, DateTimeOffset.UtcNow,
            [
                new("Operation", operationName, "WindowsOperations allowlist", "Direct", "Available"),
                new("Status", $"Failed: {ex.GetType().Name}", dismPath, "Unavailable", "Unavailable")
            ], []);
        }
    }

    private static async Task<DiagnosticReport> RunAllowlistedExecutableAsync(string operationName,string executablePath,string[] args,TimeSpan timeout,CancellationToken token)
    {
        if(!File.Exists(executablePath))return new(operationName,DateTimeOffset.UtcNow,[
            new("Operation",operationName,"WindowsOperations allowlist","Direct","Available"),
            new("Status","Unavailable: executable not found",executablePath,"Unavailable","Unavailable")],[]);
        if(!IsElevated())return new(operationName,DateTimeOffset.UtcNow,[
            new("Operation",operationName,"WindowsOperations allowlist","Direct","Available"),
            new("Status","PermissionRequired: Administrator privileges may be required by Windows.","Windows UAC boundary","Unavailable","Unavailable"),
            new("Safe manual command",$"{Path.GetFileName(executablePath)} {string.Join(' ',args)}","Run in elevated Windows Terminal if desired","Guidance","Available"),
            new("Cancellation policy","HyperBoostX never auto-elevates or runs repairs without explicit consent.","Safety Guard","Guidance","Available")],[]);
        var psi=new ProcessStartInfo(executablePath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var arg in args)psi.ArgumentList.Add(arg);
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token);linked.CancelAfter(timeout);
        try
        {
            using var proc=Process.Start(psi)??throw new HbxException($"Failed to start {Path.GetFileName(executablePath)}.");
            var stdoutTask=ReadBoundedAsync(proc.StandardOutput,linked.Token);var stderrTask=ReadBoundedAsync(proc.StandardError,linked.Token);
            await proc.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            var stdout=await stdoutTask.ConfigureAwait(false);var stderr=await stderrTask.ConfigureAwait(false);
            var facts=new List<Fact>{new("Operation",operationName,"WindowsOperations allowlist","Direct","Available"),new("Exit code",proc.ExitCode.ToString(),executablePath,"Measured","Available"),new("Output",string.IsNullOrWhiteSpace(stdout)?"(no stdout)":stdout.Trim(),$"{Path.GetFileName(executablePath)} stdout (bounded 16 KiB)","Direct","Available")};
            if(!string.IsNullOrWhiteSpace(stderr))facts.Add(new("Errors",stderr.Trim(),$"{Path.GetFileName(executablePath)} stderr (bounded 16 KiB)","Direct","Available"));
            return new(operationName,DateTimeOffset.UtcNow,facts,[]);
        }
        catch(OperationCanceledException){return new(operationName,DateTimeOffset.UtcNow,[new("Operation",operationName,"WindowsOperations allowlist","Direct","Available"),new("Status",token.IsCancellationRequested?"Cancelled by user":"Timed out waiting for process",executablePath,"Unavailable","Unavailable")],[]);}
        catch(Exception ex)when(ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException){return new(operationName,DateTimeOffset.UtcNow,[new("Operation",operationName,"WindowsOperations allowlist","Direct","Available"),new("Status",$"Failed: {ex.GetType().Name}",executablePath,"Unavailable","Unavailable")],[]);}
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken token)
    {
        var sb = new StringBuilder();
        var buffer = new char[1024];
        while (sb.Length < MaxOutputChars)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, MaxOutputChars - sb.Length)), token).ConfigureAwait(false);
            if (read <= 0) break;
            sb.Append(buffer, 0, read);
        }
        return sb.ToString();
    }

    public static IReadOnlyList<Fact> ReadWindowsUpdatePolicy()
    {
        var facts = new List<Fact>();
        try
        {
            using var wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate");
            var server = wu?.GetValue("WUServer")?.ToString();
            using var au = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU");
            var useServer = au?.GetValue("UseWUServer");
            if (!string.IsNullOrWhiteSpace(server) || (useServer is int i && i == 1))
                facts.Add(new("Windows Update policy", $"Managed (WSUS/enterprise policy detected · UseWUServer={useServer ?? 0})", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "Direct", "Available"));
            else
                facts.Add(new("Windows Update policy", "Standard (no WSUS server policy configured)", @"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "Direct", "Available"));
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            facts.Add(new("Windows Update policy", "Unavailable: " + ex.GetType().Name, @"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "Unavailable", "Unavailable"));
        }
        return facts;
    }

    /// <summary>
    /// On-demand background Windows Update Agent search for pending software updates.
    /// Separated strictly from QueryHistory and Win32_QuickFixEngineering. Never installs updates automatically.
    /// </summary>
    public static Task<DiagnosticReport> ScanPendingUpdatesAsync(CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>();
        facts.AddRange(ReadWindowsUpdatePolicy());
        facts.Add(new("Pending search scope", "On-demand WUA COM Search(\"IsInstalled=0 and Type='Software' and IsHidden=0\"). Read-only; updates are not downloaded or installed.", "COM Microsoft.Update.Session", "Guidance", "Available"));
        try
        {
            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (sessionType is null)
            {
                facts.Add(new("Pending updates", "Unavailable (Microsoft.Update.Session COM not registered)", "COM Microsoft.Update.Session", "Unavailable", "Unavailable"));
                return new DiagnosticReport("Windows Update (Pending)", DateTimeOffset.UtcNow, facts, []);
            }
            dynamic session = Activator.CreateInstance(sessionType)!;
            dynamic searcher = session.CreateUpdateSearcher();
            token.ThrowIfCancellationRequested();
            dynamic result = searcher.Search("IsInstalled=0 and Type='Software' and IsHidden=0");
            int count = (int)result.Updates.Count;
            facts.Add(new("Pending software updates", count == 0 ? "No pending software updates reported" : $"{count} pending software update(s) reported", "COM IUpdateSearcher::Search", "Direct", "Available"));
            for (int i = 0; i < Math.Min(count, 20); i++)
            {
                token.ThrowIfCancellationRequested();
                dynamic upd = result.Updates[i];
                string title = Convert.ToString(upd.Title) ?? "Update";
                bool downloaded = Convert.ToBoolean(upd.IsDownloaded);
                facts.Add(new($"Pending · {title}", downloaded ? "Downloaded (awaiting install)" : "Available to download via Windows Settings", "COM IUpdateSearcher::Search", "Direct", "Available"));
            }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            facts.Add(new("Pending updates", $"Unavailable (COM error {ex.HResult:X8} / {ex.GetType().Name}) — check network or WSUS policy.", "COM Microsoft.Update.Session", "Unavailable", "Unavailable"));
        }
        return new DiagnosticReport("Windows Update (Pending)", DateTimeOffset.UtcNow, facts, []);
    }, token);
}
