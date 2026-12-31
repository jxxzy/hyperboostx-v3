using System.Globalization;
using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record PerCoreTurboRow(
    string CoreId,
    double NominalMHz,
    double PerfPercent,
    double EffectiveMHz,
    double UtilityPercent,
    string ParkingStatus,
    bool TurboActive);

public sealed record CpuTurboPdhSnapshot(
    DateTimeOffset ObservedAt,
    double TotalNominalMHz,
    double TotalPerfPercent,
    double TotalEffectiveMHz,
    double TotalUtilityPercent,
    string ThrottleIndicator,
    IReadOnlyList<PerCoreTurboRow> Cores,
    string Note);

/// <summary>
/// Native Windows PDH per-core CPU frequency, boost/turbo performance %, utility %,
/// core parking state, and throttle heuristic detector.
/// Uses PdhAddEnglishCounterW so counters work identically on all Windows UI locales.
/// </summary>
public static class CpuTurboTelemetryProvider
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

    public static Task<CpuTurboPdhSnapshot> SamplePerCoreAsync(CancellationToken token) => Task.Run(async () =>
    {
        token.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows())
            return new CpuTurboPdhSnapshot(DateTimeOffset.UtcNow, 0, 0, 0, 0, "Unavailable (non-Windows)", [], "PDH counters require Windows.");

        var openRc = PdhOpenQueryW(null, IntPtr.Zero, out var query);
        if (openRc != 0 || query == IntPtr.Zero)
            return new CpuTurboPdhSnapshot(DateTimeOffset.UtcNow, 0, 0, 0, 0, $"Unavailable (PDH open 0x{openRc:X8})", [], "PdhOpenQueryW failed.");

        try
        {
            _ = PdhAddEnglishCounterW(query, @"\Processor Information(_Total)\Processor Frequency", IntPtr.Zero, out var hTotalFreq);
            _ = PdhAddEnglishCounterW(query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out var hTotalPerf);
            _ = PdhAddEnglishCounterW(query, @"\Processor Information(_Total)\% Processor Utility", IntPtr.Zero, out var hTotalUtil);

            var coreCount = Math.Clamp(Environment.ProcessorCount, 1, 64);
            var coreHandles = new List<(string CoreId, IntPtr HPerf, IntPtr HUtil, IntPtr HPark, IntPtr HFreq)>(coreCount);
            for (var i = 0; i < coreCount; i++)
            {
                var id = $"0,{i}";
                var rcPerf = PdhAddEnglishCounterW(query, $@"\Processor Information({id})\% Processor Performance", IntPtr.Zero, out var hp);
                if (rcPerf != 0 || hp == IntPtr.Zero) continue;
                _ = PdhAddEnglishCounterW(query, $@"\Processor Information({id})\% Processor Utility", IntPtr.Zero, out var hu);
                _ = PdhAddEnglishCounterW(query, $@"\Processor Information({id})\Parking Status", IntPtr.Zero, out var hk);
                _ = PdhAddEnglishCounterW(query, $@"\Processor Information({id})\Processor Frequency", IntPtr.Zero, out var hf);
                coreHandles.Add((id, hp, hu, hk, hf));
            }

            _ = PdhCollectQueryData(query);
            await Task.Delay(250, token).ConfigureAwait(false);
            var colRc = PdhCollectQueryData(query);
            if (colRc != 0)
                return new CpuTurboPdhSnapshot(DateTimeOffset.UtcNow, 0, 0, 0, 0, $"Unavailable (PDH collect 0x{colRc:X8})", [], "PdhCollectQueryData failed.");

            static double Read(IntPtr handle)
            {
                if (handle == IntPtr.Zero) return double.NaN;
                var rc = PdhGetFormattedCounterValue(handle, PdhFmtDouble, out _, out var val);
                return rc == 0 && val.CStatus <= 1 && double.IsFinite(val.DoubleValue) ? val.DoubleValue : double.NaN;
            }

            var totalFreq = Read(hTotalFreq);
            var totalPerf = Read(hTotalPerf);
            var totalUtil = Read(hTotalUtil);
            var safeTotalFreq = double.IsFinite(totalFreq) && totalFreq > 0 ? totalFreq : 0;
            var safeTotalPerf = double.IsFinite(totalPerf) && totalPerf >= 0 ? totalPerf : 0;
            var safeTotalUtil = double.IsFinite(totalUtil) && totalUtil >= 0 ? Math.Clamp(totalUtil, 0, 250) : 0;
            var totalEffective = safeTotalFreq * (safeTotalPerf / 100.0);

            var rows = new List<PerCoreTurboRow>(coreHandles.Count);
            foreach (var c in coreHandles)
            {
                var cf = Read(c.HFreq);
                var cp = Read(c.HPerf);
                var cu = Read(c.HUtil);
                var ck = Read(c.HPark);
                var nom = double.IsFinite(cf) && cf > 0 ? cf : safeTotalFreq;
                var perf = double.IsFinite(cp) && cp >= 0 ? cp : 0;
                var util = double.IsFinite(cu) && cu >= 0 ? Math.Clamp(cu, 0, 250) : 0;
                var eff = nom * (perf / 100.0);
                var parked = double.IsFinite(ck) ? (ck >= 0.5 ? "Parked" : "Active") : "Unknown";
                rows.Add(new PerCoreTurboRow(
                    c.CoreId,
                    Math.Round(nom, 0),
                    Math.Round(perf, 1),
                    Math.Round(eff, 0),
                    Math.Round(util, 1),
                    parked,
                    perf > 101.0));
            }

            var throttle = safeTotalUtil > 75.0 && safeTotalPerf < 90.0 && safeTotalPerf > 0
                ? "Possible thermal/power throttling observed via PDH performance drop"
                : "No PDH performance drop detected";
            var activeTurboCount = rows.Count(r => r.TurboActive);
            var note = string.Create(CultureInfo.InvariantCulture,
                $"PDH sampled {rows.Count} logical core(s) non-elevated: {activeTurboCount} in boost (>101%), total effective {totalEffective:F0} MHz ({safeTotalPerf:F1}% of {safeTotalFreq:F0} MHz base).");

            return new CpuTurboPdhSnapshot(
                DateTimeOffset.UtcNow,
                Math.Round(safeTotalFreq, 0),
                Math.Round(safeTotalPerf, 1),
                Math.Round(totalEffective, 0),
                Math.Round(safeTotalUtil, 1),
                throttle,
                rows.AsReadOnly(),
                note);
        }
        finally
        {
            _ = PdhCloseQuery(query);
        }
    }, token);

    public static IReadOnlyList<Fact> ToFacts(CpuTurboPdhSnapshot snap)
    {
        var list = new List<Fact>
        {
            new("Per-core PDH turbo summary", snap.Note, "Win32 PDH (PdhAddEnglishCounterW)", snap.Cores.Count > 0 ? "Measured" : "Unavailable", snap.Cores.Count > 0 ? "Available" : "Unavailable"),
            new("PDH effective clock (Total)", snap.TotalNominalMHz > 0
                ? string.Create(CultureInfo.InvariantCulture, $"{snap.TotalEffectiveMHz:F0} MHz ({snap.TotalPerfPercent:F1}% perf · {snap.TotalNominalMHz:F0} MHz nominal · {snap.TotalUtilityPercent:F1}% utility)")
                : "Unavailable",
                @"\Processor Information(_Total)", snap.TotalNominalMHz > 0 ? "Measured" : "Unavailable", snap.TotalNominalMHz > 0 ? "Available" : "Unavailable"),
            new("Throttle heuristic indicator", snap.ThrottleIndicator, "PDH utility vs % performance", "Derived", snap.Cores.Count > 0 ? "Available" : "Unavailable")
        };
        foreach (var core in snap.Cores.Take(16))
        {
            list.Add(new($"Core {core.CoreId} (PDH)",
                string.Create(CultureInfo.InvariantCulture, $"{core.EffectiveMHz:F0} MHz ({core.PerfPercent:F1}%) · Util {core.UtilityPercent:F1}% · {core.ParkingStatus}{(core.TurboActive ? " · BOOST" : "")}"),
                $@"\Processor Information({core.CoreId})",
                "Measured",
                "Available"));
        }
        return list;
    }
}
