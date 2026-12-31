using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using HyperBoostX.Core;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace HyperBoostX.Windows;

/// <summary>
/// Native ETW DXGI Present capture using Microsoft.Diagnostics.Tracing.TraceEvent (MIT) and
/// official Microsoft-Windows-DXGI provider GUID / event IDs from PresentMon/PresentData
/// (PresentMon-main/PresentData/ETW/Microsoft_Windows_DXGI.h, MIT).
/// Does NOT require PresentMon.exe to be installed.
/// </summary>
public sealed class EtwTraceProvider : IEtwTraceProvider
{
    // Verified verbatim from PresentMon-main/PresentData/ETW/Microsoft_Windows_DXGI.h
    public static readonly Guid MicrosoftWindowsDxgiProviderGuid = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    public const int DxgiPresentStartEventId = 0x002A;
    public const int DxgiPresentStopEventId = 0x002B;
    public const int DxgiPresentMpoStartEventId = 0x0037;
    public const int DxgiPresentMpoStopEventId = 0x0038;

    public Task<CapabilityResult<EtwSessionProbe>> ProbeDxgiEtwAsync(CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        var elevated = TraceEventSession.IsElevated() == true;
        var status = elevated ? CapabilityStatus.EmbeddedSdkReady : CapabilityStatus.PermissionRequired;
        var summary = elevated
            ? $"Elevated ETW session ready for Microsoft-Windows-DXGI ({MicrosoftWindowsDxgiProviderGuid}) via Microsoft.Diagnostics.Tracing.TraceEvent."
            : $"Non-elevated process: Microsoft-Windows-DXGI ({MicrosoftWindowsDxgiProviderGuid}) real-time ETW capture requires Administrator elevation (SeSystemProfilePrivilege). Native DWM compositor timing remains available without elevation.";

        var probe = new EtwSessionProbe("Microsoft-Windows-DXGI", MicrosoftWindowsDxgiProviderGuid, elevated, elevated, summary);
        return new CapabilityResult<EtwSessionProbe>(
            "EtwTraceProvider (TraceEvent)",
            status,
            summary,
            probe,
            [
                new("ETW TraceEvent engine", "Microsoft.Diagnostics.Tracing.TraceEvent 4.0.2 (MIT)", "EtwTraceProvider", "Direct", "Available"),
                new("DXGI ETW provider GUID", MicrosoftWindowsDxgiProviderGuid.ToString("B"), "PresentData/Microsoft_Windows_DXGI.h", "Direct", "Available"),
                new("ETW session privilege", elevated ? "Elevated (Real-time DXGI ETW ready)" : "Standard user (PermissionRequired for real-time DXGI ETW)", "TraceEventSession.IsElevated", "Direct", elevated ? "Available" : "Limited")
            ],
            elevated ? null : "Elevate to capture real-time DXGI Present ETW events; DWM fallback works non-elevated.");
    }, token);

    public Task<CapabilityResult<FrameTimingCaptureResult>> CaptureDxgiPresentAsync(
        int targetPid,
        string targetProcess,
        TimeSpan duration,
        string? outputCsvPath,
        CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromMinutes(5))
            duration = TimeSpan.FromSeconds(3);

        var elevated = TraceEventSession.IsElevated() == true;
        if (!elevated)
        {
            var denied = new FrameTimingCaptureResult(
                "Microsoft-Windows-DXGI ETW (TraceEvent)",
                CapabilityStatus.PermissionRequired,
                targetPid,
                targetProcess,
                0,
                0,
                0, 0, 0, 0, 0, 0, 0, 0,
                null,
                "Real-time DXGI ETW capture requires Administrator elevation (SeSystemProfilePrivilege).");
            return new CapabilityResult<FrameTimingCaptureResult>(
                "EtwTraceProvider",
                CapabilityStatus.PermissionRequired,
                denied.Note,
                denied,
                [new("DXGI ETW Present capture", denied.Note, "TraceEventSession", "Unavailable", "Limited")],
                denied.Note);
        }

        var sessionName = "HyperBoostX-DXGI-" + Guid.NewGuid().ToString("N")[..10];
        var timestampsMs = new List<double>(4096);
        using var session = new TraceEventSession(sessionName);
        using var cancelReg = token.Register(() => { try { session.Stop(noThrow: true); } catch { } });
        using var timer = new System.Threading.Timer(_ => { try { session.Stop(noThrow: true); } catch { } }, null, duration, Timeout.InfiniteTimeSpan);

        session.EnableProvider(MicrosoftWindowsDxgiProviderGuid, TraceEventLevel.Informational);
        session.Source.Dynamic.All += data =>
        {
            if (targetPid > 0 && data.ProcessID != targetPid) return;
            var id = (int)data.ID;
            if (id is DxgiPresentStartEventId or DxgiPresentMpoStartEventId)
            {
                timestampsMs.Add(data.TimeStampRelativeMSec);
            }
        };

        var watch = Stopwatch.StartNew();
        session.Source.Process();
        watch.Stop();

        var deltas = new List<double>(Math.Max(0, timestampsMs.Count - 1));
        for (var i = 1; i < timestampsMs.Count; i++)
        {
            var dt = timestampsMs[i] - timestampsMs[i - 1];
            if (dt > 0.05 && dt < 5000.0) deltas.Add(dt);
        }

        return BuildCaptureResult("Microsoft-Windows-DXGI ETW (TraceEvent)", targetPid, targetProcess, watch.Elapsed.TotalSeconds, deltas, outputCsvPath);
    }, token);

    internal static CapabilityResult<FrameTimingCaptureResult> BuildCaptureResult(
        string source,
        int targetPid,
        string targetProcess,
        double elapsedSeconds,
        List<double> frameTimesMs,
        string? outputCsvPath)
    {
        if (frameTimesMs.Count < 2)
        {
            var empty = new FrameTimingCaptureResult(
                source,
                CapabilityStatus.HardwareUnavailable,
                targetPid,
                targetProcess,
                Math.Round(elapsedSeconds, 3),
                frameTimesMs.Count,
                0, 0, 0, 0, 0, 0, 0, 0,
                null,
                "Fewer than 2 present frames were observed during the capture window (target may be idle or not presenting via DXGI).");
            return new CapabilityResult<FrameTimingCaptureResult>(
                source,
                CapabilityStatus.HardwareUnavailable,
                empty.Note,
                empty,
                [new("Frame timing capture", empty.Note, source, "Unavailable", "Unavailable")],
                empty.Note);
        }

        var sorted = frameTimesMs.OrderBy(x => x).ToArray();
        var avgMs = frameTimesMs.Average();
        var avgFps = avgMs > 0 ? 1000.0 / avgMs : 0;
        var p95 = Percentile(sorted, 0.95);
        var p99 = Percentile(sorted, 0.99);
        var p999 = Percentile(sorted, 0.999);
        var onePctLowFps = p99 > 0 ? 1000.0 / p99 : 0;
        var pointOnePctLowFps = p999 > 0 ? 1000.0 / p999 : 0;
        var stutterThreshold = Math.Max(avgMs * 2.0, 33.33);
        var hitchThreshold = Math.Max(avgMs * 4.0, 100.0);
        var stutters = frameTimesMs.Count(x => x >= stutterThreshold);
        var hitches = frameTimesMs.Count(x => x >= hitchThreshold);

        string? savedCsv = null;
        if (!string.IsNullOrWhiteSpace(outputCsvPath))
        {
            var dir = Path.GetDirectoryName(outputCsvPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            sb.AppendLine("Application,ProcessID,MsBetweenPresents");
            var app = string.IsNullOrWhiteSpace(targetProcess) ? "DesktopCompositor" : targetProcess.Replace(',', '_');
            foreach (var ms in frameTimesMs)
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{app},{targetPid},{ms:F4}"));
            File.WriteAllText(outputCsvPath, sb.ToString(), Encoding.UTF8);
            savedCsv = outputCsvPath;
        }

        var result = new FrameTimingCaptureResult(
            source,
            CapabilityStatus.EmbeddedNativeReady,
            targetPid,
            targetProcess,
            Math.Round(elapsedSeconds, 3),
            frameTimesMs.Count,
            Math.Round(avgFps, 2),
            Math.Round(avgMs, 3),
            Math.Round(onePctLowFps, 2),
            Math.Round(pointOnePctLowFps, 2),
            Math.Round(p95, 3),
            Math.Round(p99, 3),
            stutters,
            hitches,
            savedCsv,
            string.Create(CultureInfo.InvariantCulture, $"{frameTimesMs.Count} frames captured via {source} ({avgFps:F1} FPS avg, 1% low {onePctLowFps:F1} FPS, P99 {p99:F2} ms)."));

        var facts = new List<Fact>
        {
            new("Frame timing provider", source, source, "Direct", "Available"),
            new("Captured frame count", string.Create(CultureInfo.InvariantCulture, $"{result.SampleCount} frame(s) in {result.DurationSeconds:F2} s"), source, "Measured", "Available"),
            new("Average FPS / Frametime", string.Create(CultureInfo.InvariantCulture, $"{result.AverageFps:F2} FPS ({result.AverageFrameTimeMs:F2} ms)"), source, "Measured", "Available"),
            new("1% low / 0.1% low FPS", string.Create(CultureInfo.InvariantCulture, $"1% low {result.OnePercentLowFps:F2} FPS · 0.1% low {result.ZeroPointOnePercentLowFps:F2} FPS"), source, "Measured", "Available"),
            new("P95 / P99 frametime", string.Create(CultureInfo.InvariantCulture, $"P95 {result.P95FrameTimeMs:F2} ms · P99 {result.P99FrameTimeMs:F2} ms"), source, "Measured", "Available"),
            new("Stutter / Hitch count", $"{result.StutterCount} stutter(s), {result.HitchCount} hitch(es)", source, "Measured", "Available")
        };
        if (!string.IsNullOrEmpty(savedCsv))
            facts.Add(new("CSV evidence path", savedCsv, source, "Direct", "Available"));

        return new CapabilityResult<FrameTimingCaptureResult>(source, CapabilityStatus.EmbeddedNativeReady, result.Note, result, facts);
    }

    private static double Percentile(double[] sorted, double p)
    {
        if (sorted.Length == 0) return 0;
        var idx = Math.Clamp((int)Math.Ceiling(p * sorted.Length) - 1, 0, sorted.Length - 1);
        return sorted[idx];
    }
}

/// <summary>
/// Native PresentMon/PresentData facade: probes optional installed Intel PresentMonAPI2 runtime
/// dynamically AND executes HyperBoostX's built-in Microsoft-Windows-DXGI PresentData ETW capture
/// without requiring PresentMon.exe.
/// </summary>
public sealed class PresentMonNativeProvider : IPresentMonNativeProvider
{
    private readonly EtwTraceProvider _etw = new();

    public static (bool Api2Available, string Path) ProbePresentMonApi2()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Intel", "PresentMonSharedService", "PresentMonAPI2.dll"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Intel", "CollectorService", "PresentMonAPI2Loader.dll"),
            "PresentMonAPI2Loader.dll",
            "PresentMonAPI2.dll"
        };
        foreach (var path in candidates)
        {
            if (path.Contains('\\') && !File.Exists(path)) continue;
            if (NativeLibrary.TryLoad(path, out var lib))
            {
                try { NativeLibrary.Free(lib); } catch { }
                return (true, path);
            }
        }
        return (false, "");
    }

    public async Task<CapabilityResult<FrameTimingCaptureResult>> CaptureAsync(
        int targetPid,
        string targetProcess,
        TimeSpan duration,
        string? outputCsvPath,
        CancellationToken token)
    {
        var etwResult = await _etw.CaptureDxgiPresentAsync(targetPid, targetProcess, duration, outputCsvPath, token).ConfigureAwait(false);
        var (api2, api2Path) = ProbePresentMonApi2();
        var facts = etwResult.Facts.ToList();
        facts.Add(new("PresentMonAPI2 runtime probe",
            api2 ? $"Detected installed PresentMonAPI2 runtime at {api2Path} (optional; not required)." : "Not installed (native DXGI ETW + DWM frame timing operates independently).",
            "PresentMonNativeProvider",
            "Direct",
            "Available"));
        return etwResult with { ProviderName = "PresentMonNativeProvider", Facts = facts };
    }
}

/// <summary>
/// Unified standalone frame-timing provider:
/// 1) Uses native DXGI Present ETW (PresentData GUID via TraceEvent) when elevated with a presenting target;
/// 2) Automatically uses native Win32 DWM compositor timing (dwmapi.dll) when non-elevated or desktop-wide;
/// 3) Exports PresentMon-compatible CSV, JSON, and HTML reports + Before/After comparison.
/// </summary>
public sealed class FrameTimingProvider : IFrameTimingProvider
{
    private readonly PresentMonNativeProvider _presentMon = new();

    public async Task<CapabilityResult<FrameTimingCaptureResult>> CaptureBestAvailableAsync(
        int targetPid,
        string targetProcess,
        TimeSpan duration,
        string? outputCsvPath,
        CancellationToken token)
    {
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromMinutes(2))
            duration = TimeSpan.FromSeconds(1.5);

        if (TraceEventSession.IsElevated() == true && targetPid > 0)
        {
            var dxgi = await _presentMon.CaptureAsync(targetPid, targetProcess, duration, outputCsvPath, token).ConfigureAwait(false);
            if (dxgi.IsReady && dxgi.Data is { SampleCount: >= 2 })
                return dxgi;
        }

        // Non-elevated or desktop-wide native DWM frame-pacing capture (zero external apps)
        var samples = await SampleDwmFrameDeltasAsync(duration, token).ConfigureAwait(false);
        return EtwTraceProvider.BuildCaptureResult(
            "Native DWM Compositor (dwmapi.dll)",
            targetPid,
            string.IsNullOrWhiteSpace(targetProcess) ? "DesktopWindowManager" : targetProcess,
            duration.TotalSeconds,
            samples,
            outputCsvPath);
    }

    private static Task<List<double>> SampleDwmFrameDeltasAsync(TimeSpan duration, CancellationToken token) => Task.Run(() =>
    {
        var deltas = new List<double>(256);
        var info = new DwmTimingInfo { CbSize = Marshal.SizeOf<DwmTimingInfo>() };
        if (DwmGetCompositionTimingInfo(IntPtr.Zero, ref info) != 0)
            return deltas;

        var qpcFreq = Stopwatch.Frequency;
        var prevQpc = info.QpcVBlank;
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < duration)
        {
            token.ThrowIfCancellationRequested();
            Thread.Sleep(8);
            info.CbSize = Marshal.SizeOf<DwmTimingInfo>();
            if (DwmGetCompositionTimingInfo(IntPtr.Zero, ref info) != 0) continue;
            if (info.QpcVBlank > prevQpc && prevQpc > 0)
            {
                var deltaMs = (info.QpcVBlank - prevQpc) * 1000.0 / qpcFreq;
                if (deltaMs > 0.2 && deltaMs < 1000.0) deltas.Add(deltaMs);
                prevQpc = info.QpcVBlank;
            }
            else if (prevQpc == 0 && info.QpcVBlank > 0)
            {
                prevQpc = info.QpcVBlank;
            }
        }
        return deltas;
    }, token);

    public static string ExportHtmlReport(FrameTimingCaptureResult capture) =>
        $$"""
        <!DOCTYPE html>
        <html lang="en">
        <head><meta charset="utf-8"><title>HyperBoostX FrameLab Report</title>
        <style>body{font-family:Segoe UI,sans-serif;margin:24px;background:#0f172a;color:#e2e8f0}table{border-collapse:collapse;width:100%}th,td{border:1px solid #334155;padding:8px;text-align:left}th{background:#1e293b}</style>
        </head>
        <body>
        <h1>HyperBoostX FrameLab Report</h1>
        <p><strong>Provider:</strong> {{System.Net.WebUtility.HtmlEncode(capture.Source)}} | <strong>Target:</strong> {{System.Net.WebUtility.HtmlEncode(capture.TargetProcess)}} (PID {{capture.TargetPid}})</p>
        <table>
        <tr><th>Metric</th><th>Value</th></tr>
        <tr><td>Samples</td><td>{{capture.SampleCount}}</td></tr>
        <tr><td>Duration</td><td>{{capture.DurationSeconds.ToString("F2", CultureInfo.InvariantCulture)}} s</td></tr>
        <tr><td>Average FPS</td><td>{{capture.AverageFps.ToString("F2", CultureInfo.InvariantCulture)}}</td></tr>
        <tr><td>Average Frametime</td><td>{{capture.AverageFrameTimeMs.ToString("F2", CultureInfo.InvariantCulture)}} ms</td></tr>
        <tr><td>1% Low FPS</td><td>{{capture.OnePercentLowFps.ToString("F2", CultureInfo.InvariantCulture)}}</td></tr>
        <tr><td>0.1% Low FPS</td><td>{{capture.ZeroPointOnePercentLowFps.ToString("F2", CultureInfo.InvariantCulture)}}</td></tr>
        <tr><td>P95 / P99 Frametime</td><td>{{capture.P95FrameTimeMs.ToString("F2", CultureInfo.InvariantCulture)}} ms / {{capture.P99FrameTimeMs.ToString("F2", CultureInfo.InvariantCulture)}} ms</td></tr>
        <tr><td>Stutters / Hitches</td><td>{{capture.StutterCount}} / {{capture.HitchCount}}</td></tr>
        </table>
        </body></html>
        """;

    public static Fact CompareBeforeAfter(FrameTimingCaptureResult before, FrameTimingCaptureResult after)
    {
        var deltaFps = after.AverageFps - before.AverageFps;
        var delta1Pct = after.OnePercentLowFps - before.OnePercentLowFps;
        var deltaP99 = after.P99FrameTimeMs - before.P99FrameTimeMs;
        return new Fact(
            "FrameLab Before/After comparison",
            string.Create(CultureInfo.InvariantCulture,
                $"Avg FPS {before.AverageFps:F1} -> {after.AverageFps:F1} ({deltaFps:+0.0;-0.0;0.0}) · 1% Low {before.OnePercentLowFps:F1} -> {after.OnePercentLowFps:F1} ({delta1Pct:+0.0;-0.0;0.0}) · P99 {before.P99FrameTimeMs:F2} -> {after.P99FrameTimeMs:F2} ms ({deltaP99:+0.00;-0.00;0.00} ms)"),
            "FrameTimingProvider",
            "Measured",
            "Available");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnsignedRatio { public uint Numerator; public uint Denominator; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct DwmTimingInfo
    {
        public int CbSize;
        public UnsignedRatio RateRefresh;
        public ulong QpcRefreshPeriod;
        public UnsignedRatio RateCompose;
        public ulong QpcVBlank;
        public ulong CRefresh;
        public uint CDxRefresh;
        public ulong QpcCompose;
        public ulong CFrame;
        public uint CDxPresent;
        public ulong CRefreshFrame;
        public ulong CFrameSubmitted;
        public uint CDxPresentSubmitted;
        public ulong CFrameConfirmed;
        public uint CDxPresentConfirmed;
        public ulong CRefreshConfirmed;
        public uint CDxRefreshConfirmed;
        public ulong CFramesLate;
        public uint CFramesOutstanding;
        public ulong CFrameDisplayed;
        public ulong QpcFrameDisplayed;
        public ulong CRefreshFrameDisplayed;
        public ulong CFrameComplete;
        public ulong QpcFrameComplete;
        public ulong CFramePending;
        public ulong QpcFramePending;
        public ulong CFramesDisplayed;
        public ulong CFramesComplete;
        public ulong CFramesPending;
        public ulong CFramesAvailable;
        public ulong CFramesDropped;
        public ulong CFramesMissed;
        public ulong CRefreshNextDisplayed;
        public ulong CRefreshNextPresented;
        public ulong CRefreshesDisplayed;
        public ulong CRefreshesPresented;
        public ulong CRefreshStarted;
        public ulong CPixelsReceived;
        public ulong CPixelsDrawn;
        public ulong CBuffersEmpty;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetCompositionTimingInfo(IntPtr hwnd, ref DwmTimingInfo pTimingInfo);
}

public sealed record FrameLabSessionRecord(
    string SessionId,
    DateTimeOffset CapturedAtUtc,
    string Source,
    string TargetProcess,
    int TargetPid,
    int SampleCount,
    double DurationSeconds,
    double AverageFps,
    double AverageFrameTimeMs,
    double OnePercentLowFps,
    double ZeroPointOnePercentLowFps,
    double P95FrameTimeMs,
    double P99FrameTimeMs,
    int StutterCount,
    int HitchCount,
    string? CsvPath)
{
    public string DisplaySummary => string.Create(CultureInfo.InvariantCulture,
        $"{TargetProcess} · {AverageFps:F1} FPS avg · 1% {OnePercentLowFps:F1} · P99 {P99FrameTimeMs:F2} ms ({CapturedAtUtc.ToLocalTime():HH:mm:ss})");
}

/// <summary>
/// DPAPI-persisted FrameLab session history with LocalStateUndo and Before/After delta comparison.
/// </summary>
public static class FrameLabSessionStore
{
    private const string StoreKey = "framelab-sessions";

    public static IReadOnlyList<FrameLabSessionRecord> ListSessions(DocumentStore store) =>
        store.Read(StoreKey, new List<FrameLabSessionRecord>())
            .OrderByDescending(r => r.CapturedAtUtc)
            .ToArray();

    public static FrameLabSessionRecord AddSession(DocumentStore store, FrameTimingCaptureResult capture)
    {
        var rec = new FrameLabSessionRecord(
            $"fl-{Guid.NewGuid():N}"[..16],
            DateTimeOffset.UtcNow,
            capture.Source,
            capture.TargetProcess,
            capture.TargetPid,
            capture.SampleCount,
            capture.DurationSeconds,
            capture.AverageFps,
            capture.AverageFrameTimeMs,
            capture.OnePercentLowFps,
            capture.ZeroPointOnePercentLowFps,
            capture.P95FrameTimeMs,
            capture.P99FrameTimeMs,
            capture.StutterCount,
            capture.HitchCount,
            capture.CsvEvidencePath);
        store.Update(StoreKey, new List<FrameLabSessionRecord>(), items =>
            items.Append(rec).TakeLast(100).ToList());
        return rec;
    }

    public static FrameLabSessionRecord? RemoveLastSession(DocumentStore store)
    {
        FrameLabSessionRecord? removed = null;
        store.Update(StoreKey, new List<FrameLabSessionRecord>(), items =>
        {
            if (items.Count == 0) return items;
            removed = items[^1];
            items.RemoveAt(items.Count - 1);
            return items;
        });
        return removed;
    }

    public static Fact Compare(FrameLabSessionRecord baseline, FrameLabSessionRecord current)
    {
        var dFps = current.AverageFps - baseline.AverageFps;
        var d1 = current.OnePercentLowFps - baseline.OnePercentLowFps;
        var dP99 = current.P99FrameTimeMs - baseline.P99FrameTimeMs;
        return new Fact(
            "FrameLab session comparison",
            string.Create(CultureInfo.InvariantCulture,
                $"Avg FPS {baseline.AverageFps:F1} -> {current.AverageFps:F1} ({dFps:+0.0;-0.0;0.0}) · 1% Low {baseline.OnePercentLowFps:F1} -> {current.OnePercentLowFps:F1} ({d1:+0.0;-0.0;0.0}) · P99 {baseline.P99FrameTimeMs:F2} -> {current.P99FrameTimeMs:F2} ms ({dP99:+0.00;-0.00;0.00} ms)"),
            "FrameLabSessionStore",
            "Measured",
            "Available");
    }
}
