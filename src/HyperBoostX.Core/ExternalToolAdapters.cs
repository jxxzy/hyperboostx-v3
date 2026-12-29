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
        new HWiNFOAdapter(),
        new WprAdapter(),
        new AutorunsAdapter(),
        new ProcessExplorerAdapter(),
        new CompatibilityEvidenceAdapter()
    ];

    public static IExternalToolAdapter For(string toolId) =>
        Adapters.FirstOrDefault(adapter => adapter.Supports(toolId))
        ?? throw new HbxException($"HBX-TOOL-0007: No evidence adapter registered for '{toolId}'.");
}

internal static class AdapterParsingHelpers
{
    public static string ReadUtf8(byte[] rawBytes) => Encoding.UTF8.GetString(rawBytes);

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
        return
        [
            new("ETL header prefix", $"0x{magic} ({size:N0} bytes)", sourceName, "Direct", "Available"),
            new("ETL import", "Metadata/hash recorded; ETW events are not executed or interpreted without Windows Performance Analyzer (wpa.exe).", "EvidenceImportService", "Guidance", "Limited")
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
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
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
            var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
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
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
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
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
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
        var text = AdapterParsingHelpers.ReadUtf8(rawBytes);
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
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
        var text = AdapterParsingHelpers.ReadUtf8(rawBytes);
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) throw new HbxException("HBX-TOOL-0008: Autoruns report is empty.");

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
        var text = AdapterParsingHelpers.ReadUtf8(rawBytes);
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) throw new HbxException("HBX-TOOL-0008: Process Explorer export is empty.");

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

public sealed class CompatibilityEvidenceAdapter : IExternalToolAdapter
{
    private static readonly HashSet<string> SupportedIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "cpu-z", "gpu-z", "crystaldiskinfo", "occt", "msi-afterburner",
        "latencymon", "wiztree", "treesize", "everything", "fancontrol", "memtest86"
    };

    public string ToolId => "compatibility";
    public bool Supports(string toolId) => SupportedIds.Contains(toolId);

    public IReadOnlyList<Fact> ParseEvidence(string toolId, string fullPath, string format, byte[] rawBytes)
    {
        var sourceName = Path.GetFileName(fullPath);
        if (format == "JSON") return AdapterParsingHelpers.SummarizeJson(rawBytes, sourceName);

        var text = AdapterParsingHelpers.ReadUtf8(rawBytes);
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) throw new HbxException("HBX-TOOL-0008: Evidence file is empty.");

        if (format == "XML")
        {
            var doc = XDocument.Parse(text, LoadOptions.None);
            return
            [
                new("XML root element", doc.Root?.Name.LocalName ?? "None", sourceName, "Direct", "Available"),
                new("XML element count", doc.Descendants().Count().ToString("N0"), sourceName, "Measured", "Available")
            ];
        }
        if (format == "HTML")
        {
            var titleMatch = Regex.Match(text, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            var title = titleMatch.Success ? Regex.Replace(titleMatch.Groups[1].Value, @"\s+", " ").Trim() : "Untitled HTML report";
            return
            [
                new("HTML title", title, sourceName, "Direct", "Available"),
                new("Report lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available")
            ];
        }
        if (format == "CSV")
        {
            var headers = AdapterParsingHelpers.SplitCsvLine(lines[0]);
            var facts = new List<Fact>
            {
                new("Columns", headers.Length.ToString("N0"), sourceName, "Measured", "Available"),
                new("Rows", Math.Max(0, lines.Length - 1).ToString("N0"), sourceName, "Measured", "Available")
            };
            if (headers.Length > 0)
                facts.Add(new("Header preview", string.Join(", ", headers.Take(12)), sourceName, "Direct", "Available"));
            return facts;
        }
        // TXT / LOG / HML read-only summary
        var summary = new List<Fact>
        {
            new("Report lines", lines.Length.ToString("N0"), sourceName, "Measured", "Available")
        };
        if (toolId.Equals("fancontrol", StringComparison.OrdinalIgnoreCase))
            summary.Add(new("Cooling policy", "Read-only import; HyperBoostX never alters FanControl curves or services.", "ExternalToolPolicy", "Guidance", "Available"));
        foreach (var line in lines.Where(l => l.Contains(':') && l.Length <= 180).Take(8))
        {
            var sep = line.IndexOf(':');
            var k = line[..sep].Trim();
            var v = line[(sep + 1)..].Trim();
            if (k.Length > 0 && v.Length > 0) summary.Add(new(k, v, sourceName, "Direct", "Available"));
        }
        return summary;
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
