using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace HyperBoostX.Core;

public interface IExternalToolAdapter
{
    string ToolId { get; }
    bool Supports(string toolId);
    IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes);
}

public static class ExternalToolAdapterRegistry
{
    private static readonly IExternalToolAdapter[] Adapters =
    [
        new PresentMonAdapter(),
        new CapFrameXAdapter(),
        new OcatAdapter(),
        new FrameViewAdapter(),
        new MsiAfterburnerAdapter(),
        new HWiNFOAdapter(),
        new CpuZAdapter(),
        new GpuZAdapter(),
        new CrystalDiskInfoAdapter(),
        new FanControlAdapter(),
        new AutorunsAdapter(),
        new ProcessExplorerAdapter(),
        new TaskManagerAdapter(),
        new WprAdapter(),
        new LatencyMonAdapter(),
        new StorageScannerAdapter(),
        new MemTest86Adapter(),
        new OcctAdapter()
    ];

    public static IExternalToolAdapter For(string toolId) =>
        Adapters.FirstOrDefault(adapter => adapter.Supports(toolId))
        ?? throw new HbxException($"HBX-TOOL-0007: No evidence adapter registered for '{toolId}'.");

    public static (AdapterCoverageStatus Coverage, string AdapterName) CoverageFor(string toolId, string licenseStatus)
    {
        var adapter = Adapters.FirstOrDefault(a => a.Supports(toolId));
        if (adapter is null) return (AdapterCoverageStatus.DetectionOnly, "None");
        if (string.Equals(licenseStatus, "License Required", StringComparison.OrdinalIgnoreCase))
            return (AdapterCoverageStatus.LicenseBlocked, adapter.GetType().Name);
        return (AdapterCoverageStatus.AdapterAvailable, adapter.GetType().Name);
    }
}

internal static class AdapterParsingHelpers
{
    public static string ReadUtf8(byte[] rawBytes) => Encoding.UTF8.GetString(rawBytes);

    public static string[] ReadNonEmptyLines(byte[] rawBytes, string label = "Evidence file")
    {
        var text = ReadUtf8(rawBytes);
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) throw new HbxException($"HBX-TOOL-0008: {label} is empty.");
        return lines;
    }

    public static string[] SplitCsvLine(string line) => line.Split(',').Select(value => value.Trim().Trim('"')).ToArray();

    public static string NormalizeHeader(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    public static bool TryParseDouble(string text, out double value) =>
        double.TryParse(text.Trim().Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    public static IReadOnlyList<Fact> SummarizeJson(byte[] rawBytes, string sourceName)
    {
        using var document = JsonDocument.Parse(ReadUtf8(rawBytes));
        var facts = new List<Fact>
        {
            new("JSON root", document.RootElement.ValueKind.ToString(), sourceName, "Measured", "Available")
        };
        if (document.RootElement.ValueKind == JsonValueKind.Object)
        {
            var keys = document.RootElement.EnumerateObject().Select(p => p.Name).Take(20).ToArray();
            facts.Add(new("JSON top-level keys", keys.Length == 0 ? "(empty)" : string.Join(", ", keys), sourceName, "Direct", "Available"));
        }
        else if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            facts.Add(new("JSON array items", document.RootElement.GetArrayLength().ToString("N0"), sourceName, "Measured", "Available"));
        }
        return facts;
    }

    public static IReadOnlyList<Fact> SummarizeEtlMetadata(byte[] rawBytes, string sourceName)
    {
        var size = rawBytes.LongLength;
        if (size == 0) throw new HbxException("HBX-TOOL-0008: ETL trace file is empty.");
        var magic = size >= 4 ? Convert.ToHexString(rawBytes, 0, 4) : Convert.ToHexString(rawBytes);
        var lower = sourceName.ToLowerInvariant();
        var focus = lower.Contains("boot") ? "Boot / Startup trace"
            : lower.Contains("gpu") || lower.Contains("frame") ? "GPU / Frame-time trace"
            : lower.Contains("dpc") || lower.Contains("isr") || lower.Contains("audio") ? "DPC / ISR latency trace"
            : "General Windows ETW trace";
        return
        [
            new("ETL header prefix", $"0x{magic} ({size:N0} bytes · {size / 1048576d:F2} MiB)", sourceName, "Direct", "Available"),
            new("Trace category hint", focus, sourceName, "Derived", "Available"),
            new("ETL import", "Metadata and SHA-256 recorded. Open with Windows Performance Analyzer (wpa.exe) for deep ETW event decoding.", "WprAdapter", "Guidance", "Limited")
        ];
    }

    public static double? AverageColumn(string[] lines, int colIndex, double min = double.NegativeInfinity, double max = double.PositiveInfinity)
    {
        if (colIndex < 0) return null;
        double sum = 0; var count = 0;
        for (var i = 1; i < lines.Length; i++)
        {
            var fields = SplitCsvLine(lines[i]);
            if (colIndex < fields.Length && TryParseDouble(fields[colIndex], out var v) && v >= min && v <= max)
            {
                sum += v;
                count++;
            }
        }
        return count > 0 ? sum / count : null;
    }

    public static double? MaxColumn(string[] lines, int colIndex, double min = double.NegativeInfinity, double max = double.PositiveInfinity)
    {
        if (colIndex < 0) return null;
        double? best = null;
        for (var i = 1; i < lines.Length; i++)
        {
            var fields = SplitCsvLine(lines[i]);
            if (colIndex < fields.Length && TryParseDouble(fields[colIndex], out var v) && v >= min && v <= max)
                best = best is null ? v : Math.Max(best.Value, v);
        }
        return best;
    }

    public static double? PercentileColumn(string[] lines, int colIndex, double percentile, double min = double.NegativeInfinity, double max = double.PositiveInfinity)
    {
        if (colIndex < 0) return null;
        var values = new List<double>();
        for (var i = 1; i < lines.Length; i++)
        {
            var fields = SplitCsvLine(lines[i]);
            if (colIndex < fields.Length && TryParseDouble(fields[colIndex], out var v) && v >= min && v <= max)
                values.Add(v);
        }
        if (values.Count == 0) return null;
        values.Sort();
        var pos = (values.Count - 1) * percentile;
        var lo = (int)Math.Floor(pos);
        var hi = (int)Math.Ceiling(pos);
        return lo == hi ? values[lo] : values[lo] + (values[hi] - values[lo]) * (pos - lo);
    }

    public static string? MatchFirstLineValue(string[] lines, params string[] prefixes)
    {
        foreach (var line in lines)
        {
            foreach (var prefix in prefixes)
            {
                var idx = line.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) continue;
                var rest = line[(idx + prefix.Length)..].TrimStart(' ', '\t', ':', '=');
                if (!string.IsNullOrWhiteSpace(rest)) return rest.Trim();
            }
        }
        return null;
    }

    public static string StripHtml(string html)
    {
        var noScripts = Regex.Replace(html, @"<(script|style)[^>]*>.*?</\1>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var text = Regex.Replace(noScripts, @"<[^>]+>", "\n");
        return System.Net.WebUtility.HtmlDecode(text);
    }
}

public sealed class PresentMonAdapter : IExternalToolAdapter
{
    public string ToolId => "presentmon";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        if (format == "ETL metadata") return AdapterParsingHelpers.SummarizeEtlMetadata(rawBytes, sourceName);
        if (format != "CSV") throw new HbxException($"HBX-TOOL-0005: Unsupported format '{format}' for PresentMon.");

        var text = AdapterParsingHelpers.ReadUtf8(rawBytes);
        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "PresentMon CSV");
        var facts = new List<Fact> { new("Rows", Math.Max(0, lines.Length - 1).ToString("N0"), "CSV parser", "Measured", "Available") };
        facts.AddRange(FrameTimeAnalysis.AnalyzeCsv(text, sourceName).Facts);

        if (lines.Length > 1)
        {
            var headers = AdapterParsingHelpers.SplitCsvLine(lines[0]).Select(AdapterParsingHelpers.NormalizeHeader).ToArray();
            var dispIdx = Array.FindIndex(headers, h => h is "msuntildisplayed" or "msclicktophoton");
            var presentApiIdx = Array.FindIndex(headers, h => h == "msinpresentapi");
            var dispAvg = AdapterParsingHelpers.AverageColumn(lines, dispIdx, 0, 60_000);
            var dispP95 = AdapterParsingHelpers.PercentileColumn(lines, dispIdx, 0.95, 0, 60_000);
            if (dispAvg is {} d && dispP95 is {} p95)
                facts.Add(new("Display latency", $"mean {d:F2} ms · P95 {p95:F2} ms", sourceName, "Calculated", "Available"));
            var apiAvg = AdapterParsingHelpers.AverageColumn(lines, presentApiIdx, 0, 60_000);
            if (apiAvg is {} a)
                facts.Add(new("Present API duration", $"mean {a:F2} ms", sourceName, "Calculated", "Available"));

            var appIdx = Array.FindIndex(headers, h => h == "application");
            if (appIdx >= 0)
            {
                var firstRow = AdapterParsingHelpers.SplitCsvLine(lines[1]);
                if (appIdx < firstRow.Length && !string.IsNullOrWhiteSpace(firstRow[appIdx]))
                    facts.Add(new("Captured application", firstRow[appIdx], sourceName, "Direct", "Available"));
            }
        }
        return facts;
    }
}

public sealed class CapFrameXAdapter : IExternalToolAdapter
{
    public string ToolId => "capframex";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        if (format == "CSV")
        {
            var text = AdapterParsingHelpers.ReadUtf8(rawBytes);
            var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "CapFrameX CSV");
            var facts = new List<Fact> { new("Rows", Math.Max(0, lines.Length - 1).ToString("N0"), "CSV parser", "Measured", "Available") };
            facts.AddRange(FrameTimeAnalysis.AnalyzeCsv(text, sourceName).Facts);
            return facts;
        }
        if (format == "JSON")
        {
            using var doc = JsonDocument.Parse(AdapterParsingHelpers.ReadUtf8(rawBytes));
            var facts = new List<Fact>();
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new HbxException("HBX-TOOL-0009: CapFrameX JSON root must be an object.");

            if (root.TryGetProperty("Info", out var info) && info.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in new[] { "GameName", "ProcessName", "GPU", "CPU", "Processor", "OS" })
                    if (info.TryGetProperty(prop, out var val) && val.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(val.GetString()))
                        facts.Add(new($"CapFrameX · {prop}", val.GetString()!, sourceName, "Direct", "Available"));
            }

            if (root.TryGetProperty("Runs", out var runs) && runs.ValueKind == JsonValueKind.Array)
            {
                var frameTimes = new List<double>();
                foreach (var run in runs.EnumerateArray())
                {
                    if (run.ValueKind == JsonValueKind.Object &&
                        run.TryGetProperty("CaptureData", out var captureData) &&
                        captureData.ValueKind == JsonValueKind.Object &&
                        captureData.TryGetProperty("MsBetweenPresents", out var msArray) &&
                        msArray.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in msArray.EnumerateArray())
                        {
                            if (item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out var ms) && ms > 0 && ms <= 60_000)
                                frameTimes.Add(ms);
                            if (frameTimes.Count >= FrameTimeAnalysis.MaximumRows) break;
                        }
                    }
                }
                if (frameTimes.Count >= 10)
                {
                    var csv = "frametime_ms\n" + string.Join('\n', frameTimes.Select(v => v.ToString(CultureInfo.InvariantCulture)));
                    facts.AddRange(FrameTimeAnalysis.AnalyzeCsv(csv, sourceName).Facts);
                    return facts;
                }
            }
            if (facts.Count == 0) facts.AddRange(AdapterParsingHelpers.SummarizeJson(rawBytes, sourceName));
            return facts;
        }
        throw new HbxException($"HBX-TOOL-0005: Unsupported format '{format}' for CapFrameX.");
    }
}

public sealed class OcatAdapter : IExternalToolAdapter
{
    public string ToolId => "ocat";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        if (format == "JSON") return AdapterParsingHelpers.SummarizeJson(rawBytes, sourceName);
        if (format != "CSV") throw new HbxException($"HBX-TOOL-0005: Unsupported format '{format}' for AMD OCAT.");

        var text = AdapterParsingHelpers.ReadUtf8(rawBytes);
        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "OCAT CSV");
        var facts = new List<Fact> { new("Rows", Math.Max(0, lines.Length - 1).ToString("N0"), "CSV parser", "Measured", "Available") };
        facts.AddRange(FrameTimeAnalysis.AnalyzeCsv(text, sourceName).Facts);

        if (lines.Length > 1)
        {
            var headers = AdapterParsingHelpers.SplitCsvLine(lines[0]).Select(AdapterParsingHelpers.NormalizeHeader).ToArray();
            var runtimeIdx = Array.FindIndex(headers, h => h == "runtime");
            if (runtimeIdx >= 0)
            {
                var firstRow = AdapterParsingHelpers.SplitCsvLine(lines[1]);
                if (runtimeIdx < firstRow.Length && !string.IsNullOrWhiteSpace(firstRow[runtimeIdx]))
                    facts.Add(new("Graphics runtime", firstRow[runtimeIdx], sourceName, "Direct", "Available"));
            }
        }
        return facts;
    }
}

public sealed class FrameViewAdapter : IExternalToolAdapter
{
    public string ToolId => "frameview";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        if (format == "JSON") return AdapterParsingHelpers.SummarizeJson(rawBytes, sourceName);
        if (format != "CSV") throw new HbxException($"HBX-TOOL-0005: Unsupported format '{format}' for NVIDIA FrameView.");

        var text = AdapterParsingHelpers.ReadUtf8(rawBytes);
        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "FrameView CSV");
        var facts = new List<Fact> { new("Rows", Math.Max(0, lines.Length - 1).ToString("N0"), "CSV parser", "Measured", "Available") };
        var frameReport = FrameTimeAnalysis.AnalyzeCsv(text, sourceName);
        facts.AddRange(frameReport.Facts);

        if (lines.Length > 1)
        {
            var headers = AdapterParsingHelpers.SplitCsvLine(lines[0]).Select(AdapterParsingHelpers.NormalizeHeader).ToArray();
            var powerIdx = Array.FindIndex(headers, h => h is "nvpwrw" or "pcatpowertotalw" or "amdpwrw" or "gpupowerw");
            var latencyIdx = Array.FindIndex(headers, h => h is "msrenderpresentlatency" or "mspclatency" or "mspclatencyms");
            var avgPower = AdapterParsingHelpers.AverageColumn(lines, powerIdx, 0.1, 2000);
            if (avgPower is {} watts)
            {
                facts.Add(new("Average power (W)", watts.ToString("F2", CultureInfo.InvariantCulture), sourceName, "Calculated", "Available"));
                var fpsText = frameReport.Facts.FirstOrDefault(f => f.Name == "Average FPS")?.Value;
                if (fpsText is not null && AdapterParsingHelpers.TryParseDouble(fpsText, out var avgFps) && watts > 0)
                    facts.Add(new("Performance per watt (FPS/W)", (avgFps / watts).ToString("F3", CultureInfo.InvariantCulture), sourceName, "Calculated", "Available"));
            }
            var avgLat = AdapterParsingHelpers.AverageColumn(lines, latencyIdx, 0, 60_000);
            if (avgLat is {} lat)
                facts.Add(new("Render/PC latency", $"mean {lat:F2} ms", sourceName, "Calculated", "Available"));
        }
        return facts;
    }
}

public sealed class MsiAfterburnerAdapter : IExternalToolAdapter
{
    public string ToolId => "msi-afterburner";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "MSI Afterburner log");
        var facts = new List<Fact>
        {
            new("Afterburner safety policy", "Read-only monitoring log import; HyperBoostX never injects RTSS or modifies GPU clocks, power limits, or voltages.", "MsiAfterburnerAdapter", "Guidance", "Available")
        };

        // HML files contain a header line prefixed with "02," listing sensor names and data lines prefixed with "80,"
        var headerLineIndex = Array.FindIndex(lines, l =>
            l.Contains("Framerate", StringComparison.OrdinalIgnoreCase) ||
            l.Contains("Frametime", StringComparison.OrdinalIgnoreCase) ||
            l.Contains("GPU usage", StringComparison.OrdinalIgnoreCase) ||
            l.Contains("GPU temperature", StringComparison.OrdinalIgnoreCase));

        if (headerLineIndex >= 0 && headerLineIndex < lines.Length - 1)
        {
            var dataLines = lines[(headerLineIndex + 1)..]
                .Where(l => !l.StartsWith("00,", StringComparison.Ordinal) && !l.StartsWith("01,", StringComparison.Ordinal) && !l.StartsWith("03,", StringComparison.Ordinal))
                .ToArray();
            var normalizedTable = new[] { lines[headerLineIndex] }.Concat(dataLines).ToArray();
            var headers = AdapterParsingHelpers.SplitCsvLine(lines[headerLineIndex]).Select(AdapterParsingHelpers.NormalizeHeader).ToArray();

            var fpsIdx = Array.FindIndex(headers, h => h is "framerate" or "fps");
            var ftIdx = Array.FindIndex(headers, h => h is "frametime" or "frametimems");
            var gpuLoadIdx = Array.FindIndex(headers, h => h is "gpuusage" or "gpuload");
            var gpuTempIdx = Array.FindIndex(headers, h => h is "gputemperature" or "gputemp");
            var cpuLoadIdx = Array.FindIndex(headers, h => h is "cpuusage" or "cpuload");

            facts.Add(new("Telemetry samples", dataLines.Length.ToString("N0"), sourceName, "Measured", "Available"));
            if (AdapterParsingHelpers.AverageColumn(normalizedTable, fpsIdx, 0.1, 2000) is {} fps)
                facts.Add(new("Average FPS", fps.ToString("F2", CultureInfo.InvariantCulture), sourceName, "Calculated", "Available"));
            if (AdapterParsingHelpers.AverageColumn(normalizedTable, ftIdx, 0.1, 60_000) is {} ft)
                facts.Add(new("Average frametime", string.Create(CultureInfo.InvariantCulture, $"{ft:F2} ms"), sourceName, "Calculated", "Available"));
            if (AdapterParsingHelpers.AverageColumn(normalizedTable, gpuLoadIdx, 0, 100) is {} gLoad)
                facts.Add(new("GPU load", string.Create(CultureInfo.InvariantCulture, $"mean {gLoad:F1}%"), sourceName, "Calculated", "Available"));
            if (AdapterParsingHelpers.AverageColumn(normalizedTable, gpuTempIdx, 0, 130) is {} gTemp &&
                AdapterParsingHelpers.MaxColumn(normalizedTable, gpuTempIdx, 0, 130) is {} gMax)
                facts.Add(new("GPU temperature", string.Create(CultureInfo.InvariantCulture, $"mean {gTemp:F1} °C · max {gMax:F1} °C"), sourceName, "Calculated", "Available"));
            if (AdapterParsingHelpers.AverageColumn(normalizedTable, cpuLoadIdx, 0, 100) is {} cLoad)
                facts.Add(new("CPU load", string.Create(CultureInfo.InvariantCulture, $"mean {cLoad:F1}%"), sourceName, "Calculated", "Available"));
            return facts;
        }

        facts.Add(new("Log lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available"));
        return facts;
    }
}

public sealed class HWiNFOAdapter : IExternalToolAdapter
{
    public string ToolId => "hwinfo-sdk";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var facts = new List<Fact>
        {
            new("HWiNFO SDK license", "License Required — HyperBoostX does not bundle HWiNFO SDK; only user-exported read-only reports are parsed.", "ExternalToolPolicy", "Guidance", "Available")
        };
        if (format == "JSON")
        {
            facts.AddRange(AdapterParsingHelpers.SummarizeJson(rawBytes, sourceName));
            return facts;
        }
        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "HWiNFO report");
        if (format == "CSV" && lines.Length >= 2)
        {
            var headers = AdapterParsingHelpers.SplitCsvLine(lines[0]);
            facts.Add(new("Sensor columns", headers.Length.ToString("N0"), sourceName, "Measured", "Available"));
            facts.Add(new("Sensor samples", (lines.Length - 1).ToString("N0"), sourceName, "Measured", "Available"));
            var captured = 0;
            for (var c = 0; c < headers.Length && captured < 12; c++)
            {
                var h = headers[c];
                if (h.Length == 0 || h.Equals("Date", StringComparison.OrdinalIgnoreCase) || h.Equals("Time", StringComparison.OrdinalIgnoreCase)) continue;
                var avg = AdapterParsingHelpers.AverageColumn(lines, c);
                if (avg is {} mean)
                {
                    facts.Add(new($"Sensor · {h}", string.Create(CultureInfo.InvariantCulture, $"mean {mean:F2}"), sourceName, "Calculated", "Available"));
                    captured++;
                }
            }
        }
        else
        {
            facts.Add(new("Text lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available"));
        }
        return facts;
    }
}

public sealed class CpuZAdapter : IExternalToolAdapter
{
    public string ToolId => "cpu-z";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var raw = AdapterParsingHelpers.ReadUtf8(rawBytes);
        var text = format == "HTML" ? AdapterParsingHelpers.StripHtml(raw) : raw;
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) throw new HbxException("HBX-TOOL-0008: CPU-Z report is empty.");

        var facts = new List<Fact> { new("Report lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available") };
        if (format == "HTML")
        {
            var titleMatch = Regex.Match(raw, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (titleMatch.Success)
                facts.Add(new("HTML title", Regex.Replace(titleMatch.Groups[1].Value, @"\s+", " ").Trim(), sourceName, "Direct", "Available"));
        }
        void AddIfFound(string label, params string[] keys)
        {
            var val = AdapterParsingHelpers.MatchFirstLineValue(lines, keys);
            if (!string.IsNullOrWhiteSpace(val)) facts.Add(new($"CPU-Z · {label}", val, sourceName, "Direct", "Available"));
        }
        AddIfFound("Processor", "Specification", "Name");
        var rawName = AdapterParsingHelpers.MatchFirstLineValue(lines, "Name");
        if (!string.IsNullOrWhiteSpace(rawName)) facts.Add(new("Name", rawName, sourceName, "Direct", "Available"));
        AddIfFound("Cores / Threads", "Number of cores", "Cores");
        AddIfFound("Motherboard", "Mainboard Model", "Model");
        AddIfFound("Chipset", "Northbridge", "Chipset");
        AddIfFound("Memory type", "Memory Type");
        AddIfFound("Memory size", "Memory Size");
        AddIfFound("DRAM frequency", "DRAM Frequency", "Memory Frequency");
        AddIfFound("CAS latency", "CAS# latency (CL)", "CL");
        AddIfFound("L3 cache", "L3 cache", "Level 3");
        return facts;
    }
}

public sealed class GpuZAdapter : IExternalToolAdapter
{
    public string ToolId => "gpu-z";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "GPU-Z report");
        var facts = new List<Fact>();
        if (format == "CSV" || lines[0].Contains(','))
        {
            var headers = AdapterParsingHelpers.SplitCsvLine(lines[0]).Select(AdapterParsingHelpers.NormalizeHeader).ToArray();
            facts.Add(new("GPU-Z samples", Math.Max(0, lines.Length - 1).ToString("N0"), sourceName, "Measured", "Available"));
            var clkIdx = Array.FindIndex(headers, h => h.Contains("gpuclock"));
            var tempIdx = Array.FindIndex(headers, h => h.Contains("gputemperature"));
            var loadIdx = Array.FindIndex(headers, h => h.Contains("gpuload"));
            var vramIdx = Array.FindIndex(headers, h => h.Contains("memoryused"));
            var pwrIdx = Array.FindIndex(headers, h => h.Contains("boardpowerdraw"));
            if (AdapterParsingHelpers.AverageColumn(lines, clkIdx, 1, 10_000) is {} clk)
                facts.Add(new("GPU-Z · GPU clock", string.Create(CultureInfo.InvariantCulture, $"mean {clk:F0} MHz"), sourceName, "Calculated", "Available"));
            if (AdapterParsingHelpers.AverageColumn(lines, tempIdx, 0, 130) is {} temp && AdapterParsingHelpers.MaxColumn(lines, tempIdx, 0, 130) is {} maxT)
                facts.Add(new("GPU-Z · GPU temperature", string.Create(CultureInfo.InvariantCulture, $"mean {temp:F1} °C · max {maxT:F1} °C"), sourceName, "Calculated", "Available"));
            if (AdapterParsingHelpers.AverageColumn(lines, loadIdx, 0, 100) is {} load)
                facts.Add(new("GPU-Z · GPU load", string.Create(CultureInfo.InvariantCulture, $"mean {load:F1}%"), sourceName, "Calculated", "Available"));
            if (AdapterParsingHelpers.MaxColumn(lines, vramIdx, 0, 262_144) is {} vram)
                facts.Add(new("GPU-Z · Peak VRAM used", string.Create(CultureInfo.InvariantCulture, $"{vram:F0} MB"), sourceName, "Calculated", "Available"));
            if (AdapterParsingHelpers.AverageColumn(lines, pwrIdx, 0, 2000) is {} pwr)
                facts.Add(new("GPU-Z · Board power", string.Create(CultureInfo.InvariantCulture, $"mean {pwr:F1} W"), sourceName, "Calculated", "Available"));
            return facts;
        }

        facts.Add(new("Report lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available"));
        foreach (var (label, keys) in new (string, string[])[]
        {
            ("GPU", ["Name", "GPU"]),
            ("BIOS version", ["BIOS Version"]),
            ("Driver version", ["Driver Version"]),
            ("Memory size", ["Memory Size"]),
            ("Bus interface", ["Bus Interface"])
        })
        {
            var val = AdapterParsingHelpers.MatchFirstLineValue(lines, keys);
            if (!string.IsNullOrWhiteSpace(val)) facts.Add(new($"GPU-Z · {label}", val, sourceName, "Direct", "Available"));
        }
        return facts;
    }
}

public sealed class CrystalDiskInfoAdapter : IExternalToolAdapter
{
    public string ToolId => "crystaldiskinfo";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "CrystalDiskInfo report");
        var facts = new List<Fact> { new("Report lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available") };
        foreach (var (label, keys) in new (string, string[])[]
        {
            ("Drive model", ["Model"]),
            ("Interface", ["Interface"]),
            ("Health status", ["Health Status"]),
            ("Temperature", ["Temperature"]),
            ("Power on hours", ["Power On Hours"]),
            ("Reallocated sectors", ["Reallocated Sectors Count"]),
            ("Percentage used / wear", ["Percentage Used", "Available Spare"])
        })
        {
            var val = AdapterParsingHelpers.MatchFirstLineValue(lines, keys);
            if (!string.IsNullOrWhiteSpace(val)) facts.Add(new($"CrystalDiskInfo · {label}", val, sourceName, "Direct", "Available"));
        }
        return facts;
    }
}

public sealed class OcctAdapter : IExternalToolAdapter
{
    public string ToolId => "occt";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        if (format == "JSON")
        {
            using var doc = JsonDocument.Parse(AdapterParsingHelpers.ReadUtf8(rawBytes));
            var facts = new List<Fact>();
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in new[] { "TestType", "Test", "Duration", "Errors", "ErrorCount", "Result", "Status", "MaxTemperature" })
                    if (doc.RootElement.TryGetProperty(prop, out var val))
                        facts.Add(new($"OCCT · {prop}", val.ToString(), sourceName, "Direct", "Available"));
            }
            if (facts.Count == 0) facts.AddRange(AdapterParsingHelpers.SummarizeJson(rawBytes, sourceName));
            return facts;
        }
        var raw = AdapterParsingHelpers.ReadUtf8(rawBytes);
        var text = format == "HTML" ? AdapterParsingHelpers.StripHtml(raw) : raw;
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) throw new HbxException("HBX-TOOL-0008: OCCT report is empty.");
        var outFacts = new List<Fact> { new("OCCT lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available") };
        foreach (var (label, keys) in new (string, string[])[]
        {
            ("Test type", ["Test Type", "Test"]),
            ("Duration", ["Duration"]),
            ("Errors", ["Errors", "Error Count"]),
            ("Max temperature", ["Max Temperature", "CPU Package", "Temperature"]),
            ("Stability result", ["Result", "Status"])
        })
        {
            var val = AdapterParsingHelpers.MatchFirstLineValue(lines, keys);
            if (!string.IsNullOrWhiteSpace(val)) outFacts.Add(new($"OCCT · {label}", val, sourceName, "Direct", "Available"));
        }
        return outFacts;
    }
}

public sealed class LatencyMonAdapter : IExternalToolAdapter
{
    public string ToolId => "latencymon";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var raw = AdapterParsingHelpers.ReadUtf8(rawBytes);
        var text = format == "HTML" ? AdapterParsingHelpers.StripHtml(raw) : raw;
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) throw new HbxException("HBX-TOOL-0008: LatencyMon report is empty.");
        var facts = new List<Fact> { new("Report lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available") };
        if (format == "HTML")
        {
            var titleMatch = Regex.Match(raw, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (titleMatch.Success)
                facts.Add(new("HTML title", Regex.Replace(titleMatch.Groups[1].Value, @"\s+", " ").Trim(), sourceName, "Direct", "Available"));
        }
        foreach (var (label, keys) in new (string, string[])[]
        {
            ("Highest ISR execution", ["Highest ISR routine execution time", "Highest ISR"]),
            ("Highest DPC execution", ["Highest DPC routine execution time", "Highest DPC"]),
            ("Highest offender driver", ["Driver with highest DPC", "Highest reported DPC routine", "Offender driver"]),
            ("Hard pagefaults", ["Hard pagefault count", "Highest hard pagefault"]),
            ("Conclusion", ["CONCLUSION", "Your system appears"])
        })
        {
            var val = AdapterParsingHelpers.MatchFirstLineValue(lines, keys);
            if (!string.IsNullOrWhiteSpace(val)) facts.Add(new($"LatencyMon · {label}", val, sourceName, "Direct", "Available"));
        }
        return facts;
    }
}

public sealed class StorageScannerAdapter : IExternalToolAdapter
{
    private static readonly HashSet<string> Ids = new(StringComparer.OrdinalIgnoreCase) { "wiztree", "treesize", "everything" };
    public string ToolId => "storage-scanner";
    public bool Supports(string toolId) => Ids.Contains(toolId);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, $"{toolId} export");
        var facts = new List<Fact>
        {
            new("Deletion policy", "Read-only storage evidence import; HyperBoostX never deletes files from imported lists.", "StorageScannerAdapter", "Guidance", "Available")
        };

        if (format == "XML")
        {
            var doc = XDocument.Parse(AdapterParsingHelpers.ReadUtf8(rawBytes), LoadOptions.None);
            facts.Add(new("XML root element", doc.Root?.Name.LocalName ?? "None", sourceName, "Direct", "Available"));
            facts.Add(new("Scanned entries", doc.Descendants().Count().ToString("N0"), sourceName, "Measured", "Available"));
            return facts;
        }

        if (format == "CSV" && lines.Length >= 2)
        {
            var headers = AdapterParsingHelpers.SplitCsvLine(lines[0]).Select(AdapterParsingHelpers.NormalizeHeader).ToArray();
            var sizeIdx = Array.FindIndex(headers, h => h is "size" or "filesize" or "allocated" or "bytes");
            var nameIdx = Array.FindIndex(headers, h => h is "filename" or "name" or "path" or "fullpath");
            long totalBytes = 0;
            var largest = new List<(string Name, long Size)>();
            for (var i = 1; i < lines.Length; i++)
            {
                var row = AdapterParsingHelpers.SplitCsvLine(lines[i]);
                long size = 0;
                if (sizeIdx >= 0 && sizeIdx < row.Length && long.TryParse(row[sizeIdx].Replace(",", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
                {
                    size = parsed;
                    totalBytes += size;
                }
                var label = nameIdx >= 0 && nameIdx < row.Length ? Path.GetFileName(row[nameIdx]) : $"Row {i}";
                if (size > 0) largest.Add((label, size));
            }
            facts.Add(new("Entries scanned", (lines.Length - 1).ToString("N0"), sourceName, "Measured", "Available"));
            if (totalBytes > 0)
                facts.Add(new("Total reported size", $"{totalBytes / 1048576d:F2} MiB ({totalBytes:N0} bytes)", sourceName, "Calculated", "Available"));
            if (largest.Count > 0)
            {
                var top = largest.OrderByDescending(x => x.Size).Take(5).Select(x => $"{x.Name} ({x.Size / 1048576d:F1} MiB)");
                facts.Add(new("Largest items", string.Join("; ", top), sourceName, "Derived", "Available"));
            }
            return facts;
        }

        facts.Add(new("Listed entries", lines.Length.ToString("N0"), sourceName, "Measured", "Available"));
        return facts;
    }
}

public sealed class FanControlAdapter : IExternalToolAdapter
{
    public string ToolId => "fancontrol";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var facts = new List<Fact>
        {
            new("Cooling safety policy", "Strictly read-only FanControl visibility; HyperBoostX never alters fan curves, pump speeds, or cooling services.", "FanControlAdapter", "Guidance", "Available")
        };

        if (format == "JSON")
        {
            using var doc = JsonDocument.Parse(AdapterParsingHelpers.ReadUtf8(rawBytes));
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("Main", out var main) && main.ValueKind == JsonValueKind.Object)
                {
                    if (main.TryGetProperty("Controls", out var controls) && controls.ValueKind == JsonValueKind.Array)
                        facts.Add(new("Fan controls configured", controls.GetArrayLength().ToString("N0"), sourceName, "Measured", "Available"));
                    if (main.TryGetProperty("FanCurves", out var curves) && curves.ValueKind == JsonValueKind.Array)
                        facts.Add(new("Fan curves configured", curves.GetArrayLength().ToString("N0"), sourceName, "Measured", "Available"));
                    if (main.TryGetProperty("CustomSensors", out var sensors) && sensors.ValueKind == JsonValueKind.Array)
                        facts.Add(new("Custom sensors", sensors.GetArrayLength().ToString("N0"), sourceName, "Measured", "Available"));
                }
                else
                {
                    facts.AddRange(AdapterParsingHelpers.SummarizeJson(rawBytes, sourceName));
                }
            }
            return facts;
        }

        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "FanControl CSV");
        var headers = AdapterParsingHelpers.SplitCsvLine(lines[0]);
        facts.Add(new("Fan/sensor columns", headers.Length.ToString("N0"), sourceName, "Measured", "Available"));
        facts.Add(new("Samples", Math.Max(0, lines.Length - 1).ToString("N0"), sourceName, "Measured", "Available"));
        return facts;
    }
}

public sealed class MemTest86Adapter : IExternalToolAdapter
{
    public string ToolId => "memtest86";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var raw = AdapterParsingHelpers.ReadUtf8(rawBytes);
        var text = format == "HTML" ? AdapterParsingHelpers.StripHtml(raw) : raw;
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) throw new HbxException("HBX-TOOL-0008: MemTest86 report is empty.");

        var facts = new List<Fact> { new("Report lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available") };
        if (format == "HTML")
        {
            var titleMatch = Regex.Match(raw, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (titleMatch.Success)
                facts.Add(new("HTML title", Regex.Replace(titleMatch.Groups[1].Value, @"\s+", " ").Trim(), sourceName, "Direct", "Available"));
        }
        foreach (var (label, keys) in new (string, string[])[]
        {
            ("Result", ["Result"]),
            ("Passes completed", ["Passes", "Pass"]),
            ("Errors detected", ["Errors", "Total Errors"]),
            ("Tested memory", ["RAM", "Memory Range", "Tested Memory"])
        })
        {
            var val = AdapterParsingHelpers.MatchFirstLineValue(lines, keys);
            if (!string.IsNullOrWhiteSpace(val)) facts.Add(new($"MemTest86 · {label}", val, sourceName, "Direct", "Available"));
        }
        return facts;
    }
}

public sealed class TaskManagerAdapter : IExternalToolAdapter
{
    public string ToolId => "windows-task-manager";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "Task Manager snapshot");
        var facts = new List<Fact>
        {
            new("Cross-check scope", "Read-only Task Manager process snapshot import for comparison with HyperBoostX Process & Task Manager.", "TaskManagerAdapter", "Guidance", "Available")
        };

        if (format == "CSV" && lines.Length >= 2)
        {
            var headers = AdapterParsingHelpers.SplitCsvLine(lines[0]).Select(AdapterParsingHelpers.NormalizeHeader).ToArray();
            var nameIdx = Array.FindIndex(headers, h => h is "name" or "imagename" or "processname" or "process");
            var memIdx = Array.FindIndex(headers, h => h.Contains("mem") || h.Contains("workingset"));
            var cpuIdx = Array.FindIndex(headers, h => h.Contains("cpu"));
            facts.Add(new("Snapshot processes", (lines.Length - 1).ToString("N0"), sourceName, "Measured", "Available"));
            if (AdapterParsingHelpers.AverageColumn(lines, cpuIdx, 0, 100) is {} avgCpu)
                facts.Add(new("Average process CPU", $"{avgCpu:F2}%", sourceName, "Calculated", "Available"));
            if (nameIdx >= 0)
            {
                var names = lines.Skip(1).Select(l => AdapterParsingHelpers.SplitCsvLine(l)).Where(r => nameIdx < r.Length).Select(r => r[nameIdx]).Distinct(StringComparer.OrdinalIgnoreCase).Take(8);
                facts.Add(new("Sampled processes", string.Join(", ", names), sourceName, "Direct", "Available"));
            }
            if (memIdx >= 0 && AdapterParsingHelpers.MaxColumn(lines, memIdx, 0, 1_048_576_000) is {} maxMem)
                facts.Add(new("Peak reported memory field", maxMem.ToString("F1", CultureInfo.InvariantCulture), sourceName, "Calculated", "Available"));
            return facts;
        }

        facts.Add(new("Snapshot lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available"));
        return facts;
    }
}

public sealed class WprAdapter : IExternalToolAdapter
{
    public string ToolId => "wpr";
    public bool Supports(string toolId) => toolId.Equals("wpr", StringComparison.OrdinalIgnoreCase) || toolId.Equals("wpa", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        if (format != "ETL metadata") throw new HbxException($"HBX-TOOL-0005: WPR/WPA accepts ETL files only.");
        return AdapterParsingHelpers.SummarizeEtlMetadata(rawBytes, Path.GetFileName(fullPath));
    }
}

public sealed class AutorunsAdapter : IExternalToolAdapter
{
    public string ToolId => "autoruns";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "Autoruns report");

        if (format == "CSV")
        {
            var headers = AdapterParsingHelpers.SplitCsvLine(lines[0]).Select(AdapterParsingHelpers.NormalizeHeader).ToArray();
            var enabledIdx = Array.FindIndex(headers, h => h == "enabled");
            var signerIdx = Array.FindIndex(headers, h => h is "signer" or "publisher");
            var pathIdx = Array.FindIndex(headers, h => h is "imagepath" or "path");
            int enabled = 0, disabled = 0, unverified = 0, missing = 0;
            for (var i = 1; i < lines.Length; i++)
            {
                var row = AdapterParsingHelpers.SplitCsvLine(lines[i]);
                if (enabledIdx >= 0 && enabledIdx < row.Length)
                {
                    if (row[enabledIdx].Equals("enabled", StringComparison.OrdinalIgnoreCase)) enabled++;
                    else if (row[enabledIdx].Equals("disabled", StringComparison.OrdinalIgnoreCase)) disabled++;
                }
                if (signerIdx >= 0 && signerIdx < row.Length && (string.IsNullOrWhiteSpace(row[signerIdx]) || row[signerIdx].Contains("Not Verified", StringComparison.OrdinalIgnoreCase)))
                    unverified++;
                if (pathIdx >= 0 && pathIdx < row.Length && row[pathIdx].Contains("File not found", StringComparison.OrdinalIgnoreCase))
                    missing++;
            }
            return
            [
                new("Autoruns entries", Math.Max(0, lines.Length - 1).ToString("N0"), sourceName, "Measured", "Available"),
                new("Enabled / Disabled", $"{enabled} enabled · {disabled} disabled", sourceName, "Calculated", "Available"),
                new("Unverified / Unsigned entries", unverified.ToString("N0"), sourceName, "Calculated", "Available"),
                new("File-not-found entries", missing.ToString("N0"), sourceName, "Calculated", "Available")
            ];
        }
        return [new("Autoruns text lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available")];
    }

    public static (IReadOnlyList<string> Matched, IReadOnlyList<string> AutorunsOnly) CrossCheckStartup(
        IEnumerable<string> autorunsEntries,
        IEnumerable<string> nativeStartupNames)
    {
        var nativeSet = new HashSet<string>(nativeStartupNames.Where(s => !string.IsNullOrWhiteSpace(s)), StringComparer.OrdinalIgnoreCase);
        var matched = new List<string>();
        var only = new List<string>();
        foreach (var entry in autorunsEntries.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (nativeSet.Contains(entry)) matched.Add(entry);
            else only.Add(entry);
        }
        return (matched, only);
    }
}

public sealed class ProcessExplorerAdapter : IExternalToolAdapter
{
    public string ToolId => "process-explorer";
    public bool Supports(string toolId) => string.Equals(toolId, ToolId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        var lines = AdapterParsingHelpers.ReadNonEmptyLines(rawBytes, "Process Explorer export");

        var dllCount = lines.Count(l => l.Contains(".dll", StringComparison.OrdinalIgnoreCase));
        var exeCount = lines.Count(l => l.Contains(".exe", StringComparison.OrdinalIgnoreCase));
        return
        [
            new("Export lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available"),
            new("Executable references (.exe)", exeCount.ToString("N0"), sourceName, "Calculated", "Available"),
            new("Module references (.dll)", dllCount.ToString("N0"), sourceName, "Calculated", "Available")
        ];
    }
}

public static class EvidenceComparisonService
{
    public static DiagnosticReport Compare(DiagnosticReport first, DiagnosticReport second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        var facts = new List<Fact>
        {
            new("Provider A", $"{first.Center} · {first.ObservedAt:O}", "Comparison input A (unchanged)", "Direct", "Available"),
            new("Provider B", $"{second.Center} · {second.ObservedAt:O}", "Comparison input B (unchanged)", "Direct", "Available")
        };

        var hashA = first.Facts.FirstOrDefault(f => f.Name == "SHA-256")?.Value;
        var hashB = second.Facts.FirstOrDefault(f => f.Name == "SHA-256")?.Value;
        if (hashA is not null) facts.Add(new("Provider A SHA-256", hashA, "Provenance", "Direct", "Available"));
        if (hashB is not null) facts.Add(new("Provider B SHA-256", hashB, "Provenance", "Direct", "Available"));

        var mapA = first.Facts.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
        var mapB = second.Facts.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);

        var ignore = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Evidence source", "Imported at", "SHA-256", "Bytes" };
        int diffs = 0, same = 0;
        foreach (var key in mapA.Keys.Union(mapB.Keys, StringComparer.OrdinalIgnoreCase).Where(k => !ignore.Contains(k)).Take(100))
        {
            var hasA = mapA.TryGetValue(key, out var valA);
            var hasB = mapB.TryGetValue(key, out var valB);
            if (hasA && hasB)
            {
                if (string.Equals(valA, valB, StringComparison.Ordinal)) { same++; continue; }
                diffs++;
                var deltaText = "";
                if (AdapterParsingHelpers.TryParseDouble(valA!, out var numA) && AdapterParsingHelpers.TryParseDouble(valB!, out var numB))
                    deltaText = $" (Δ {numB - numA:+0.###;-0.###;0})";
                facts.Add(new($"Difference · {key}", $"A: {valA} | B: {valB}{deltaText}", "Cross-provider comparison", "Calculated", "Available"));
            }
            else if (hasA)
            {
                diffs++;
                facts.Add(new($"Only in A · {key}", valA!, first.Center, "Direct", "Available"));
            }
            else if (hasB)
            {
                diffs++;
                facts.Add(new($"Only in B · {key}", valB!, second.Center, "Direct", "Available"));
            }
        }
        facts.Insert(2, new("Comparison summary", $"{diffs} difference(s) · {same} matching metric(s)", "EvidenceComparisonService", "Calculated", "Available"));
        facts.Add(new("Methodology", "Original imported reports are never modified. Differences between providers may reflect sampling method, window, or hardware state.", "EvidenceComparisonService", "Guidance", "Available"));
        return new DiagnosticReport("External Evidence Comparison", DateTimeOffset.UtcNow, facts, []);
    }
}
