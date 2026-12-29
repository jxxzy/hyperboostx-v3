using System.Diagnostics;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public static class PresentMonCapture
{
    public sealed record CaptureProcess(int Pid, long StartTimeUtcTicks, string Name, string Path)
    {
        public override string ToString() => $"{Name} (PID {Pid})";
    }

    public sealed class CaptureSession : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly string _presentMonPath;
        public string SessionId { get; }
        public string CsvPath { get; }
        public DateTimeOffset StartedAt { get; }
        public int ProcessId { get; }

        private CaptureSession(Process process, string presentMonPath, string sessionId, string csvPath, DateTimeOffset startedAt, int processId)
        { _process = process; _presentMonPath = presentMonPath; SessionId = sessionId; CsvPath = csvPath; StartedAt = startedAt; ProcessId = processId; }

        public static Task<CaptureSession> StartAsync(CaptureProcess target, string evidenceRoot, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var executable = LocateExecutable() ?? throw new HbxException("HBX-PRESENTMON-0001: PresentMon executable is unavailable.");
            using var process = Process.GetProcessById(target.Pid);
            var actualStart = process.StartTime.ToUniversalTime().Ticks;
            if (actualStart != target.StartTimeUtcTicks) throw new HbxException("HBX-PRESENTMON-0002: Process identity changed; capture was refused.");
            var root = SafePaths.Under(evidenceRoot, "FrameCaptures");
            Directory.CreateDirectory(root);
            var sessionId = $"hbx-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";
            var csv = SafePaths.Under(root, sessionId + ".csv");
            var psi = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            psi.ArgumentList.Add("--process_id"); psi.ArgumentList.Add(target.Pid.ToString());
            psi.ArgumentList.Add("--output_file"); psi.ArgumentList.Add(csv);
            psi.ArgumentList.Add("--session_name"); psi.ArgumentList.Add(sessionId);
            var captureProcess = Process.Start(psi) ?? throw new HbxException("HBX-PRESENTMON-0003: PresentMon did not start.");
            return Task.FromResult(new CaptureSession(captureProcess, executable, sessionId, csv, DateTimeOffset.UtcNow, target.Pid));
        }

        public async Task<DiagnosticReport> StopAsync(CancellationToken token)
        {
            if (!_process.HasExited)
            {
                try
                {
                    var stopInfo = new ProcessStartInfo(_presentMonPath) { UseShellExecute = false, CreateNoWindow = true };
                    stopInfo.ArgumentList.Add("--session_name"); stopInfo.ArgumentList.Add(SessionId); stopInfo.ArgumentList.Add("--terminate_existing_session");
                    using var terminator = Process.Start(stopInfo);
                    if (terminator is not null) await terminator.WaitForExitAsync(token).ConfigureAwait(false);
                }
                catch { }
                try { await _process.WaitForExitAsync(token).ConfigureAwait(false); } catch (OperationCanceledException) { throw; }
            }
            if (!File.Exists(CsvPath)) return new("FPS & Frame Time", DateTimeOffset.UtcNow, [new("Capture status", "Failed: PresentMon did not produce a CSV output.", CsvPath, "Unavailable", "Unavailable")], []);
            var report = FrameTimeAnalysis.AnalyzeCsv(File.ReadAllText(CsvPath), Path.GetFileName(CsvPath));
            var facts = report.Facts.ToList();
            facts.Insert(0, new("Capture provenance", $"Live PresentMon session {SessionId} · PID {ProcessId} · started {StartedAt:O}", _presentMonPath, "Measured", "Available"));
            return report with { Center = "FPS & Frame Time", Facts = facts };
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
            new("Capture provenance", "A future capture session must preserve executable identity, timestamps, frame-time units, and session ID.", "HyperBoostX capture contract", "Guidance", "Available")
        ], []);
    }
}
