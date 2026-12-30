using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Controlled, fail-closed PowerShell 5.1 script backend runner.
/// Executes ONLY fixed, SHA-256-verified allowlisted scripts under scripts/backend/ with typed JSON
/// input/output, strict timeouts, cancellation, reparse-point rejection, and audit evidence.
/// Never invokes powershell.exe -Command or cmd.exe /c with user input.
/// </summary>
public sealed class SecureScriptRunner
{
    private const int MaxOutputBytes = 512 * 1024;
    private readonly string _scriptsRoot;
    private readonly string _manifestPath;
    private readonly string _defaultEvidenceRoot;
    private readonly ScriptTrustPolicy _policy;
    private readonly Journal? _journal;
    private readonly ConcurrentDictionary<string, byte> _seenTransactions = new(StringComparer.Ordinal);
    private readonly string? _customPowerShellPath;
    private readonly bool? _elevationOverrideForTests;

    public SecureScriptRunner(
        string? scriptsRoot = null,
        string? manifestPath = null,
        string? defaultEvidenceRoot = null,
        ScriptTrustPolicy? policy = null,
        Journal? journal = null,
        string? customPowerShellPath = null,
        bool? elevationOverrideForTests = null)
    {
        var baseDir = AppContext.BaseDirectory;
        _scriptsRoot = ResolveDefaultScriptsRoot(scriptsRoot, baseDir);
        _manifestPath = ResolveDefaultManifestPath(manifestPath, baseDir, _scriptsRoot);
        _defaultEvidenceRoot = defaultEvidenceRoot
            ?? journal?.Root
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperBoostX", "v3");
        _policy = policy ?? ScriptTrustPolicy.SameElevationDevelopment();
        _journal = journal;
        _customPowerShellPath = customPowerShellPath;
        _elevationOverrideForTests = elevationOverrideForTests;
    }

    public string ScriptsRoot => _scriptsRoot;
    public string ManifestPath => _manifestPath;

    public static bool IsCurrentProcessElevated()
    {
        if (!OperatingSystem.IsWindows()) return false;
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public bool ValidateManifestIntegrity(out IReadOnlyList<string> issues)
    {
        var list = new List<string>();
        if (!Directory.Exists(_scriptsRoot))
        {
            list.Add($"Scripts root directory missing: {_scriptsRoot}");
            issues = list;
            return false;
        }
        if (HasReparsePoint(_scriptsRoot))
        {
            list.Add($"Scripts root contains reparse point/junction: {_scriptsRoot}");
            issues = list;
            return false;
        }
        if (!File.Exists(_manifestPath))
        {
            list.Add($"Script manifest missing: {_manifestPath}");
            issues = list;
            return false;
        }
        try
        {
            var manifest = LoadManifest();
            var commonPath = Path.Combine(_scriptsRoot, manifest.HelperRelativePath);
            if (!File.Exists(commonPath))
                list.Add($"Helper script missing: {manifest.HelperRelativePath}");
            else if (!string.Equals(ComputeSha256(commonPath), manifest.HelperSha256, StringComparison.OrdinalIgnoreCase))
                list.Add($"SHA-256 mismatch for helper script {manifest.HelperRelativePath}");

            foreach (var entry in manifest.Scripts)
            {
                if (!SafeResolveUnderRoot(entry.RelativePath, out var resolved))
                {
                    list.Add($"Invalid script path in manifest: {entry.RelativePath}");
                    continue;
                }
                if (!File.Exists(resolved))
                {
                    list.Add($"Missing script: {entry.RelativePath}");
                    continue;
                }
                if (!string.Equals(ComputeSha256(resolved), entry.Sha256, StringComparison.OrdinalIgnoreCase))
                    list.Add($"SHA-256 mismatch: {entry.RelativePath}");
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or HbxException)
        {
            list.Add($"Manifest parse error: {ex.Message}");
        }
        issues = list;
        return list.Count == 0;
    }

    public async Task<ScriptExecutionResult> ExecuteAsync(ScriptExecutionRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sw = Stopwatch.StartNew();
        var txnId = string.IsNullOrWhiteSpace(request.TransactionId) ? $"txn-{Guid.NewGuid():N}"[..20] : request.TransactionId.Trim();
        var evidenceDir = ResolveEvidenceDirectory(request.EvidenceDirectory);
        var evidenceFile = Path.Combine(evidenceDir, $"{SanitizeFileName(txnId)}.json");

        ScriptExecutionResult Fail(ScriptExitCode code, string message, string before = "", string after = "", string stderr = "", string sha = "")
        {
            sw.Stop();
            var res = new ScriptExecutionResult(
                false, code, request.ActionId ?? "", txnId, request.Target ?? "",
                before, after, false, false, null, evidenceFile,
                ReportExport.Redact(message), ReportExport.Redact(stderr), sha, sw.ElapsedMilliseconds);
            WriteEvidenceSafe(evidenceFile, res);
            return res;
        }

        if (string.IsNullOrWhiteSpace(txnId) || txnId.Length > 64 || txnId.Any(c => !(char.IsLetterOrDigit(c) || c is '-' or '_')))
            return Fail(ScriptExitCode.InvalidInput, "HBX-SCRIPT-0001: TransactionId contains invalid characters.");

        if (!_seenTransactions.TryAdd(txnId, 0))
            return Fail(ScriptExitCode.InvalidInput, $"HBX-SCRIPT-0002: Duplicate or replayed TransactionId '{txnId}' rejected.");

        var definition = ScriptAllowlistCatalog.FindByActionId(request.ActionId);
        if (definition is null)
            return Fail(ScriptExitCode.UnauthorizedAction, $"HBX-SCRIPT-0090: ActionId '{request.ActionId}' is not on the closed ScriptAllowlistCatalog.");

        if (request.Target is { Length: > 512 } || (request.Target?.IndexOf('\0') ?? -1) >= 0)
            return Fail(ScriptExitCode.InvalidInput, "HBX-SCRIPT-0010: Target length or NUL byte invalid.");

        var cleanParams = new Dictionary<string, string>(StringComparer.Ordinal);
        if (request.Parameters is not null)
        {
            foreach (var (k, v) in request.Parameters)
            {
                if (!definition.AllowedParameterKeys.Contains(k, StringComparer.Ordinal))
                    return Fail(ScriptExitCode.InvalidInput, $"HBX-SCRIPT-0011: Parameter '{k}' is not allowlisted for '{definition.ActionId}'.");
                if (v is null || v.Length > 2048 || v.IndexOf('\0') >= 0)
                    return Fail(ScriptExitCode.InvalidInput, $"HBX-SCRIPT-0012: Parameter '{k}' value is null, too long, or contains NUL.");
                cleanParams[k] = v;
            }
        }

        if (definition.MutatesSystem && !request.UserConsented)
            return Fail(ScriptExitCode.UnauthorizedAction, $"HBX-SCRIPT-0091: Explicit UserConsented=true is required for mutating script '{definition.ActionId}'.");

        if (!Directory.Exists(_scriptsRoot) || HasReparsePoint(_scriptsRoot))
            return Fail(ScriptExitCode.ScriptIntegrityFailed, "HBX-SCRIPT-0080: Backend scripts directory is missing or is a reparse point.");

        if (!SafeResolveUnderRoot(definition.RelativePath, out var fullScriptPath) || !File.Exists(fullScriptPath))
            return Fail(ScriptExitCode.ScriptIntegrityFailed, $"HBX-SCRIPT-0081: Script path '{definition.RelativePath}' failed canonical root/symlink resolution.");

        if (definition.RequiresElevation && _policy.EnforceProtectedLocationForElevated &&
            (IsUserWritableLocation(fullScriptPath) || HasNonAdminWriteAcl(fullScriptPath) || HasNonAdminWriteAcl(Path.GetDirectoryName(fullScriptPath) ?? _scriptsRoot)))
            return Fail(ScriptExitCode.ScriptIntegrityFailed, $"HBX-SCRIPT-0082: Elevated script '{definition.RelativePath}' resides in an untrusted user-writable or non-admin-writable location.");

        var actualSha = ComputeSha256(fullScriptPath);
        if (_policy.RequireManifestHash)
        {
            if (!File.Exists(_manifestPath))
                return Fail(ScriptExitCode.ScriptIntegrityFailed, "HBX-SCRIPT-0083: script-backend-manifest.json is missing.", sha: actualSha);

            ScriptBackendManifest manifest;
            try { manifest = LoadManifest(); }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
            {
                return Fail(ScriptExitCode.ScriptIntegrityFailed, $"HBX-SCRIPT-0084: Manifest invalid: {ex.Message}", sha: actualSha);
            }

            if (!SafeResolveUnderRoot(manifest.HelperRelativePath, out var helperPath) || !File.Exists(helperPath))
                return Fail(ScriptExitCode.ScriptIntegrityFailed, "HBX-SCRIPT-0085: Helper script _common.ps1 is missing or unsafe.", sha: actualSha);

            if (!string.Equals(ComputeSha256(helperPath), manifest.HelperSha256, StringComparison.OrdinalIgnoreCase))
                return Fail(ScriptExitCode.ScriptIntegrityFailed, "HBX-SCRIPT-0086: Helper script _common.ps1 SHA-256 mismatch detected.", sha: actualSha);

            var entry = manifest.Scripts.FirstOrDefault(s => string.Equals(s.ActionId, definition.ActionId, StringComparison.Ordinal));
            if (entry is null || !string.Equals(entry.Sha256, actualSha, StringComparison.OrdinalIgnoreCase))
                return Fail(ScriptExitCode.ScriptIntegrityFailed, $"HBX-SCRIPT-0087: Script SHA-256 mismatch for '{definition.RelativePath}'.", sha: actualSha);
        }

        var sig = ReleasePackageInspection.VerifyAuthenticode(fullScriptPath);
        var isUnsigned = !sig.Trusted && sig.Detail.Contains("0x800B0100", StringComparison.OrdinalIgnoreCase);
        if (!sig.Trusted && !isUnsigned)
            return Fail(ScriptExitCode.ScriptIntegrityFailed, $"HBX-SCRIPT-0088: Script failed Authenticode integrity check ({sig.Detail}).", sha: actualSha);
        if (_policy.RequireSignedScripts && !sig.Trusted)
            return Fail(ScriptExitCode.ScriptIntegrityFailed, $"HBX-SCRIPT-0089: Production script policy requires valid Authenticode signature ({sig.Detail}).", sha: actualSha);
        if (_policy.RequireSignedScripts && !string.IsNullOrWhiteSpace(_policy.ExpectedPublisher))
        {
            string? signer = null;
            try
            {
                using var cert = X509CertificateLoader.LoadCertificateFromFile(fullScriptPath);
                signer = cert.Subject;
            }
            catch (CryptographicException) { }
            if (string.IsNullOrWhiteSpace(signer) || !signer.Contains(_policy.ExpectedPublisher, StringComparison.OrdinalIgnoreCase))
                return Fail(ScriptExitCode.ScriptIntegrityFailed, $"HBX-SCRIPT-0089: Script signer '{signer ?? "Unknown"}' does not match expected publisher '{_policy.ExpectedPublisher}'.", sha: actualSha);
        }

        var isElevated = _elevationOverrideForTests ?? IsCurrentProcessElevated();
        if (definition.RequiresElevation && !isElevated)
            return Fail(ScriptExitCode.PermissionRequired, $"HBX-SCRIPT-0030: Action '{definition.ActionId}' requires Windows Administrator elevation.", sha: actualSha);

        var tempInputPath = Path.Combine(Path.GetTempPath(), $"hbx-script-in-{txnId}-{Guid.NewGuid():N}.json");
        var psExe = _customPowerShellPath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(psExe)) psExe = "powershell.exe";

        var timeoutSec = Math.Clamp(request.TimeoutSeconds ?? definition.DefaultTimeoutSeconds, 1, 300);
        var inputObj = new
        {
            actionId = definition.ActionId,
            transactionId = txnId,
            target = request.Target ?? "",
            userConsented = request.UserConsented,
            backupToken = request.BackupToken ?? "",
            parameters = cleanParams
        };

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

        Process? proc = null;
        try
        {
            await File.WriteAllTextAsync(tempInputPath, JsonSerializer.Serialize(inputObj), new UTF8Encoding(false), timeoutCts.Token).ConfigureAwait(false);
            var psi = new ProcessStartInfo(psExe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            var winPsModules = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "Modules");
            psi.Environment["PSModulePath"] = winPsModules;
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(fullScriptPath);
            psi.ArgumentList.Add("-InputJsonFile");
            psi.ArgumentList.Add(tempInputPath);

            proc = Process.Start(psi) ?? throw new HbxException("HBX-SCRIPT-START: Failed to launch PowerShell 5.1 host.");
            var stdoutTask = ReadBoundedAsync(proc.StandardOutput, MaxOutputBytes, timeoutCts.Token);
            var stderrTask = ReadBoundedAsync(proc.StandardError, MaxOutputBytes, timeoutCts.Token);

            await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);

            var exitCode = Enum.IsDefined(typeof(ScriptExitCode), proc.ExitCode)
                ? (ScriptExitCode)proc.ExitCode
                : ScriptExitCode.VerificationFailed;

            if (string.IsNullOrWhiteSpace(stdout))
                return Fail(exitCode == ScriptExitCode.Success ? ScriptExitCode.VerificationFailed : exitCode,
                    $"HBX-SCRIPT-0050: Script produced empty stdout (exit {proc.ExitCode}).", stderr: stderr, sha: actualSha);

            JsonDocument? parsed = null;
            try
            {
                var line = ExtractJsonObject(stdout);
                parsed = JsonDocument.Parse(line);
                if (parsed.RootElement.ValueKind != JsonValueKind.Object)
                    return Fail(ScriptExitCode.VerificationFailed, "HBX-SCRIPT-0051: Script JSON output must be an object.", stderr: stderr, sha: actualSha);
            }
            catch (JsonException)
            {
                return Fail(ScriptExitCode.VerificationFailed, "HBX-SCRIPT-0052: Script stdout contained invalid JSON.", stderr: stderr, sha: actualSha);
            }

            using (parsed)
            {
                var rootEl = parsed.RootElement;
                var jsonSuccess = rootEl.TryGetProperty("success", out var succEl) && succEl.ValueKind == JsonValueKind.True;
                var beforeVal = rootEl.TryGetProperty("before", out var bEl) ? bEl.ToString() : "";
                var afterVal = rootEl.TryGetProperty("after", out var aEl) ? aEl.ToString() : "";
                var verifiedVal = rootEl.TryGetProperty("verified", out var vEl) && vEl.ValueKind == JsonValueKind.True;
                var rollbackAvail = rootEl.TryGetProperty("rollbackAvailable", out var rEl) && rEl.ValueKind == JsonValueKind.True;
                var rollbackTok = rootEl.TryGetProperty("rollbackToken", out var rtEl) && rtEl.ValueKind == JsonValueKind.String ? rtEl.GetString() : null;
                var msgVal = rootEl.TryGetProperty("message", out var mEl) && mEl.ValueKind == JsonValueKind.String ? mEl.GetString() ?? "" : "";

                var finalSuccess = exitCode == ScriptExitCode.Success && jsonSuccess;
                var effectiveExit = finalSuccess
                    ? ScriptExitCode.Success
                    : (exitCode != ScriptExitCode.Success ? exitCode : ScriptExitCode.VerificationFailed);

                sw.Stop();
                var finalRes = new ScriptExecutionResult(
                    finalSuccess,
                    effectiveExit,
                    definition.ActionId,
                    txnId,
                    request.Target ?? "",
                    ReportExport.Redact(beforeVal),
                    ReportExport.Redact(afterVal),
                    verifiedVal,
                    rollbackAvail,
                    rollbackTok,
                    evidenceFile,
                    ReportExport.Redact(string.IsNullOrWhiteSpace(msgVal) ? (finalSuccess ? "OK" : $"Script failed with {effectiveExit}") : msgVal),
                    ReportExport.Redact(stderr),
                    actualSha,
                    sw.ElapsedMilliseconds);
                WriteEvidenceSafe(evidenceFile, finalRes);
                return finalRes;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && timeoutCts.IsCancellationRequested)
        {
            TryKillProcess(proc);
            return Fail(ScriptExitCode.Timeout, $"HBX-SCRIPT-0040: Script '{definition.RelativePath}' timed out after {timeoutSec}s.");
        }
        catch (OperationCanceledException)
        {
            TryKillProcess(proc);
            return Fail(ScriptExitCode.Timeout, $"HBX-SCRIPT-0041: Script '{definition.RelativePath}' cancelled by caller.");
        }
        catch (Exception ex)
        {
            TryKillProcess(proc);
            return Fail(ScriptExitCode.VerificationFailed, $"HBX-SCRIPT-0059: Script host exception ({ex.GetType().Name}): {ex.Message}", sha: actualSha);
        }
        finally
        {
            proc?.Dispose();
            try { if (File.Exists(tempInputPath)) File.Delete(tempInputPath); }
            catch (IOException ex) { Trace.TraceWarning($"[HyperBoostX] Temp script input cleanup skipped: {ex.Message}"); }
        }
    }

    private ScriptBackendManifest LoadManifest()
    {
        var json = File.ReadAllText(_manifestPath, Encoding.UTF8);
        return JsonSerializer.Deserialize<ScriptBackendManifest>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("Empty script backend manifest.");
    }

    private bool SafeResolveUnderRoot(string relativePath, out string fullPath)
    {
        fullPath = "";
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath) ||
            relativePath.Contains("..", StringComparison.Ordinal) || relativePath.IndexOfAny(['"', '<', '>', '|']) >= 0)
            return false;
        var rootWithSep = Path.GetFullPath(_scriptsRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(Path.Combine(_scriptsRoot, relativePath));
        if (!candidate.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
            return false;
        if (HasReparsePointInHierarchy(_scriptsRoot, candidate))
            return false;
        fullPath = candidate;
        return true;
    }

    public static bool HasReparsePointInHierarchy(string root, string candidate)
    {
        if (HasReparsePoint(root)) return true;
        var normRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        var cur = Path.GetFullPath(candidate);
        while (cur.Length >= normRoot.Length && cur.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase))
        {
            if ((File.Exists(cur) || Directory.Exists(cur)) && HasReparsePoint(cur))
                return true;
            if (string.Equals(cur, normRoot, StringComparison.OrdinalIgnoreCase))
                break;
            var parent = Path.GetDirectoryName(cur);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, cur, StringComparison.OrdinalIgnoreCase))
                break;
            cur = parent;
        }
        return false;
    }

    public static bool HasNonAdminWriteAcl(string path)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(path) || (!File.Exists(path) && !Directory.Exists(path)))
            return true;
        try
        {
            var acl = Directory.Exists(path)
                ? (FileSystemSecurity)new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access)
                : new FileInfo(path).GetAccessControl(AccessControlSections.Access);
            var trustedWriteSids = new[]
            {
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                new SecurityIdentifier("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464")
            };
            var creatorOwnerSid = new SecurityIdentifier(WellKnownSidType.CreatorOwnerSid, null);
            const FileSystemRights writeMask =
                FileSystemRights.WriteData |
                FileSystemRights.AppendData |
                FileSystemRights.WriteExtendedAttributes |
                FileSystemRights.DeleteSubdirectoriesAndFiles |
                FileSystemRights.WriteAttributes |
                FileSystemRights.Delete |
                FileSystemRights.ChangePermissions |
                FileSystemRights.TakeOwnership;
            const uint genericWriteOrAll = 0x10000000u | 0x40000000u;
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType != AccessControlType.Allow) continue;
                var grantsWrite = (rule.FileSystemRights & writeMask) != 0 || (((uint)rule.FileSystemRights) & genericWriteOrAll) != 0;
                if (!grantsWrite) continue;
                if (rule.IdentityReference is SecurityIdentifier sid)
                {
                    if (sid.Equals(creatorOwnerSid) && (rule.PropagationFlags & PropagationFlags.InheritOnly) != 0)
                        continue;
                    if (!trustedWriteSids.Any(tw => tw.Equals(sid)))
                        return true;
                }
                else
                {
                    return true;
                }
            }
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PrivilegeNotHeldException)
        {
            return true;
        }
    }

    private static bool HasReparsePoint(string path)
    {
        try
        {
            var attrs = File.GetAttributes(path);
            return (attrs & FileAttributes.ReparsePoint) != 0;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return true; }
    }

    public static bool IsUserWritableLocation(string fullPath)
    {
        var norm = Path.GetFullPath(fullPath);
        string[] blockedRoots =
        [
            Path.GetTempPath(),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        ];
        return blockedRoots
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Any(r => norm.StartsWith(Path.GetFullPath(r).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    public static string ComputeSha256(string filePath)
    {
        using var fs = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, int maxBytes, CancellationToken token)
    {
        var sb = new StringBuilder();
        var buf = new char[4096];
        var total = 0;
        while (true)
        {
            var n = await reader.ReadAsync(buf.AsMemory(0, buf.Length), token).ConfigureAwait(false);
            if (n <= 0) break;
            if (total < maxBytes)
            {
                var keep = Math.Min(n, maxBytes - total);
                sb.Append(buf, 0, keep);
                total += keep;
            }
        }
        return sb.ToString();
    }

    private static string ExtractJsonObject(string stdout)
    {
        var start = stdout.IndexOf('{');
        var end = stdout.LastIndexOf('}');
        if (start < 0 || end <= start) return stdout.Trim();
        return stdout[start..(end + 1)];
    }

    private static void TryKillProcess(Process? proc)
    {
        if (proc is null) return;
        try
        {
            if (!proc.HasExited)
            {
                proc.Kill(true);
                proc.WaitForExit(2000);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            Trace.TraceWarning($"[HyperBoostX] Process cleanup note: {ex.Message}");
        }
    }

    private string ResolveEvidenceDirectory(string? overrideDir)
    {
        var root = string.IsNullOrWhiteSpace(overrideDir)
            ? Path.Combine(_defaultEvidenceRoot, "evidence", "transactions")
            : overrideDir;
        Directory.CreateDirectory(root);
        return root;
    }

    private void WriteEvidenceSafe(string path, ScriptExecutionResult res)
    {
        try
        {
            var json = JsonSerializer.Serialize(new
            {
                res.Success,
                exitCode = (int)res.ExitCode,
                exitName = res.ExitCode.ToString(),
                res.ActionId,
                res.TransactionId,
                target = ReportExport.Redact(res.Target),
                res.Before,
                res.After,
                res.Verified,
                rollbackAvailable = res.RollbackAvailable,
                res.EvidencePath,
                res.Message,
                res.ScriptSha256,
                res.DurationMs,
                recordedUtc = DateTimeOffset.UtcNow
            }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json, new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"[HyperBoostX] Could not persist script transaction evidence: {ex.Message}");
        }
    }

    private static string SanitizeFileName(string name) =>
        new(name.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());

    private static string ResolveDefaultScriptsRoot(string? custom, string baseDir)
    {
        if (!string.IsNullOrWhiteSpace(custom)) return Path.GetFullPath(custom);
        var packaged = Path.Combine(baseDir, "scripts", "backend");
        if (Directory.Exists(packaged)) return packaged;
        var cur = new DirectoryInfo(baseDir);
        while (cur is not null)
        {
            var candidate = Path.Combine(cur.FullName, "scripts", "backend");
            if (Directory.Exists(candidate)) return candidate;
            cur = cur.Parent;
        }
        return packaged;
    }

    private static string ResolveDefaultManifestPath(string? custom, string baseDir, string scriptsRoot)
    {
        if (!string.IsNullOrWhiteSpace(custom)) return Path.GetFullPath(custom);
        var nextToPackaged = Path.Combine(baseDir, "docs", "registry", "script-backend-manifest.json");
        if (File.Exists(nextToPackaged)) return nextToPackaged;
        var cur = new DirectoryInfo(scriptsRoot);
        while (cur is not null)
        {
            var candidate = Path.Combine(cur.FullName, "docs", "registry", "script-backend-manifest.json");
            if (File.Exists(candidate)) return candidate;
            cur = cur.Parent;
        }
        return nextToPackaged;
    }
}
