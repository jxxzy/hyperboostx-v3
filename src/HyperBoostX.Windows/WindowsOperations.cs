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

    public static string InterpretDismExitCode(int exitCode) => exitCode switch
    {
        0 => "0 (Success — component store check completed without error)",
        3010 => "3010 (Success — Windows restart required to complete servicing)",
        740 => "740 (Elevation required — run from an Administrator context)",
        87 => "87 (Invalid parameter reported by DISM)",
        unchecked((int)0x800F081F) => "0x800F081F (Source files could not be found — verify Windows Update or offline repair source)",
        unchecked((int)0x800F0906) => "0x800F0906 (Source files could not be downloaded — check network/WSUS policy)",
        _ => $"{exitCode} (0x{exitCode:X8} — inspect CBS.log / DISM.log for servicing details)"
    };

    public static string InterpretSfcExitCode(int exitCode) => exitCode switch
    {
        0 => "0 (Completed — inspect stdout and CBS.log [SR] entries for integrity verification details)",
        1 => "1 (Error or elevated permissions required — verify Administrator context and CBS.log)",
        _ => $"{exitCode} (0x{exitCode:X8} — inspect CBS.log [SR] entries for details)"
    };

    public static Fact ReadCbsTailSummary(string? cbsPathOverride = null)
    {
        var path = cbsPathOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Logs", "CBS", "CBS.log");
        if (!File.Exists(path))
            return new("CBS.log correlation", "Unavailable: CBS.log file not found", path, "Unavailable", "Unavailable");
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            const int tailBytes = 64 * 1024;
            if (stream.Length > tailBytes) stream.Seek(-tailBytes, SeekOrigin.End);
            using var reader = new StreamReader(stream, Encoding.UTF8, true);
            var text = reader.ReadToEnd();
            var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var srCount = lines.Count(l => l.Contains("[SR]", StringComparison.OrdinalIgnoreCase));
            var errCount = lines.Count(l => l.Contains("Cannot repair", StringComparison.OrdinalIgnoreCase) || l.Contains("Error", StringComparison.OrdinalIgnoreCase));
            var lastSr = lines.LastOrDefault(l => l.Contains("[SR]", StringComparison.OrdinalIgnoreCase));
            var excerpt = lastSr is null ? "No [SR] entries in last 64 KiB." : ReportExport.Redact(lastSr.Length > 160 ? lastSr[..160] + "…" : lastSr);
            return new("CBS.log correlation", $"Last 64 KiB tail: {srCount} [SR] entry(ies), {errCount} error/cannot-repair mention(s). Latest [SR]: {excerpt}", path, "Measured", "Available");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new("CBS.log correlation", $"Unavailable ({ex.GetType().Name})", path, "Unavailable", "Unavailable");
        }
    }

    public static IReadOnlyList<Fact> ReadPendingRestartIndicators()
    {
        var facts = new List<Fact>();
        try
        {
            using var cbs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            facts.Add(new("Restart indicator · CBS RebootPending", cbs is not null ? "Pending restart flagged" : "Not flagged", @"HKLM\...\Component Based Servicing\RebootPending", "Direct", "Available"));
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            facts.Add(new("Restart indicator · CBS RebootPending", "Unavailable: " + ex.GetType().Name, @"HKLM\...\CBS", "Unavailable", "Unavailable"));
        }
        try
        {
            using var wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            facts.Add(new("Restart indicator · Windows Update RebootRequired", wu is not null ? "Pending restart flagged" : "Not flagged", @"HKLM\...\WindowsUpdate\Auto Update\RebootRequired", "Direct", "Available"));
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            facts.Add(new("Restart indicator · Windows Update RebootRequired", "Unavailable: " + ex.GetType().Name, @"HKLM\...\WindowsUpdate", "Unavailable", "Unavailable"));
        }
        try
        {
            using var sm = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager");
            var pendingRenames = sm?.GetValue("PendingFileRenameOperations") as string[];
            var count = pendingRenames?.Count(s => !string.IsNullOrWhiteSpace(s)) ?? 0;
            facts.Add(new("Restart indicator · PendingFileRenameOperations", count == 0 ? "0 queued rename entries" : $"{count} queued file-rename entry(ies)", @"HKLM\...\Session Manager", "Direct", "Available"));
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            facts.Add(new("Restart indicator · PendingFileRenameOperations", "Unavailable: " + ex.GetType().Name, @"HKLM\...\Session Manager", "Unavailable", "Unavailable"));
        }
        return facts;
    }

    public static Task<DiagnosticReport> RunDismCheckHealthAsync(CancellationToken token) =>
        RunAllowlistedDismAsync("DISM CheckHealth", ["/Online", "/Cleanup-Image", "/CheckHealth"], TimeSpan.FromMinutes(3), token);

    public static Task<DiagnosticReport> RunDismScanHealthAsync(CancellationToken token) =>
        RunAllowlistedDismAsync("DISM ScanHealth", ["/Online", "/Cleanup-Image", "/ScanHealth"], TimeSpan.FromMinutes(10), token);

    public static Task<DiagnosticReport> RunDismRestoreHealthAsync(CancellationToken token) =>
        RunAllowlistedDismAsync("DISM RestoreHealth", ["/Online", "/Cleanup-Image", "/RestoreHealth"], TimeSpan.FromMinutes(30), token);

    public static Task<DiagnosticReport> RunSfcVerifyOnlyAsync(CancellationToken token) =>
        RunAllowlistedExecutableAsync("SFC VerifyOnly", Path.Combine(Environment.SystemDirectory, "sfc.exe"), ["/verifyonly"], TimeSpan.FromMinutes(10), token);

    public static Task<DiagnosticReport> RunSfcScanNowAsync(CancellationToken token) =>
        RunAllowlistedExecutableAsync("SFC ScanNow", Path.Combine(Environment.SystemDirectory, "sfc.exe"), ["/scannow"], TimeSpan.FromMinutes(20), token);

    public static Task<DiagnosticReport> RunChkdskReadOnlyAsync(CancellationToken token) =>
        RunAllowlistedExecutableAsync("CHKDSK Read-Only (C:)", Path.Combine(Environment.SystemDirectory, "chkdsk.exe"), ["C:"], TimeSpan.FromMinutes(10), token);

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
                new("Exit code", InterpretDismExitCode(proc.ExitCode), dismPath, "Measured", "Available"),
                new("Output", string.IsNullOrWhiteSpace(stdout) ? "(no stdout)" : stdout.Trim(), "dism.exe stdout (bounded 16 KiB)", "Direct", "Available"),
                ReadCbsTailSummary()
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
            var facts=new List<Fact>{new("Operation",operationName,"WindowsOperations allowlist","Direct","Available"),new("Exit code",InterpretSfcExitCode(proc.ExitCode),executablePath,"Measured","Available"),new("Output",string.IsNullOrWhiteSpace(stdout)?"(no stdout)":stdout.Trim(),$"{Path.GetFileName(executablePath)} stdout (bounded 16 KiB)","Direct","Available"),ReadCbsTailSummary()};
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
        facts.AddRange(ReadPendingRestartIndicators());
        facts.Add(new("Pending search scope", "On-demand WUA COM Search(\"IsInstalled=0 and IsHidden=0\"). Read-only; updates are not downloaded or installed. Microsoft Store app updates are managed separately by Microsoft Store.", "COM Microsoft.Update.Session", "Guidance", "Available"));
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
            dynamic result = searcher.Search("IsInstalled=0 and IsHidden=0");
            int count = (int)result.Updates.Count;
            int softwareCount = 0, driverCount = 0, defenderCount = 0;
            var itemFacts = new List<Fact>();
            for (int i = 0; i < Math.Min(count, 25); i++)
            {
                token.ThrowIfCancellationRequested();
                dynamic upd = result.Updates[i];
                string title = Convert.ToString(upd.Title) ?? "Update";
                bool downloaded = Convert.ToBoolean(upd.IsDownloaded);
                string channel = "Software";
                if (title.Contains("Defender", StringComparison.OrdinalIgnoreCase) || title.Contains("Security Intelligence", StringComparison.OrdinalIgnoreCase))
                { channel = "Defender"; defenderCount++; }
                else if (title.Contains("Driver", StringComparison.OrdinalIgnoreCase))
                { channel = "Driver"; driverCount++; }
                else softwareCount++;
                itemFacts.Add(new($"Pending [{channel}] · {title}", downloaded ? "Downloaded (awaiting install)" : "Available via Windows Settings", "COM IUpdateSearcher::Search", "Direct", "Available"));
            }
            facts.Add(new("Pending update summary", count == 0 ? "0 pending WUA updates reported" : $"{count} pending WUA update(s) (Software: {softwareCount}, Defender: {defenderCount}, Driver: {driverCount})", "COM IUpdateSearcher::Search", "Direct", "Available"));
            facts.AddRange(itemFacts);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            facts.Add(new("Pending updates", $"Unavailable (COM error {ex.HResult:X8} / {ex.GetType().Name}) — check network or WSUS policy.", "COM Microsoft.Update.Session", "Unavailable", "Unavailable"));
        }
        return new DiagnosticReport("Windows Update (Pending)", DateTimeOffset.UtcNow, facts, []);
    }, token);

    public sealed record WindowsUpdateRow(
        string KbId,
        string Title,
        string Channel,
        string Status,
        string Date,
        string RebootRequired,
        string ReversibilityNote);

    public static Task<IReadOnlyList<WindowsUpdateRow>> ReadStructuredUpdateInventoryAsync(CancellationToken token) => Task.Run(() =>
    {
        var rows = new List<WindowsUpdateRow>();
        var kbRegex = new System.Text.RegularExpressions.Regex(@"KB\d{6,8}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        try
        {
            using var qfe = new System.Management.ManagementObjectSearcher(@"root\cimv2", "SELECT HotFixID,Description,InstalledOn FROM Win32_QuickFixEngineering");
            using var qfeRows = qfe.Get();
            foreach (System.Management.ManagementObject row in qfeRows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    var kb = row["HotFixID"]?.ToString() ?? "OS-QFE";
                    var desc = row["Description"]?.ToString() ?? "Windows Servicing Update";
                    var date = row["InstalledOn"]?.ToString() ?? "Unknown";
                    rows.Add(new(kb, desc, "OS Servicing (QFE)", "Installed", date, "Unknown", "Manage uninstall via Windows Settings / wusa if supported"));
                    if (rows.Count >= 40) break;
                }
        }
        catch { }

        try
        {
            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (sessionType is not null)
            {
                dynamic session = Activator.CreateInstance(sessionType)!;
                dynamic searcher = session.CreateUpdateSearcher();
                int total = (int)searcher.GetTotalHistoryCount();
                int take = Math.Min(total, 25);
                if (take > 0)
                {
                    dynamic history = searcher.QueryHistory(0, take);
                    for (int i = 0; i < (int)history.Count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        dynamic entry = history[i];
                        string title = Convert.ToString(entry.Title) ?? "Windows Update";
                        DateTime date = Convert.ToDateTime(entry.Date);
                        int resCode = Convert.ToInt32(entry.ResultCode);
                        var kbMatch = kbRegex.Match(title);
                        var kb = kbMatch.Success ? kbMatch.Value.ToUpperInvariant() : "WUA";
                        var channel = title.Contains("Defender", StringComparison.OrdinalIgnoreCase) ? "Defender"
                            : title.Contains("Driver", StringComparison.OrdinalIgnoreCase) ? "Driver" : "WUA Software";
                        var status = resCode switch { 2 => "Succeeded", 3 => "WithErrors", 4 => "Failed", 5 => "Aborted", _ => "InProgress" };
                        var rev = channel == "Defender" ? "Definition update (do not roll back)" : "Review via Windows Settings Update History";
                        rows.Add(new(kb, title, channel, status, date.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), "No", rev));
                    }
                }
            }
        }
        catch { }

        if (rows.Count == 0)
            rows.Add(new("N/A", "No update history records exposed to this user context.", "Windows Update", "Unavailable", "", "Unknown", "Check Windows Settings -> Windows Update"));

        return (IReadOnlyList<WindowsUpdateRow>)rows.AsReadOnly();
    }, token);
}
