using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Repeatable multi-iteration native benchmark engine computing real Mean, Median, P95, P99,
/// Standard Deviation, Min, Max, and Before/After delta comparisons without external tools.
/// </summary>
public sealed class NativeBenchmarkProvider : INativeBenchmarkProvider
{
    public Task<CapabilityResult<BenchmarkRunStatistics>> RunRepeatableCpuAsync(int iterations, CancellationToken token) =>
        Task.Run(() =>
        {
            var runs = Math.Clamp(iterations, 2, 10);
            var buffer = new byte[1024 * 1024]; // 1 MiB
            RandomNumberGenerator.Fill(buffer);
            var digest = new byte[32];
            SHA256.HashData(buffer, digest); // warm-up

            var samples = new List<double>(runs);
            for (var r = 0; r < runs; r++)
            {
                token.ThrowIfCancellationRequested();
                var watch = Stopwatch.StartNew();
                long bytes = 0;
                while (watch.Elapsed < TimeSpan.FromMilliseconds(250))
                {
                    token.ThrowIfCancellationRequested();
                    SHA256.HashData(buffer, digest);
                    bytes += buffer.Length;
                }
                watch.Stop();
                samples.Add(Math.Round(bytes / 1048576d / Math.Max(0.001, watch.Elapsed.TotalSeconds), 2));
            }

            var stats = ComputeStats("CPU SHA-256 Throughput", "HBX-BENCH-CPU-REPEAT-1", "MiB/s", samples);
            return WrapResult("NativeBenchmarkProvider (CPU)", stats);
        }, token);

    public Task<CapabilityResult<BenchmarkRunStatistics>> RunRepeatableMemoryAsync(int iterations, CancellationToken token) =>
        Task.Run(() =>
        {
            var runs = Math.Clamp(iterations, 2, 10);
            const int size = 16 * 1024 * 1024;
            var src = new byte[size];
            var dst = new byte[size];
            RandomNumberGenerator.Fill(src);
            Buffer.BlockCopy(src, 0, dst, 0, size); // warm-up

            var samples = new List<double>(runs);
            for (var r = 0; r < runs; r++)
            {
                token.ThrowIfCancellationRequested();
                var watch = Stopwatch.StartNew();
                long bytes = 0;
                while (watch.Elapsed < TimeSpan.FromMilliseconds(200))
                {
                    token.ThrowIfCancellationRequested();
                    Buffer.BlockCopy(src, 0, dst, 0, size);
                    bytes += size;
                }
                watch.Stop();
                samples.Add(Math.Round(bytes / 1048576d / Math.Max(0.001, watch.Elapsed.TotalSeconds), 2));
            }

            var stats = ComputeStats("Memory Copy Throughput", "HBX-BENCH-MEM-REPEAT-1", "MiB/s", samples);
            return WrapResult("NativeBenchmarkProvider (Memory)", stats);
        }, token);

    public static BenchmarkRunStatistics ComputeStats(string name, string methodId, string unit, IReadOnlyList<double> samples)
    {
        if (samples.Count == 0)
            throw new HbxException("HBX-BENCH-0020: Benchmark requires at least 1 sample.");
        var sorted = samples.OrderBy(x => x).ToArray();
        var mean = sorted.Average();
        var median = sorted.Length % 2 == 1
            ? sorted[sorted.Length / 2]
            : (sorted[(sorted.Length / 2) - 1] + sorted[sorted.Length / 2]) / 2.0;
        var p95 = sorted[Math.Clamp((int)Math.Ceiling(0.95 * sorted.Length) - 1, 0, sorted.Length - 1)];
        var p99 = sorted[Math.Clamp((int)Math.Ceiling(0.99 * sorted.Length) - 1, 0, sorted.Length - 1)];
        var variance = sorted.Sum(x => (x - mean) * (x - mean)) / sorted.Length;
        var stdDev = Math.Sqrt(variance);

        return new BenchmarkRunStatistics(
            name,
            methodId,
            sorted.Length,
            unit,
            Math.Round(mean, 2),
            Math.Round(median, 2),
            Math.Round(p95, 2),
            Math.Round(p99, 2),
            Math.Round(stdDev, 2),
            Math.Round(sorted[0], 2),
            Math.Round(sorted[^1], 2),
            samples.ToList(),
            DateTimeOffset.UtcNow);
    }

    public static Fact CompareBeforeAfter(BenchmarkRunStatistics before, BenchmarkRunStatistics after)
    {
        var delta = after.Mean - before.Mean;
        var pct = before.Mean > 0 ? (delta / before.Mean) * 100.0 : 0.0;
        return new Fact(
            $"Benchmark Before/After ({before.BenchmarkName})",
            string.Create(CultureInfo.InvariantCulture,
                $"Mean {before.Mean:F2} -> {after.Mean:F2} {before.Unit} ({delta:+0.00;-0.00;0.00}, {pct:+0.0;-0.0;0.0}%) · Median {before.Median:F2} -> {after.Median:F2} · StdDev {before.StandardDeviation:F2} -> {after.StandardDeviation:F2}"),
            before.MethodId,
            "Measured",
            "Available");
    }

    private static CapabilityResult<BenchmarkRunStatistics> WrapResult(string provider, BenchmarkRunStatistics stats)
    {
        var summary = string.Create(CultureInfo.InvariantCulture,
            $"{stats.BenchmarkName}: mean {stats.Mean:F2} {stats.Unit}, median {stats.Median:F2}, P95 {stats.P95:F2}, P99 {stats.P99:F2}, stddev {stats.StandardDeviation:F2} ({stats.Iterations} runs).");
        var facts = new List<Fact>
        {
            new("Benchmark method", stats.MethodId, provider, "Direct", "Available"),
            new("Mean / Median", string.Create(CultureInfo.InvariantCulture, $"{stats.Mean:F2} / {stats.Median:F2} {stats.Unit}"), provider, "Measured", "Available"),
            new("P95 / P99 / StdDev", string.Create(CultureInfo.InvariantCulture, $"P95 {stats.P95:F2} · P99 {stats.P99:F2} · StdDev {stats.StandardDeviation:F2} {stats.Unit}"), provider, "Measured", "Available"),
            new("Min / Max", string.Create(CultureInfo.InvariantCulture, $"{stats.Min:F2} .. {stats.Max:F2} {stats.Unit} across {stats.Iterations} run(s)"), provider, "Measured", "Available")
        };
        return new CapabilityResult<BenchmarkRunStatistics>(provider, CapabilityStatus.EmbeddedNativeReady, summary, stats, facts);
    }
}
