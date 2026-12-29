using System.Diagnostics;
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

    public sealed record FrameCaptureSessionRecord(
        string SessionId,
        string TargetProcess,
        int TargetPid,
        DateTimeOffset StartedAt,
        DateTimeOffset? EndedAt,
        string Status,
        string CsvPath,
        string Summary)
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

    public sealed class CaptureSession : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly string _presentMonPath;
        public string SessionId { get; }
        public string CsvPath { get; }
        public DateTimeOffset StartedAt { get; }
        public int ProcessId { get; }
        public long TargetStartTimeUtcTicks { get; }
        public string TargetName { get; }

        private CaptureSession(Process process, string presentMonPath, string sessionId, string csvPath, DateTimeOffset startedAt, int processId, long targetStartTimeUtcTicks, string targetName)
        {
            _process = process;
            _presentMonPath = presentMonPath;
            SessionId = sessionId;
            CsvPath = csvPath;
            StartedAt = startedAt;
            ProcessId = processId;
            TargetStartTimeUtcTicks = targetStartTimeUtcTicks;
            TargetName = targetName;
        }

        public static Task<CaptureSession> StartAsync(CaptureProcess target, string evidenceRoot, CancellationToken token) =>
            StartAsync(target, evidenceRoot, null, token);

        public static Task<CaptureSession> StartAsync(CaptureProcess target, string evidenceRoot, string? executableOverride, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var executable = string.IsNullOrWhiteSpace(executableOverride)
                ? LocateExecutable()
                : (File.Exists(executableOverride) ? SafePaths.Local(executableOverride) : null);
            if (executable is null)
                throw new HbxException("HBX-PRESENTMON-0001: PresentMon executable is unavailable.");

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
            return Task.FromResult(new CaptureSession(captureProcess, executable, sessionId, csv, DateTimeOffset.UtcNow, target.Pid, target.StartTimeUtcTicks, target.Name));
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
                    var stopInfo = new ProcessStartInfo(_presentMonPath) { UseShellExecute = false, CreateNoWindow = true };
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

            if (!File.Exists(CsvPath))
            {
                return new("FPS & Frame Time", DateTimeOffset.UtcNow,
                [
                    new("Capture provenance", $"Session {SessionId} · PID {ProcessId} · started {StartedAt:O}", _presentMonPath, "Measured", "Available"),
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
                facts.Insert(0, new("Capture provenance", $"Live PresentMon session {SessionId} · PID {ProcessId} · started {StartedAt:O}", _presentMonPath, "Measured", "Available"));
                facts.Insert(1, new("Target lifecycle", targetNote, "Process identity check", "Direct", "Available"));
                if (timedOut)
                    facts.Insert(2, new("Stop timeout", $"Capture process exceeded {timeout.TotalSeconds:F1}s stop timeout and was terminated.", _presentMonPath, "Direct", "Limited"));
                return report with { Center = "FPS & Frame Time", Facts = facts };
            }
            catch (HbxException ex)
            {
                return new("FPS & Frame Time", DateTimeOffset.UtcNow,
                [
                    new("Capture provenance", $"Session {SessionId} · PID {ProcessId} · started {StartedAt:O}", _presentMonPath, "Measured", "Available"),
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

    public static string? LocateExecutable()
    {
        var candidates = new List<string>();
        var appCandidate = Path.Combine(AppContext.BaseDirectory, "presentmon.exe");
        candidates.Add(appCandidate);
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        candidates.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(directory => Path.Combine(directory, "presentmon.exe")));
        return candidates.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(File.Exists);
    }

    public static DiagnosticReport Inspect()
    {
        var executable = LocateExecutable();
        if (executable is null)
        {
            return new DiagnosticReport("FPS & Frame Time", DateTimeOffset.UtcNow,
            [
                new("Live capture provider", "Unavailable: PresentMon executable was not found in the packaged directory or PATH.", "PresentMon detection", "Unavailable", "Unavailable"),
                new("Fallback", "Import a validated frametime CSV. Imported capture is never labeled as live capture.", "FrameTimeAnalysis", "Guidance", "Available")
            ], []);
        }

        var version = FileVersionInfo.GetVersionInfo(executable).FileVersion ?? "Unknown";
        return new DiagnosticReport("FPS & Frame Time", DateTimeOffset.UtcNow,
        [
            new("Live capture provider", "PresentMon executable detected; process selection and capture session validation are still required before capture.", executable, "Direct", "Available"),
            new("PresentMon version", version, executable, "Direct", "Available"),
            new("Capture provenance", "Capture sessions preserve executable identity, timestamps, MsBetweenPresents units, session history, and restart recovery.", "HyperBoostX capture contract", "Guidance", "Available")
        ], []);
    }
}
