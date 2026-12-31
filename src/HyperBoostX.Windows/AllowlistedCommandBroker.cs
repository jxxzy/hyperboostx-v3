using System.Diagnostics;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record BrokerExecutionResult(
    bool Success,
    string OperationId,
    string ExecutablePath,
    string ExecutableSha256,
    int ExitCode,
    bool RequiresElevation,
    bool PermissionDenied,
    bool RebootRequired,
    string ParsedSummary,
    string StdoutExcerpt,
    string StderrExcerpt,
    string EvidencePath,
    long DurationMs,
    string RollbackOperationId);

/// <summary>
/// Closed allowlisted broker for fixed Windows system utilities (sfc, dism, chkdsk, ipconfig, powercfg)
/// and allowlisted PowerShell backend delegation (script.storage.recycle_bin_cleanup).
/// Zero free-form command strings, zero PATH lookup, zero cmd.exe /c, strictly ProcessStartInfo.ArgumentList,
/// executable SHA-256 hashing, timeout, cancellation, exit-code mapping, and redacted evidence persistence.
/// </summary>
public sealed class AllowlistedCommandBroker
{
    private const int MaxOutputChars = 16_384;
    private static readonly Regex SafeGuidPattern = new(@"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$", RegexOptions.Compiled);
    private static readonly Regex SafeDriveLetterPattern = new(@"^[A-Z]:$", RegexOptions.Compiled);

    public static readonly HashSet<string> AllowedOptionalFeatures = new(StringComparer.OrdinalIgnoreCase)
    {
        "TelnetClient",
        "TFTP",
        "WorkFolders-Client",
        "Printing-PrintToPDFServices-Features"
    };

    private static string Sys(string exe) => Path.Combine(Environment.SystemDirectory, exe);

    public static IReadOnlyList<AllowlistedOperation> Operations { get; } = Array.AsReadOnly<AllowlistedOperation>(
    [
        new("script.repair.sfc", Sys("sfc.exe"), ["/verifyonly"], true, TimeSpan.FromMinutes(10), [0], "SfcParser", "none"),
        new("script.repair.dism_check", Sys("dism.exe"), ["/Online", "/Cleanup-Image", "/CheckHealth"], true, TimeSpan.FromMinutes(3), [0, 3010], "DismParser", "none"),
        new("script.repair.chkdsk_readonly", Sys("chkdsk.exe"), ["C:"], true, TimeSpan.FromMinutes(10), [0, 1], "ChkdskParser", "none"),
        new("script.network.flush_dns", Sys("ipconfig.exe"), ["/flushdns"], true, TimeSpan.FromSeconds(30), [0], "IpconfigParser", "none"),
        new("script.network.adapter_renew", Sys("ipconfig.exe"), ["/renew"], true, TimeSpan.FromSeconds(45), [0], "IpconfigParser", "none"),
        new("script.power.apply_profile", Sys("powercfg.exe"), ["/getactivescheme"], false, TimeSpan.FromSeconds(30), [0], "PowerCfgParser", "windows.power.set_plan"),
        new("script.optional_feature.inspect", Sys("dism.exe"), ["/Online", "/Get-Features", "/Format:Table"], true, TimeSpan.FromMinutes(2), [0], "OptionalFeatureParser", "none"),
        new("script.optional_feature.enable", Sys("dism.exe"), ["/Online", "/Enable-Feature", "/NoRestart"], true, TimeSpan.FromMinutes(5), [0, 3010], "OptionalFeatureParser", "script.optional_feature.disable"),
        new("script.optional_feature.disable", Sys("dism.exe"), ["/Online", "/Disable-Feature", "/NoRestart"], true, TimeSpan.FromMinutes(5), [0, 3010], "OptionalFeatureParser", "script.optional_feature.enable"),
        new("script.storage.recycle_bin_cleanup", Sys("WindowsPowerShell\\v1.0\\powershell.exe"), ["-NoProfile", "-NonInteractive"], false, TimeSpan.FromSeconds(45), [0], "SecureScriptDelegate", "none"),
        new("script.storage.drive_optimize", Sys("defrag.exe"), ["/O", "/U", "/V"], true, TimeSpan.FromMinutes(15), [0], "DefragParser", "none")
    ]);

    public static AllowlistedOperation? Find(string operationId) =>
        Operations.FirstOrDefault(o => string.Equals(o.OperationId, operationId, StringComparison.Ordinal));

    public static async Task<BrokerExecutionResult> ExecuteAsync(
        string operationId,
        string evidenceRoot,
        CancellationToken token,
        string? validatedParameter = null,
        bool userConsented = false,
        SecureScriptRunner? scriptRunner = null)
    {
        var op = Find(operationId)
            ?? throw new HbxException($"HBX-BROKER-0001: Operation '{operationId}' is not in AllowlistedCommandBroker.");

        if (!string.IsNullOrEmpty(validatedParameter) &&
            (validatedParameter.Contains("..", StringComparison.Ordinal) || validatedParameter.Any(c => char.IsControl(c) || c is ';' or '&' or '|' or '`' or '$')))
            throw new HbxException("HBX-BROKER-0002: Unsafe characters rejected by AllowlistedCommandBroker.");

        if (operationId == "script.storage.recycle_bin_cleanup")
        {
            if (scriptRunner is null)
                throw new HbxException("HBX-BROKER-0003: SecureScriptRunner required for script.storage.recycle_bin_cleanup.");
            var res = await scriptRunner.ExecuteAsync(new ScriptExecutionRequest("script.storage.trim_recycle_bin", "", UserConsented: userConsented), token).ConfigureAwait(false);
            return new BrokerExecutionResult(
                res.Success, operationId, op.ExecutablePath, res.ScriptSha256, (int)res.ExitCode,
                false, res.ExitCode == ScriptExitCode.PermissionRequired, false,
                res.Message, res.After, res.StderrDiagnostic, res.EvidencePath, res.DurationMs, op.RollbackOperationId);
        }

        // Reject arbitrary PATH binaries — must reside strictly inside SystemDirectory
        var fullExe = Path.GetFullPath(op.ExecutablePath);
        var sysPrefix = Path.GetFullPath(Environment.SystemDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!fullExe.StartsWith(sysPrefix, StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-BROKER-0004: Broker refuses executables outside Windows SystemDirectory.");
        if (!File.Exists(fullExe))
            return WriteEvidenceAndReturn(evidenceRoot, op, fullExe, "", -1, false, false, "Unavailable: executable not found.", "", "", 0);

        var exeSha = ComputeFileSha256(fullExe);
        var args = BuildStrictArguments(op, validatedParameter);

        if (op.RequiresElevation && !WindowsOperations.IsElevated())
        {
            return WriteEvidenceAndReturn(
                evidenceRoot, op, fullExe, exeSha, 740, true, false,
                $"PermissionRequired: '{op.OperationId}' requires Administrator elevation (UAC). Safe command: {Path.GetFileName(fullExe)} {string.Join(' ', args)}",
                "", "", 0);
        }

        var sw = Stopwatch.StartNew();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        linked.CancelAfter(op.Timeout);

        var psi = new ProcessStartInfo(fullExe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in args) psi.ArgumentList.Add(arg);

        try
        {
            using var proc = Process.Start(psi) ?? throw new HbxException($"HBX-BROKER-0005: Failed to launch {Path.GetFileName(fullExe)}.");
            var stdoutTask = ReadBoundedAsync(proc.StandardOutput, linked.Token);
            var stderrTask = ReadBoundedAsync(proc.StandardError, linked.Token);
            await proc.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            sw.Stop();

            var rebootReq = proc.ExitCode == 3010;
            var ok = op.AllowedExitCodes.Contains(proc.ExitCode);
            var parsed = ParseOutput(op.EvidenceParser, proc.ExitCode, stdout);
            return WriteEvidenceAndReturn(
                evidenceRoot, op, fullExe, exeSha, proc.ExitCode, false, rebootReq,
                parsed, stdout.Trim(), stderr.Trim(), sw.ElapsedMilliseconds, okOverride: ok);
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            var reason = token.IsCancellationRequested ? "Cancelled by user." : $"Timed out after {op.Timeout.TotalSeconds:F0}s.";
            return WriteEvidenceAndReturn(evidenceRoot, op, fullExe, exeSha, -2, false, false, reason, "", "", sw.ElapsedMilliseconds);
        }
    }

    private static List<string> BuildStrictArguments(AllowlistedOperation op, string? param)
    {
        var args = op.FixedArguments.ToList();
        if (op.OperationId is "script.optional_feature.enable" or "script.optional_feature.disable")
        {
            if (string.IsNullOrWhiteSpace(param) || !AllowedOptionalFeatures.Contains(param.Trim()))
                throw new HbxException($"HBX-OPTFEAT-0001: Optional feature '{param}' is not in the safe allowlist ({string.Join(", ", AllowedOptionalFeatures)}).");
            args.Add($"/FeatureName:{param.Trim()}");
        }
        else if (op.OperationId == "script.power.apply_profile" && !string.IsNullOrWhiteSpace(param))
        {
            if (!SafeGuidPattern.IsMatch(param.Trim()))
                throw new HbxException("HBX-BROKER-0006: Power scheme target must be a valid GUID.");
            args.Clear();
            args.Add("/setactive");
            args.Add(param.Trim());
        }
        else if (op.OperationId == "script.storage.drive_optimize")
        {
            var vol = (param ?? "").Trim().ToUpperInvariant();
            if (!SafeDriveLetterPattern.IsMatch(vol))
                throw new HbxException("HBX-DEFRAG-0001: Drive target must be a fixed local drive letter like 'C:'.");
            var di = new DriveInfo(vol + "\\");
            if (!di.IsReady || di.DriveType != DriveType.Fixed)
                throw new HbxException("HBX-DEFRAG-0002: Only ready fixed local volumes are eligible for optimization.");
            args.Clear();
            args.Add(vol);
            args.Add("/O");
            args.Add("/U");
            args.Add("/V");
        }
        return args;
    }

    private static string ParseOutput(string parser, int exitCode, string stdout) => parser switch
    {
        "SfcParser" => WindowsOperations.InterpretSfcExitCode(exitCode),
        "DismParser" => WindowsOperations.InterpretDismExitCode(exitCode),
        "ChkdskParser" => exitCode == 0 ? "0 (CHKDSK read-only found no file-system errors)" : $"Exit {exitCode} (inspect stdout & run official repair if needed)",
        "IpconfigParser" => exitCode == 0 ? "0 (Network command completed cleanly)" : $"Exit {exitCode} (network adapter state reported error)",
        "PowerCfgParser" => exitCode == 0 ? $"0 (PowerCfg verified: {FirstLine(stdout)})" : $"Exit {exitCode}",
        "OptionalFeatureParser" => exitCode == 3010 ? "3010 (Success — Windows restart required)" : exitCode == 0 ? "0 (DISM optional feature command succeeded)" : WindowsOperations.InterpretDismExitCode(exitCode),
        "DefragParser" => exitCode == 0 ? $"0 (Optimize Drives completed: {FirstLine(stdout)})" : $"Exit {exitCode} (defrag.exe reported error or requires elevation)",
        _ => $"Exit {exitCode}"
    };

    private static string FirstLine(string s)
    {
        var line = (s ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        return line.Length > 120 ? line[..120] : line;
    }

    private static BrokerExecutionResult WriteEvidenceAndReturn(
        string evidenceRoot, AllowlistedOperation op, string exePath, string exeSha,
        int exitCode, bool permDenied, bool rebootReq, string summary, string stdout, string stderr,
        long durationMs, bool? okOverride = null)
    {
        var dir = SafePaths.Under(evidenceRoot, "BrokerEvidence");
        Directory.CreateDirectory(dir);
        var fileName = $"{op.OperationId.Replace('.', '-')}-{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}.json";
        var path = SafePaths.Under(dir, fileName);
        var ok = okOverride ?? (exitCode >= 0 && op.AllowedExitCodes.Contains(exitCode) && !permDenied);
        var redactedOut = ReportExport.Redact(stdout.Length > 4096 ? stdout[..4096] : stdout);
        var redactedErr = ReportExport.Redact(stderr.Length > 2048 ? stderr[..2048] : stderr);
        var payload = new
        {
            operationId = op.OperationId,
            executablePath = exePath,
            executableSha256 = exeSha,
            exitCode,
            success = ok,
            permissionDenied = permDenied,
            rebootRequired = rebootReq,
            parsedSummary = ReportExport.Redact(summary),
            rollbackOperationId = op.RollbackOperationId,
            timestampUtc = DateTimeOffset.UtcNow,
            durationMs,
            stdout = redactedOut,
            stderr = redactedErr
        };
        File.WriteAllText(path, Json.Write(payload), new UTF8Encoding(false));
        return new BrokerExecutionResult(ok, op.OperationId, exePath, exeSha, exitCode, op.RequiresElevation, permDenied, rebootReq, summary, redactedOut, redactedErr, path, durationMs, op.RollbackOperationId);
    }

    private static string ComputeFileSha256(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return Convert.ToHexString(SHA256.HashData(fs));
        }
        catch { return "UNAVAILABLE"; }
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken token)
    {
        var sb = new StringBuilder();
        var buffer = new char[1024];
        while (sb.Length < MaxOutputChars)
        {
            var n = await reader.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, MaxOutputChars - sb.Length)), token).ConfigureAwait(false);
            if (n <= 0) break;
            sb.Append(buffer, 0, n);
        }
        return sb.ToString();
    }
}
