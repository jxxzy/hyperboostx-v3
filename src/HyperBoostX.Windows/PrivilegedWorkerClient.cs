using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text.Json;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record WorkerTrustPolicy(
    bool RequireProtectedDirectory,
    bool RequireValidAuthenticode,
    string? ExpectedPublisher = null,
    string? ExpectedSha256 = null,
    Version? ExpectedVersion = null)
{
    public static WorkerTrustPolicy ForElevation(Version? expectedVersion = null, string? expectedSha256 = null, string? expectedPublisher = null) =>
        new(
            RequireProtectedDirectory: true,
            RequireValidAuthenticode: true,
            ExpectedPublisher: expectedPublisher,
            ExpectedSha256: expectedSha256,
            ExpectedVersion: expectedVersion ?? typeof(PrivilegedWorkerClient).Assembly.GetName().Version);

    public static WorkerTrustPolicy SameElevation(Version? expectedVersion = null, string? expectedSha256 = null) =>
        new(
            RequireProtectedDirectory: false,
            RequireValidAuthenticode: false,
            ExpectedPublisher: null,
            ExpectedSha256: expectedSha256,
            ExpectedVersion: expectedVersion);
}

public sealed record WorkerTrustValidationResult(
    bool Trusted,
    string Code,
    string Message,
    string Sha256,
    string SignatureStatus,
    string? Publisher,
    bool ProtectedLocation,
    string? FileVersion);

public sealed class PrivilegedWorkerClient : IAsyncDisposable
{
    private readonly Process _process;
    private readonly NamedPipeClientStream _pipe;
    private readonly byte[] _sessionKey;
    private readonly int _sessionId;
    private readonly string _userSid;
    private readonly SemaphoreSlim _requestLock = new(1, 1);
    private bool _disposed;

    private PrivilegedWorkerClient(Process process, NamedPipeClientStream pipe, byte[] sessionKey, int sessionId, string userSid)
    {
        _process = process; _pipe = pipe; _sessionKey = sessionKey; _sessionId = sessionId; _userSid = userSid;
    }

    public int ProcessId => _process.Id;
    public bool HasExited => _process.HasExited;

    /// <summary>
    /// Validates worker binary integrity, non-reparse path, protected non-user-writable directory ACL,
    /// version parity, companion manifest hash (if present), and Windows Authenticode trust before launch.
    /// </summary>
    public static WorkerTrustValidationResult ValidateWorkerBinary(string workerPath, WorkerTrustPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (string.IsNullOrWhiteSpace(workerPath))
            return new(false, "HBX-WORKER-PATH", "Worker executable path is missing.", "", "NotChecked", null, false, null);

        string fullPath;
        try { fullPath = Path.GetFullPath(workerPath); }
        catch { return new(false, "HBX-WORKER-PATH", "Worker executable path is invalid.", "", "NotChecked", null, false, null); }

        if (!File.Exists(fullPath) || !string.Equals(Path.GetFileName(fullPath), "HyperBoostX.Worker.exe", StringComparison.OrdinalIgnoreCase))
            return new(false, "HBX-WORKER-PATH", "The packaged worker executable is missing or invalid.", "", "NotChecked", null, false, null);

        var fileAttrs = File.GetAttributes(fullPath);
        var dirPath = Path.GetDirectoryName(fullPath) ?? "";
        if ((fileAttrs & FileAttributes.ReparsePoint) != 0 ||
            (!string.IsNullOrEmpty(dirPath) && Directory.Exists(dirPath) && (File.GetAttributes(dirPath) & FileAttributes.ReparsePoint) != 0))
            return new(false, "HBX-WORKER-REPARSE", "Worker binary or parent folder is a reparse point / symlink and cannot be elevated.", "", "NotChecked", null, false, null);

        string sha256;
        try { sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fullPath))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, "HBX-WORKER-IO", $"Unable to hash worker binary: {ex.GetType().Name}.", "", "NotChecked", null, false, null);
        }

        // Check expected hash or companion worker-manifest.json if present beside worker
        var expectedHash = policy.ExpectedSha256 ?? TryReadManifestWorkerHash(dirPath);
        if (!string.IsNullOrWhiteSpace(expectedHash) && !string.Equals(sha256, expectedHash.Trim(), StringComparison.OrdinalIgnoreCase))
            return new(false, "HBX-WORKER-HASH-MISMATCH", "Worker binary SHA-256 does not match the expected manifest hash.", sha256, "NotChecked", null, false, null);

        var fvi = FileVersionInfo.GetVersionInfo(fullPath);
        var fileVersion = fvi.FileVersion;
        if (policy.ExpectedVersion is not null)
        {
            var parsed = Version.TryParse(fileVersion?.Split(' ').FirstOrDefault(), out var v) ? v : null;
            if (parsed is null || parsed.Major != policy.ExpectedVersion.Major || parsed.Minor != policy.ExpectedVersion.Minor || parsed.Build != policy.ExpectedVersion.Build)
                return new(false, "HBX-WORKER-VERSION-MISMATCH", $"Worker version '{fileVersion ?? "missing"}' does not match main application version '{policy.ExpectedVersion}'.", sha256, "NotChecked", null, false, fileVersion);
        }

        var isProtectedLoc = IsProtectedNonUserWritableDirectory(dirPath);
        if (policy.RequireProtectedDirectory && !isProtectedLoc)
            return new(false, "HBX-WORKER-UNSAFE-LOCATION", "Elevation refused: worker binary resides in a user-writable directory (such as %LOCALAPPDATA% or %TEMP%). Install HyperBoostX into a protected Program Files directory before elevating.", sha256, "NotChecked", null, false, fileVersion);

        string sigStatus = "NotChecked";
        string? publisher = null;
        if (policy.RequireValidAuthenticode)
        {
            if (!OperatingSystem.IsWindows())
                return new(false, "HBX-WORKER-OS", "Authenticode verification requires Windows.", sha256, "Unsupported", null, isProtectedLoc, fileVersion);

            var (trusted, detail) = ReleasePackageInspection.VerifyAuthenticode(fullPath);
            sigStatus = trusted ? "Valid" : detail;
            try
            {
                using var cert = X509CertificateLoader.LoadCertificateFromFile(fullPath);
                publisher = cert.Subject;
            }
            catch (CryptographicException) { }

            if (!trusted)
                return new(false, "HBX-WORKER-UNTRUSTED-SIGNATURE", $"Elevation refused: worker binary failed Windows Authenticode verification ({detail}).", sha256, sigStatus, publisher, isProtectedLoc, fileVersion);

            if (!string.IsNullOrWhiteSpace(policy.ExpectedPublisher) &&
                (string.IsNullOrWhiteSpace(publisher) || !publisher.Contains(policy.ExpectedPublisher, StringComparison.OrdinalIgnoreCase)))
                return new(false, "HBX-WORKER-PUBLISHER-MISMATCH", $"Elevation refused: worker signer '{publisher ?? "Unknown"}' does not match expected publisher '{policy.ExpectedPublisher}'.", sha256, sigStatus, publisher, isProtectedLoc, fileVersion);
        }

        return new(true, "HBX-WORKER-TRUSTED", "Worker binary passed integrity, location, version, and trust verification.", sha256, sigStatus, publisher, isProtectedLoc, fileVersion);
    }

    public static bool IsProtectedNonUserWritableDirectory(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath)) return false;
        var full = Path.GetFullPath(directoryPath).TrimEnd('\\') + "\\";

        // Explicitly reject user-writable roots
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var tempPath = Path.GetTempPath();
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var unsafeRoot in new[] { localAppData, roamingAppData, tempPath, userProfile })
        {
            if (!string.IsNullOrWhiteSpace(unsafeRoot))
            {
                var norm = Path.GetFullPath(unsafeRoot).TrimEnd('\\') + "\\";
                if (full.StartsWith(norm, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
        }

        // Must sit inside Program Files / Program Files (x86) or System32
        var pf64 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var underProtectedRoot = new[] { pf64, pf86 }
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => Path.GetFullPath(r).TrimEnd('\\') + "\\")
            .Any(r => full.StartsWith(r, StringComparison.OrdinalIgnoreCase));
        if (!underProtectedRoot) return false;

        // Verify NTFS DACL does not grant write/modify/full-control to non-admin principals
        try
        {
            var acl = new DirectoryInfo(directoryPath).GetAccessControl(AccessControlSections.Access);
            var lowPrivSids = new[]
            {
                new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                new SecurityIdentifier(WellKnownSidType.WorldSid, null)
            };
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
                if (rule.IdentityReference is SecurityIdentifier sid && lowPrivSids.Any(lp => lp.Equals(sid)))
                {
                    if ((rule.FileSystemRights & writeMask) != 0 || (((uint)rule.FileSystemRights) & genericWriteOrAll) != 0)
                        return false;
                }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string? LastManifestReadError { get; private set; }
    public string? LastShutdownDiagnostic { get; private set; }
    public bool CleanShutdownVerified { get; private set; }

    private static string? TryReadManifestWorkerHash(string workerDir)
    {
        LastManifestReadError = null;
        try
        {
            var candidates = new[]
            {
                Path.Combine(workerDir, "worker-manifest.json"),
                Path.Combine(workerDir, "docs", "worker-manifest.json")
            };
            foreach (var manifest in candidates)
            {
                if (!File.Exists(manifest)) continue;
                using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                if (doc.RootElement.TryGetProperty("workerSha256", out var el) && el.ValueKind == JsonValueKind.String)
                    return el.GetString();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            LastManifestReadError = ReportExport.Redact($"HBX-WORKER-MANIFEST-READ: {ex.GetType().Name}: {ex.Message}");
            Trace.TraceWarning($"[HyperBoostX] {LastManifestReadError}");
        }
        return null;
    }

    public static Task<PrivilegedWorkerClient> StartAsync(string workerPath, bool requestElevation, CancellationToken token) =>
        StartAsync(workerPath, requestElevation, requestElevation ? WorkerTrustPolicy.ForElevation() : WorkerTrustPolicy.SameElevation(), token);

    public static async Task<PrivilegedWorkerClient> StartAsync(string workerPath, bool requestElevation, WorkerTrustPolicy policy, CancellationToken token)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("HyperBoostX Worker requires Windows.");
        var validation = ValidateWorkerBinary(workerPath, policy);
        if (!validation.Trusted)
            throw new HbxException($"{validation.Code}: {validation.Message}");

        var fullPath = Path.GetFullPath(workerPath);
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value ?? throw new HbxException("HBX-WORKER-IDENTITY: Current Windows SID is unavailable.");
        using var current = Process.GetCurrentProcess();
        var sessionId = current.SessionId;
        var pipeName = $"HyperBoostX.Worker.{Guid.NewGuid():N}";
        var start = new ProcessStartInfo(fullPath) { UseShellExecute = requestElevation, WindowStyle = ProcessWindowStyle.Hidden };
        if (requestElevation) start.Verb = "runas"; else start.CreateNoWindow = true;
        start.ArgumentList.Add("--pipe"); start.ArgumentList.Add(pipeName);
        start.ArgumentList.Add("--client-pid"); start.ArgumentList.Add(Environment.ProcessId.ToString());
        start.ArgumentList.Add("--client-session"); start.ArgumentList.Add(sessionId.ToString());
        start.ArgumentList.Add("--client-sid"); start.ArgumentList.Add(sid);

        Process process;
        try { process = Process.Start(start) ?? throw new HbxException("HBX-WORKER-START: Worker process did not start."); }
        catch (Win32Exception exception) when (exception.NativeErrorCode == 1223)
        {
            throw new HbxException("HBX-WORKER-UAC-CANCELLED: Administrator consent was cancelled.");
        }

        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Impersonation);
        byte[]? sessionKey = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var connect = pipe.ConnectAsync(timeout.Token);
            var exited = process.WaitForExitAsync(timeout.Token);
            var first = await Task.WhenAny(connect, exited);
            if (first == exited)
            {
                await exited;
                throw new HbxException($"HBX-WORKER-EXIT: Worker exited before IPC connection with code {process.ExitCode}.");
            }
            await connect;
            sessionKey = await PrivilegedBootstrap.EstablishClientAsync(pipe, (uint)process.Id, (uint)process.SessionId, pipeName, timeout.Token);
            return new(process, pipe, sessionKey, sessionId, sid);
        }
        catch (Exception startEx)
        {
            if (sessionKey is not null) CryptographicOperations.ZeroMemory(sessionKey);
            pipe.Dispose();
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(true);
                    process.WaitForExit(2000);
                }
                catch (Exception killEx) when (killEx is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    Trace.TraceWarning($"[HyperBoostX] Worker process cleanup after handshake failure ({ReportExport.Redact(startEx.Message)}) reported: {killEx.GetType().Name}: {ReportExport.Redact(killEx.Message)}");
                }
            }
            process.Dispose();
            throw;
        }
    }

    public async Task<PrivilegedResponseEnvelope> SendAsync(string actionId, string target, string body, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (string.IsNullOrWhiteSpace(actionId)) throw new ArgumentException("Action ID is required.", nameof(actionId));
        await _requestLock.WaitAsync(token);
        try
        {
            if (_process.HasExited) throw new HbxException($"HBX-WORKER-EXIT: Worker exited with code {_process.ExitCode}.");
            var request = new PrivilegedRequestEnvelope(PrivilegedRequestValidator.ProtocolVersion, Guid.NewGuid().ToString("D"), actionId, target, body, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), DateTimeOffset.UtcNow.ToUnixTimeSeconds(), _sessionId, _userSid, "");
            request = request with { AuthenticationTag = PrivilegedRequestValidator.Sign(request, _sessionKey) };
            await PrivilegedFrameCodec.WriteAsync(_pipe, request, token);
            var response = await PrivilegedFrameCodec.ReadResponseAsync(_pipe, token);
            var validation = PrivilegedResponseAuthenticator.Validate(response, request.RequestId, request.Nonce, _sessionKey);
            if (!validation.Accepted) throw new HbxException($"{validation.Code}: {validation.Message}");
            return response;
        }
        finally { _requestLock.Release(); }
    }

    public Task<PrivilegedResponseEnvelope> PreviewActionAsync(string actionId, string target, CancellationToken token) =>
        SendAsync("action.preview", "", JsonSerializer.Serialize(new WorkerPreviewRequest(actionId, target)), token);
    public Task<PrivilegedResponseEnvelope> ApplyActionAsync(string previewToken, bool approved, string? session, CancellationToken token) =>
        SendAsync("action.apply", "", JsonSerializer.Serialize(new WorkerApplyRequest(previewToken, approved, session)), token);
    public Task<PrivilegedResponseEnvelope> VerifyActionAsync(string changeId, bool approved, CancellationToken token) =>
        SendAsync("action.verify", "", JsonSerializer.Serialize(new WorkerChangeRequest(changeId, approved)), token);
    public Task<PrivilegedResponseEnvelope> RollbackActionAsync(string changeId, bool approved, CancellationToken token) =>
        SendAsync("action.rollback", "", JsonSerializer.Serialize(new WorkerChangeRequest(changeId, approved)), token);

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        var issues = new List<string>();
        try
        {
            if (_pipe.IsConnected && !_process.HasExited)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                try
                {
                    await SendAsync("worker.shutdown", "", "{}", timeout.Token).ConfigureAwait(false);
                    await _process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException or InvalidOperationException or HbxException)
                {
                    issues.Add($"Graceful shutdown notice: {ex.GetType().Name}: {ReportExport.Redact(ex.Message)}");
                    Trace.TraceWarning($"[HyperBoostX] Privileged worker graceful shutdown did not complete cleanly: {issues[^1]}");
                }
            }
            if (!_process.HasExited)
            {
                try
                {
                    _process.Kill(true);
                    _process.WaitForExit(2000);
                }
                catch (Exception killEx) when (killEx is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    issues.Add($"Forced termination failed: {killEx.GetType().Name}: {ReportExport.Redact(killEx.Message)}");
                    Trace.TraceError($"[HyperBoostX] {issues[^1]}");
                }
            }
            try
            {
                CleanShutdownVerified = _process.HasExited;
                if (!CleanShutdownVerified)
                    issues.Add($"Worker PID {ProcessId} did not exit within timeout.");
            }
            catch (InvalidOperationException ex)
            {
                issues.Add($"Exit status check unavailable: {ex.Message}");
            }
            LastShutdownDiagnostic = issues.Count == 0 ? null : string.Join(" | ", issues);
        }
        finally
        {
            _disposed = true;
            CryptographicOperations.ZeroMemory(_sessionKey);
            _pipe.Dispose();
            _process.Dispose();
            _requestLock.Dispose();
        }
    }
}
