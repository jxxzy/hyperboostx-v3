using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public static class PresentMonCapture
{
    public const string HistoryDocumentKey = "frame-capture-history";
    public const string ActiveSessionDocumentKey = "frame-capture-active";

    public sealed record CaptureProcess(int Pid, long StartTimeUtcTicks, string Name, string Path)
    {
        public override string ToString() => $"{Name} (PID {Pid})";
    }

    public sealed record PresentMonTrustProvenance(
        string AbsolutePath,
        string Version,
        string Publisher,
        string Sha256,
        string SignatureStatus,
        bool Trusted,
        string Reason);

    public sealed record FrameCaptureSessionRecord(
        string SessionId,
        string TargetProcess,
        int TargetPid,
        DateTimeOffset StartedAt,
        DateTimeOffset? EndedAt,
        string Status,
        string CsvPath,
        string Summary,
        string? ExecutablePath = null,
        string? ExecutableVersion = null,
        string? ExecutablePublisher = null,
        string? ExecutableSha256 = null,
        string? SignatureStatus = null)
    {
        public override string ToString() => $"{StartedAt.ToLocalTime():g} · {TargetProcess} (PID {TargetPid}) · {Status} · {Summary}";
    }

    public static IReadOnlyList<FrameCaptureSessionRecord> ReadHistory(DocumentStore documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        return documents.Read(HistoryDocumentKey, new List<FrameCaptureSessionRecord>())
            .OrderByDescending(r => r.StartedAt)
            .ToArray();
    }

    private sealed record ActiveCaptureState(FrameCaptureSessionRecord? Active);

    public static void RecordActiveSession(DocumentStore documents, FrameCaptureSessionRecord active)
    {
        ArgumentNullException.ThrowIfNull(documents);
        documents.Update(ActiveSessionDocumentKey, new ActiveCaptureState(null), _ => new ActiveCaptureState(active));
    }

    public static void CompleteSession(DocumentStore documents, FrameCaptureSessionRecord completed)
    {
        ArgumentNullException.ThrowIfNull(documents);
        documents.Update(ActiveSessionDocumentKey, new ActiveCaptureState(null), _ => new ActiveCaptureState(null));
        documents.Update(HistoryDocumentKey, new List<FrameCaptureSessionRecord>(), items =>
            items.Where(x => !string.Equals(x.SessionId, completed.SessionId, StringComparison.Ordinal))
                .Append(completed)
                .TakeLast(50)
                .ToList());
    }

    public static FrameCaptureSessionRecord? RecoverInterruptedSession(DocumentStore documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        var state = documents.Read(ActiveSessionDocumentKey, new ActiveCaptureState(null));
        if (state.Active is null) return null;
        var recovered = state.Active with
        {
            EndedAt = DateTimeOffset.UtcNow,
            Status = "Interrupted",
            Summary = "Application restarted while capture session was active; partial CSV (if any) was not assumed complete."
        };
        CompleteSession(documents, recovered);
        return recovered;
    }

    /// <summary>
    /// Verifies PresentMon executable against ExternalToolRegistry trust policy:
    /// local non-reparse path, SHA-256, Windows Authenticode WinVerifyTrust, and expected Intel/Microsoft publisher.
    /// Arbitrary PATH executables are never trusted or launched.
    /// </summary>
    public static PresentMonTrustProvenance InspectExecutableTrust(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            return new("", "Unavailable", "Unknown", "", "NotFound", false, "PresentMon executable path is empty.");

        var full = SafePaths.Local(executablePath);
        if (!File.Exists(full))
            return new(full, "Unavailable", "Unknown", "", "NotFound", false, "PresentMon executable does not exist.");

        if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
            return new(full, "Unknown", "Unknown", "", "ReparsePoint", false, "PresentMon executable is a reparse point / symlink.");

        var fvi = FileVersionInfo.GetVersionInfo(full);
        var version = string.IsNullOrWhiteSpace(fvi.FileVersion) ? "Unknown" : fvi.FileVersion;
        var sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(full)));

        if (!OperatingSystem.IsWindows())
            return new(full, version, "Unknown", sha256, "Unsupported", false, "Authenticode verification requires Windows.");

        var (sigOk, sigDetail) = ReleasePackageInspection.VerifyAuthenticode(full);
        var publisher = "Unknown";
        try
        {
            using var cert = X509CertificateLoader.LoadCertificateFromFile(full);
            publisher = cert.Subject;
        }
        catch (CryptographicException) { }

        if (!sigOk)
            return new(full, version, publisher, sha256, $"Untrusted ({sigDetail})", false, $"PresentMon failed Windows Authenticode verification ({sigDetail}).");

        var def = ExternalToolRegistry.For("presentmon");
        var expectedPublishers = def.ExpectedPublishers;
        var publisherMatched = expectedPublishers.Any(ep => publisher.Contains(ep, StringComparison.OrdinalIgnoreCase));
        if (!publisherMatched)
            return new(full, version, publisher, sha256, "PublisherMismatch", false, $"Signer '{publisher}' does not match allowlisted PresentMon publisher(s): {string.Join(", ", expectedPublishers)}.");

        return new(full, version, publisher, sha256, "Valid", true, "Trusted signed PresentMon binary verified against ExternalToolRegistry policy.");
    }

    public sealed class CaptureSession : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly PresentMonTrustProvenance _provenance;
        public string SessionId { get; }
        public string CsvPath { get; }
        public DateTimeOffset StartedAt { get; }
        public int ProcessId { get; }
        public long TargetStartTimeUtcTicks { get; }
        public string TargetName { get; }
        public PresentMonTrustProvenance Provenance => _provenance;

        private CaptureSession(Process process, PresentMonTrustProvenance provenance, string sessionId, string csvPath, DateTimeOffset startedAt, int processId, long targetStartTimeUtcTicks, string targetName)
        {
            _process = process;
            _provenance = provenance;
            SessionId = sessionId;
            CsvPath = csvPath;
            StartedAt = startedAt;
            ProcessId = processId;
            TargetStartTimeUtcTicks = targetStartTimeUtcTicks;
            TargetName = targetName;
        }

        public static Task<CaptureSession> StartAsync(CaptureProcess target, string evidenceRoot, CancellationToken token) =>
            StartAsync(target, evidenceRoot, null, userConsented: true, requireTrustedSignature: true, token);

        public static Task<CaptureSession> StartAsync(CaptureProcess target, string evidenceRoot, string? executableOverride, CancellationToken token) =>
            StartAsync(target, evidenceRoot, executableOverride, userConsented: true, requireTrustedSignature: true, token);

        public static Task<CaptureSession> StartAsync(
            CaptureProcess target,
            string evidenceRoot,
            string? executableOverride,
            bool userConsented,
            bool requireTrustedSignature,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!userConsented)
                throw new HbxException("HBX-PRESENTMON-CONSENT: Explicit user consent is required before launching PresentMon.");

            var executable = string.IsNullOrWhiteSpace(executableOverride)
                ? LocateExecutable()
                : (File.Exists(executableOverride) ? SafePaths.Local(executableOverride) : null);
            if (executable is null)
                throw new HbxException("HBX-PRESENTMON-0001: Trusted PresentMon executable was not found in allowlisted installation directories.");

            var provenance = InspectExecutableTrust(executable);
            if (requireTrustedSignature && !provenance.Trusted)
                throw new HbxException($"HBX-PRESENTMON-UNTRUSTED: PresentMon executable refused ({provenance.SignatureStatus}): {provenance.Reason}");

            Process process;
            try { process = Process.GetProcessById(target.Pid); }
            catch (ArgumentException) { throw new HbxException("HBX-PRESENTMON-0002: Target process exited before capture started."); }

            using (process)
            {
                if (process.HasExited)
                    throw new HbxException("HBX-PRESENTMON-0002: Target process exited before capture started.");
                long actualStart;
                try { actualStart = process.StartTime.ToUniversalTime().Ticks; }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    throw new HbxException("HBX-PRESENTMON-0002: Target process identity could not be verified.");
                }
                if (actualStart != target.StartTimeUtcTicks)
                    throw new HbxException("HBX-PRESENTMON-0002: Process identity changed (PID reuse detected); capture was refused.");
            }

            var root = SafePaths.Under(evidenceRoot, "FrameCaptures");
            Directory.CreateDirectory(root);
            var sessionId = $"hbx-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";
            var csv = SafePaths.Under(root, sessionId + ".csv");
            var psi = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            psi.ArgumentList.Add("--process_id"); psi.ArgumentList.Add(target.Pid.ToString());
            psi.ArgumentList.Add("--output_file"); psi.ArgumentList.Add(csv);
            psi.ArgumentList.Add("--session_name"); psi.ArgumentList.Add(sessionId);
            var captureProcess = Process.Start(psi) ?? throw new HbxException("HBX-PRESENTMON-0003: PresentMon did not start.");
            return Task.FromResult(new CaptureSession(captureProcess, provenance, sessionId, csv, DateTimeOffset.UtcNow, target.Pid, target.StartTimeUtcTicks, target.Name));
        }

        public bool IsTargetStillSameProcess()
        {
            try
            {
                using var process = Process.GetProcessById(ProcessId);
                return !process.HasExited && process.StartTime.ToUniversalTime().Ticks == TargetStartTimeUtcTicks;
            }
            catch { return false; }
        }

        public Task<DiagnosticReport> StopAsync(CancellationToken token) =>
            StopAsync(token, TimeSpan.FromSeconds(8));

        public async Task<DiagnosticReport> StopAsync(CancellationToken token, TimeSpan? stopTimeout)
        {
            var timeout = stopTimeout ?? TimeSpan.FromSeconds(8);
            var targetStillAlive = IsTargetStillSameProcess();
            var timedOut = false;

            if (!_process.HasExited)
            {
                try
                {
                    var stopInfo = new ProcessStartInfo(_provenance.AbsolutePath) { UseShellExecute = false, CreateNoWindow = true };
                    stopInfo.ArgumentList.Add("--session_name"); stopInfo.ArgumentList.Add(SessionId); stopInfo.ArgumentList.Add("--terminate_existing_session");
                    using var terminator = Process.Start(stopInfo);
                    if (terminator is not null)
                    {
                        using var termCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                        termCts.CancelAfter(timeout);
                        try { await terminator.WaitForExitAsync(termCts.Token).ConfigureAwait(false); }
                        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                    }
                }
                catch { }

                using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                waitCts.CancelAfter(timeout);
                try
                {
                    await _process.WaitForExitAsync(waitCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    try { if (!_process.HasExited) _process.Kill(true); } catch { }
                    throw;
                }
                catch (OperationCanceledException)
                {
                    timedOut = true;
                    try { if (!_process.HasExited) _process.Kill(true); } catch { }
                }
            }

            var targetNote = targetStillAlive
                ? $"Target {TargetName} (PID {ProcessId}) remained active at stop."
                : $"Target {TargetName} (PID {ProcessId}) exited or changed identity during capture.";
            var execProv = $"Path: {_provenance.AbsolutePath} · Version: {_provenance.Version} · Publisher: {_provenance.Publisher} · SHA-256: {_provenance.Sha256} · Signature: {_provenance.SignatureStatus}";

            if (!File.Exists(CsvPath))
            {
                return new("FPS & Frame Time", DateTimeOffset.UtcNow,
                [
                    new("Capture provenance", $"Session {SessionId} · PID {ProcessId} · started {StartedAt:O}", _provenance.AbsolutePath, "Measured", "Available"),
                    new("Executable provenance", execProv, "ExternalToolRegistry trust policy", "Direct", "Available"),
                    new("Target lifecycle", targetNote, "Process identity check", "Direct", "Available"),
                    new("Capture status", timedOut ? "Timed out waiting for capture process; no CSV output was produced." : "Failed: PresentMon did not produce a CSV output.", CsvPath, "Unavailable", "Unavailable")
                ], []);
            }

            string rawCsv;
            try { rawCsv = File.ReadAllText(CsvPath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new("FPS & Frame Time", DateTimeOffset.UtcNow,
                [
                    new("Capture status", $"Failed to read capture CSV: {ex.GetType().Name}", CsvPath, "Unavailable", "Unavailable")
                ], []);
            }

            try
            {
                var report = FrameTimeAnalysis.AnalyzeCsv(rawCsv, Path.GetFileName(CsvPath));
                var facts = report.Facts.ToList();
                facts.Insert(0, new("Capture provenance", $"Live PresentMon session {SessionId} · PID {ProcessId} · started {StartedAt:O}", _provenance.AbsolutePath, "Measured", "Available"));
                facts.Insert(1, new("Executable provenance", execProv, "ExternalToolRegistry trust policy", "Direct", "Available"));
                facts.Insert(2, new("Target lifecycle", targetNote, "Process identity check", "Direct", "Available"));
                if (timedOut)
                    facts.Insert(3, new("Stop timeout", $"Capture process exceeded {timeout.TotalSeconds:F1}s stop timeout and was terminated.", _provenance.AbsolutePath, "Direct", "Limited"));
                return report with { Center = "FPS & Frame Time", Facts = facts };
            }
            catch (HbxException ex)
            {
                return new("FPS & Frame Time", DateTimeOffset.UtcNow,
                [
                    new("Capture provenance", $"Session {SessionId} · PID {ProcessId} · started {StartedAt:O}", _provenance.AbsolutePath, "Measured", "Available"),
                    new("Executable provenance", execProv, "ExternalToolRegistry trust policy", "Direct", "Available"),
                    new("Target lifecycle", targetNote, "Process identity check", "Direct", "Available"),
                    new("Capture status", $"Invalid or empty capture output: {ex.Message}", CsvPath, "Unavailable", "Unavailable")
                ], []);
            }
        }

        public async ValueTask DisposeAsync()
        {
            try { if (!_process.HasExited) _process.Kill(true); } catch { }
            _process.Dispose();
            await ValueTask.CompletedTask;
        }
    }

    public static IReadOnlyList<CaptureProcess> ListCaptureProcesses(int currentProcessId)
    {
        var list = new List<CaptureProcess>();
        foreach (var process in Process.GetProcesses().Where(process => process.Id != currentProcessId))
        {
            try
            {
                if (process.HasExited) continue;
                var path = process.MainModule?.FileName ?? "Unavailable";
                list.Add(new(process.Id, process.StartTime.ToUniversalTime().Ticks, process.ProcessName, path));
            }
            catch { }
            finally { process.Dispose(); }
        }
        return list.OrderBy(process => process.Name, StringComparer.OrdinalIgnoreCase).Take(300).ToArray();
    }

    /// <summary>
    /// Searches ONLY allowlisted installation directories (Program Files, Program Files (x86), Intel PresentMon).
    /// Arbitrary PATH entries and current working directories are deliberately excluded to prevent PATH hijacking.
    /// </summary>
    public static string? LocateExecutable()
    {
        var pf64 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var def = ExternalToolRegistry.For("presentmon");
        var exeNames = def.ExecutableNames;
        var candidates = new List<string>();
        foreach (var root in new[] { pf64, pf86 }.Where(r => !string.IsNullOrWhiteSpace(r)))
        {
            foreach (var sub in new[] { "", "Intel\\PresentMon", "PresentMon", "Intel\\PresentMonSharedService" })
            {
                var dir = string.IsNullOrEmpty(sub) ? root : Path.Combine(root, sub);
                if (!Directory.Exists(dir)) continue;
                foreach (var name in exeNames)
                    candidates.Add(Path.Combine(dir, name));
            }
        }
        return candidates
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(File.Exists);
    }

    public static DiagnosticReport Inspect()
    {
        var executable = LocateExecutable();
        if (executable is null)
        {
            return new DiagnosticReport("FPS & Frame Time", DateTimeOffset.UtcNow,
            [
                new("Live capture provider", "Missing: No allowlisted PresentMon executable found under Program Files (arbitrary PATH binaries are never executed).", "ExternalToolRegistry trust policy", "Unavailable", "Unavailable"),
                new("Native standalone capture", "HyperBoostX FrameLab (DXGI ETW when elevated / DWM dwmapi.dll non-elevated) and CSV import operate without PresentMon.exe.", "FrameTimingProvider", "Direct", "Available")
            ], []);
        }

        var trust = InspectExecutableTrust(executable);
        if (!trust.Trusted)
        {
            return new DiagnosticReport("FPS & Frame Time", DateTimeOffset.UtcNow,
            [
                new("Live capture provider", $"Untrusted: PresentMon binary at '{trust.AbsolutePath}' failed trust policy ({trust.SignatureStatus}) and will not be executed.", "ExternalToolRegistry trust policy", "Unavailable", "Unavailable"),
                new("Executable provenance", $"Version {trust.Version} · Publisher {trust.Publisher} · SHA-256 {trust.Sha256}", trust.AbsolutePath, "Direct", "Available")
            ], []);
        }

        return new DiagnosticReport("FPS & Frame Time", DateTimeOffset.UtcNow,
        [
            new("Live capture provider", "Trusted signed PresentMon executable verified; explicit consent and target process selection are required before capture.", trust.AbsolutePath, "Direct", "Available"),
            new("PresentMon version", trust.Version, trust.AbsolutePath, "Direct", "Available"),
            new("Executable provenance", $"Publisher: {trust.Publisher} · SHA-256: {trust.Sha256} · Signature: {trust.SignatureStatus}", "ExternalToolRegistry trust policy", "Direct", "Available")
        ], []);
    }
}
