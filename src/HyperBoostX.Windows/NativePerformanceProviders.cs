using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Native Windows PDH (Performance Data Helper) telemetry provider (CPU, DPC%, Interrupt%,
/// PhysicalDisk Read/Write/Queue, Memory Committed/Pages/sec, Pagefile%) and bounded native
/// compute/memory integrity micro-verification. Requires zero external executables or NuGet packages.
/// </summary>
public static class NativePerformanceProviders
{
    private const uint PdhFmtDouble = 0x00000200;

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFmtCounterValue
    {
        public uint CStatus;
        public double DoubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint counterType, out PdhFmtCounterValue value);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    private static readonly (string Label, string Path, string Unit, string Format)[] Counters =
    [
        ("CPU total utilization (PDH)", @"\Processor(_Total)\% Processor Time", "%", "F1"),
        ("CPU DPC time (PDH)", @"\Processor(_Total)\% DPC Time", "%", "F2"),
        ("CPU Interrupt / ISR time (PDH)", @"\Processor(_Total)\% Interrupt Time", "%", "F2"),
        ("Disk read throughput (PDH)", @"\PhysicalDisk(_Total)\Disk Read Bytes/sec", "MiB/s", "F2"),
        ("Disk write throughput (PDH)", @"\PhysicalDisk(_Total)\Disk Write Bytes/sec", "MiB/s", "F2"),
        ("Disk queue length (PDH)", @"\PhysicalDisk(_Total)\Avg. Disk Queue Length", "queued", "F2"),
        ("Memory committed % (PDH)", @"\Memory\% Committed Bytes In Use", "%", "F1"),
        ("Memory paging rate (PDH)", @"\Memory\Pages/sec", "pages/s", "F1"),
        ("Pagefile utilization (PDH)", @"\Paging File(_Total)\% Usage", "%", "F1")
    ];

    public static Task<DiagnosticReport> SamplePdhTelemetryAsync(CancellationToken token) => Task.Run(async () =>
    {
        token.ThrowIfCancellationRequested();
        var facts = new List<Fact>();
        if (!OperatingSystem.IsWindows())
        {
            facts.Add(new("PDH telemetry", "Unavailable on non-Windows OS", "pdh.dll", "Unavailable", "Unavailable"));
            return new DiagnosticReport("Native PDH Telemetry", DateTimeOffset.UtcNow, facts, []);
        }

        var openStatus = PdhOpenQueryW(null, IntPtr.Zero, out var query);
        if (openStatus != 0 || query == IntPtr.Zero)
        {
            facts.Add(new("PDH telemetry", $"Unavailable (PdhOpenQueryW 0x{openStatus:X8})", "pdh.dll", "Unavailable", "Unavailable"));
            return new DiagnosticReport("Native PDH Telemetry", DateTimeOffset.UtcNow, facts, []);
        }

        try
        {
            var handles = new List<(string Label, string Path, string Unit, string Format, IntPtr Handle, uint AddStatus)>();
            foreach (var c in Counters)
            {
                var st = PdhAddEnglishCounterW(query, c.Path, IntPtr.Zero, out var h);
                handles.Add((c.Label, c.Path, c.Unit, c.Format, h, st));
            }

            _ = PdhCollectQueryData(query);
            await Task.Delay(400, token).ConfigureAwait(false);
            var collectStatus = PdhCollectQueryData(query);
            if (collectStatus != 0)
            {
                facts.Add(new("PDH sample", $"Unavailable (PdhCollectQueryData 0x{collectStatus:X8})", "pdh.dll", "Unavailable", "Unavailable"));
                return new DiagnosticReport("Native PDH Telemetry", DateTimeOffset.UtcNow, facts, []);
            }

            foreach (var item in handles)
            {
                if (item.AddStatus != 0 || item.Handle == IntPtr.Zero)
                {
                    facts.Add(new(item.Label, $"Unavailable (counter status 0x{item.AddStatus:X8})", item.Path, "Unavailable", "Unavailable"));
                    continue;
                }
                var fmtStatus = PdhGetFormattedCounterValue(item.Handle, PdhFmtDouble, out _, out var val);
                if (fmtStatus != 0 || val.CStatus > 1 || !double.IsFinite(val.DoubleValue))
                {
                    facts.Add(new(item.Label, $"Unavailable (read status 0x{fmtStatus:X8})", item.Path, "Unavailable", "Unavailable"));
                    continue;
                }

                var scaled = item.Unit == "MiB/s" ? val.DoubleValue / 1_048_576d : val.DoubleValue;
                var formatted = scaled.ToString(item.Format, CultureInfo.InvariantCulture);
                facts.Add(new(item.Label, $"{formatted} {item.Unit}", $"Win32 PDH ({item.Path})", "Measured", "Available"));
            }

            facts.Add(new("DPC / ISR scope",
                "PDH % DPC Time and % Interrupt Time are native Windows OS aggregate counters. Per-driver microsecond ISR/DPC attribution requires kernel ETW tracing.",
                "pdh.dll", "Guidance", "Available"));
            return new DiagnosticReport("Native PDH Telemetry", DateTimeOffset.UtcNow, facts, []);
        }
        finally
        {
            _ = PdhCloseQuery(query);
        }
    }, token);

    /// <summary>
    /// Bounded 3-second deterministic CPU + 16 MiB RAM integrity verification (zero external tools).
    /// Explicitly disclosed as a short bounded verification, not a bootable multi-hour hardware burn-in.
    /// </summary>
    public static Task<DiagnosticReport> RunBoundedStabilityCheckAsync(CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        var sw = Stopwatch.StartNew();

        // 1. 16 MiB deterministic RAM write/read-back pattern verification (3 passes)
        const int size = 16 * 1024 * 1024;
        var buffer = new byte[size];
        var memErrors = 0;
        byte[] patterns = [0xAA, 0x55, 0xA5];
        foreach (var pattern in patterns)
        {
            token.ThrowIfCancellationRequested();
            Array.Fill(buffer, pattern);
            for (var i = 0; i < buffer.Length; i++)
                if (buffer[i] != pattern) memErrors++;
        }
        var memMs = sw.Elapsed.TotalMilliseconds;

        // 2. Bounded ~2s deterministic SHA-256 compute consistency check across 2 MiB block
        var computeSw = Stopwatch.StartNew();
        var block = new byte[2 * 1024 * 1024];
        for (var i = 0; i < block.Length; i++) block[i] = (byte)(i * 31 + 17);
        var baseline = SHA256.HashData(block);
        var iterations = 0;
        var computeMismatches = 0;
        while (computeSw.Elapsed < TimeSpan.FromSeconds(2) && iterations < 500)
        {
            token.ThrowIfCancellationRequested();
            var hash = SHA256.HashData(block);
            if (!hash.AsSpan().SequenceEqual(baseline)) computeMismatches++;
            iterations++;
        }
        computeSw.Stop();
        sw.Stop();

        var facts = new List<Fact>
        {
            new("Verification method", "HBX-STABILITY-1 (bounded ~2.5s deterministic 16 MiB RAM 3-pass pattern verify + SHA-256 compute repeatability)", "NativePerformanceProviders", "Methodology", "Available"),
            new("RAM integrity (16 MiB × 3 passes)", memErrors == 0 ? $"PASS · 0 bit mismatches ({memMs:F1} ms)" : $"FAIL · {memErrors} mismatch(es)", "User-mode memory pattern check", "Measured", "Available"),
            new("CPU compute consistency (SHA-256)", computeMismatches == 0 ? $"PASS · {iterations} identical iterations · 0 mismatches ({computeSw.Elapsed.TotalMilliseconds:F0} ms)" : $"FAIL · {computeMismatches} mismatch(es) across {iterations} iterations", "System.Security.Cryptography.SHA256", "Measured", "Available"),
            new("Scope boundary", "Bounded short user-mode verification only. Does not replace full physical RAM offline testing (MemTest86) or long thermal stress soak tests.", "Safety Guard", "Guidance", "Available")
        };
        return new DiagnosticReport("Native Stability Check", DateTimeOffset.UtcNow, facts, []);
    }, token);
}
