using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace HyperBoostX.Core;

public sealed record ResearchTrial(
    string Id,
    DateTimeOffset CreatedAt,
    string Experiment,
    string Workload,
    string Variant,
    string Metric,
    double Value,
    string Unit,
    string Notes,
    string SourceTag = "USER ENTRY",
    string Hardware = "",
    string OsVersion = "",
    int RunNumber = 1)
{
    public string RecordFingerprint =>
        $"{Experiment.Trim().ToLowerInvariant()}|{Workload.Trim().ToLowerInvariant()}|{Variant}|{Metric.Trim().ToLowerInvariant()}|{Unit.Trim().ToLowerInvariant()}|{Value.ToString("R", CultureInfo.InvariantCulture)}|{RunNumber}|{CreatedAt.ToUnixTimeSeconds()}";
    public override string ToString() =>
        $"{Experiment} · {Variant} (run #{RunNumber}) · {Metric} {Value:G6} {Unit} · [{SourceTag}] · {CreatedAt.ToLocalTime():g}";
}

public sealed record DatasetImportPreview(
    string FileName,
    int TotalRows,
    IReadOnlyList<ResearchTrial> ValidTrials,
    int DuplicateCount,
    IReadOnlyList<string> Errors)
{
    public bool CanImport => ValidTrials.Count > 0;
}

public sealed record DatasetImportResult(int Imported, int SkippedDuplicates, IReadOnlyList<string> Errors);

public sealed class ResearchExperiments(DocumentStore store)
{
    public const string ActualMeasurementTag = "ACTUAL USER MEASUREMENT";
    public const int MaxDatasetFileBytes = 16 * 1024 * 1024;
    public const int MaxDatasetRows = 2000;
    private static readonly string[] Variants = ["A", "B", "C", "D"];

    public IReadOnlyList<ResearchTrial> History() =>
        store.Read("research-trials", new List<ResearchTrial>()).OrderByDescending(t => t.CreatedAt).ToArray();

    public ResearchTrial Add(string experiment, string workload, string variant, string metric, double value, string unit, string notes,
        string sourceTag = "USER ENTRY", string hardware = "", string osVersion = "", int runNumber = 1)
    {
        var trial = ValidateTrial(experiment, workload, variant, metric, value, unit, notes, sourceTag, hardware, osVersion, runNumber, DateTimeOffset.UtcNow);
        store.Update("research-trials", new List<ResearchTrial>(), items => items.Append(trial).TakeLast(MaxDatasetRows).ToList());
        return trial;
    }

    public ResearchTrial? RemoveLastTrial()
    {
        ResearchTrial? removed = null;
        store.Update("research-trials", new List<ResearchTrial>(), items =>
        {
            if (items.Count == 0) return items;
            removed = items[^1];
            items.RemoveAt(items.Count - 1);
            return items;
        });
        return removed;
    }

    public DatasetImportPreview PreviewCsv(string csvText, string fileName, bool markAsActualUserMeasurement = true)
    {
        if (string.IsNullOrWhiteSpace(csvText))
            throw new HbxException("HBX-RES-0001: Dataset CSV is empty.");
        var rows = ParseCsvRows(csvText);
        return BuildPreview(rows, fileName, markAsActualUserMeasurement);
    }

    public DatasetImportPreview PreviewXlsx(Stream xlsxStream, string fileName, bool markAsActualUserMeasurement = true)
    {
        ArgumentNullException.ThrowIfNull(xlsxStream);
        var rows = ParseXlsxRows(xlsxStream);
        return BuildPreview(rows, fileName, markAsActualUserMeasurement);
    }

    public DatasetImportPreview PreviewFile(string filePath, bool markAsActualUserMeasurement = true)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            throw new HbxException("HBX-RES-0002: Dataset file not found.");
        var info = new FileInfo(filePath);
        if (info.Length == 0 || info.Length > MaxDatasetFileBytes)
            throw new HbxException("HBX-RES-0003: Dataset file must be between 1 byte and 16 MiB.");
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext == ".csv")
            return PreviewCsv(File.ReadAllText(filePath), Path.GetFileName(filePath), markAsActualUserMeasurement);
        if (ext == ".xlsx")
        {
            using var fs = File.OpenRead(filePath);
            return PreviewXlsx(fs, Path.GetFileName(filePath), markAsActualUserMeasurement);
        }
        throw new HbxException("HBX-RES-0004: Supported dataset formats are .csv and .xlsx.");
    }

    public DatasetImportResult CommitImport(DatasetImportPreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (preview.ValidTrials.Count == 0)
            throw new HbxException("HBX-RES-0005: No valid measurement rows found to import.");
        var imported = 0;
        var skipped = preview.DuplicateCount;
        store.Update("research-trials", new List<ResearchTrial>(), items =>
        {
            var existing = items.Select(t => t.RecordFingerprint).ToHashSet(StringComparer.Ordinal);
            foreach (var trial in preview.ValidTrials)
            {
                if (existing.Add(trial.RecordFingerprint))
                {
                    items.Add(trial);
                    imported++;
                }
                else skipped++;
            }
            return items.TakeLast(MaxDatasetRows).ToList();
        });
        return new(imported, skipped, preview.Errors);
    }

    public string ExportCsv(string? experiment = null)
    {
        var list = FilterByExperiment(experiment);
        var sb = new StringBuilder();
        sb.AppendLine("schema_version,experiment,workload,variant,metric,value,unit,run_number,timestamp,hardware,windows_version,source,notes");
        foreach (var t in list)
        {
            sb.AppendLine(string.Join(",",
                "1",
                CsvCell(t.Experiment),
                CsvCell(t.Workload),
                CsvCell(t.Variant),
                CsvCell(t.Metric),
                t.Value.ToString("R", CultureInfo.InvariantCulture),
                CsvCell(t.Unit),
                t.RunNumber.ToString(CultureInfo.InvariantCulture),
                CsvCell(t.CreatedAt.ToString("O", CultureInfo.InvariantCulture)),
                CsvCell(t.Hardware),
                CsvCell(t.OsVersion),
                CsvCell(t.SourceTag),
                CsvCell(t.Notes)));
        }
        return sb.ToString();
    }

    public string ExportJson(string? experiment = null) =>
        Json.Write(new { SchemaVersion = 1, ExportedAtUtc = DateTimeOffset.UtcNow, Trials = FilterByExperiment(experiment) });

    private IReadOnlyList<ResearchTrial> FilterByExperiment(string? experiment) =>
        string.IsNullOrWhiteSpace(experiment)
            ? History()
            : History().Where(t => string.Equals(t.Experiment, experiment, StringComparison.OrdinalIgnoreCase)).ToArray();

    private DatasetImportPreview BuildPreview(IReadOnlyList<string[]> rows, string fileName, bool markAsActualUserMeasurement)
    {
        if (rows.Count < 2)
            throw new HbxException("HBX-RES-0006: Dataset must include a header row and at least one measurement row. Empty templates are rejected.");
        var header = rows[0].Select(NormalizeHeader).ToArray();
        int Col(params string[] names) => Array.FindIndex(header, h => names.Contains(h, StringComparer.Ordinal));

        var iVariant = Col("variant", "varian", "group", "condition");
        var iMetric = Col("metric", "metrik", "measure", "parameter");
        var iValue = Col("value", "nilai", "measurement", "result", "score");
        var iUnit = Col("unit", "satuan");
        var iExperiment = Col("experiment", "eksperimen", "study", "dataset");
        var iWorkload = Col("workload", "scenario", "skenario", "game", "test");
        var iRun = Col("run_number", "run", "trial", "repeat", "pengulangan");
        var iTime = Col("timestamp", "created_at", "date", "waktu");
        var iHardware = Col("hardware", "spec", "device", "cpu_gpu");
        var iOs = Col("windows_version", "os_version", "os", "windows");
        var iNotes = Col("notes", "catatan", "note", "keterangan");
        var iSource = Col("source", "source_tag", "sumber");

        if (iVariant < 0 || iMetric < 0 || iValue < 0)
            throw new HbxException("HBX-RES-0007: Dataset header must contain at least variant, metric, and value columns.");

        var existingFingerprints = History().Select(t => t.RecordFingerprint).ToHashSet(StringComparer.Ordinal);
        var batchFingerprints = new HashSet<string>(StringComparer.Ordinal);
        var valid = new List<ResearchTrial>();
        var errors = new List<string>();
        var duplicates = 0;
        var dataRows = rows.Skip(1).Take(MaxDatasetRows).ToArray();
        var defaultExperiment = Path.GetFileNameWithoutExtension(fileName);
        if (string.IsNullOrWhiteSpace(defaultExperiment)) defaultExperiment = "Actual Dataset";

        for (var idx = 0; idx < dataRows.Length; idx++)
        {
            var r = dataRows[idx];
            if (r.All(string.IsNullOrWhiteSpace)) continue;
            string Get(int c) => c >= 0 && c < r.Length ? r[c].Trim() : "";
            var rowNum = idx + 2;
            try
            {
                var rawVariant = Get(iVariant).ToUpperInvariant();
                if (rawVariant.StartsWith("VARIANT ", StringComparison.Ordinal)) rawVariant = rawVariant[8..].Trim();
                if (rawVariant.Length > 1 && Variants.Contains(rawVariant[..1])) rawVariant = rawVariant[..1];

                var rawValue = Get(iValue);
                if (string.IsNullOrWhiteSpace(rawValue))
                    throw new HbxException("Missing measurement value (missing values are never filled with fabricated numbers).");
                if (!double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                    throw new HbxException($"Invalid numeric value '{rawValue}'. Use invariant decimal point.");

                var experiment = Get(iExperiment);
                if (string.IsNullOrWhiteSpace(experiment)) experiment = defaultExperiment;
                var workload = Get(iWorkload);
                if (string.IsNullOrWhiteSpace(workload)) workload = "Unspecified workload";
                var metric = Get(iMetric);
                var unit = Get(iUnit);
                if (string.IsNullOrWhiteSpace(unit)) unit = "unit";
                var run = 1;
                var rawRun = Get(iRun);
                if (!string.IsNullOrWhiteSpace(rawRun) && (!int.TryParse(rawRun, NumberStyles.Integer, CultureInfo.InvariantCulture, out run) || run < 1 || run > 10000))
                    throw new HbxException($"Invalid run_number '{rawRun}'.");
                var createdAt = DateTimeOffset.UtcNow;
                var rawTime = Get(iTime);
                if (!string.IsNullOrWhiteSpace(rawTime) && DateTimeOffset.TryParse(rawTime, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsedTime))
                    createdAt = parsedTime.ToUniversalTime();
                var sourceTag = markAsActualUserMeasurement
                    ? ActualMeasurementTag
                    : (string.IsNullOrWhiteSpace(Get(iSource)) ? "IMPORTED" : Get(iSource));

                var trial = ValidateTrial(experiment, workload, rawVariant, metric, value, unit, Get(iNotes), sourceTag, Get(iHardware), Get(iOs), run, createdAt);
                if (existingFingerprints.Contains(trial.RecordFingerprint) || !batchFingerprints.Add(trial.RecordFingerprint))
                {
                    duplicates++;
                    continue;
                }
                valid.Add(trial);
            }
            catch (HbxException e)
            {
                if (errors.Count < 50) errors.Add($"Row {rowNum}: {e.Message}");
            }
        }
        return new(fileName, dataRows.Length, valid, duplicates, errors);
    }

    private static ResearchTrial ValidateTrial(string experiment, string workload, string variant, string metric, double value, string unit,
        string notes, string sourceTag, string hardware, string osVersion, int runNumber, DateTimeOffset createdAt)
    {
        foreach (var (text, label, max) in new[] { (experiment, "experiment", 120), (workload, "workload", 160), (metric, "metric", 80), (unit, "unit", 24) })
            if (string.IsNullOrWhiteSpace(text) || text.Length > max || text.Any(char.IsControl))
                throw new HbxException($"Enter a valid {label}.");
        if (!Variants.Contains(variant, StringComparer.Ordinal)) throw new HbxException("Variant must be A, B, C, or D.");
        if (!double.IsFinite(value) || Math.Abs(value) > 1e12) throw new HbxException("Research value must be finite and within the supported range.");
        if (notes.Length > 4000) throw new HbxException("Research notes exceed 4,000 characters.");
        if (hardware.Length > 240 || osVersion.Length > 120) throw new HbxException("Hardware or OS metadata exceeds supported length.");
        if (runNumber is < 1 or > 10000) throw new HbxException("Run number must be between 1 and 10,000.");
        var cleanSource = string.IsNullOrWhiteSpace(sourceTag) ? "USER ENTRY" : sourceTag.Trim();
        return new ResearchTrial(Guid.NewGuid().ToString("N"), createdAt, experiment.Trim(), workload.Trim(), variant, metric.Trim(), value, unit.Trim(), notes, cleanSource, hardware.Trim(), osVersion.Trim(), runNumber);
    }

    private static string NormalizeHeader(string raw) =>
        raw.Trim().Trim('\uFEFF').ToLowerInvariant().Replace(' ', '_').Replace('-', '_');

    private static string CsvCell(string? value)
    {
        var text = (value ?? "").Replace("\r", " ").Replace("\n", " ");
        return text.Contains(',') || text.Contains('"') ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
    }

    private static List<string[]> ParseCsvRows(string csv)
    {
        var rows = new List<string[]>();
        var current = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < csv.Length; i++)
        {
            var c = csv[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < csv.Length && csv[i + 1] == '"') { cell.Append('"'); i++; }
                    else inQuotes = false;
                }
                else cell.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == ',') { current.Add(cell.ToString()); cell.Clear(); }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                current.Add(cell.ToString()); cell.Clear();
                if (current.Any(s => !string.IsNullOrWhiteSpace(s))) rows.Add(current.ToArray());
                current.Clear();
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || current.Count > 0)
        {
            current.Add(cell.ToString());
            if (current.Any(s => !string.IsNullOrWhiteSpace(s))) rows.Add(current.ToArray());
        }
        return rows;
    }

    private static List<string[]> ParseXlsxRows(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var sharedStrings = new List<string>();
        var ssEntry = zip.GetEntry("xl/sharedStrings.xml");
        if (ssEntry is not null)
        {
            using var ssStream = ssEntry.Open();
            var ssDoc = XDocument.Load(ssStream);
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            foreach (var si in ssDoc.Descendants(ns + "si"))
                sharedStrings.Add(string.Concat(si.Descendants(ns + "t").Select(t => t.Value)));
        }

        var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml")
            ?? zip.Entries.FirstOrDefault(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            ?? throw new HbxException("HBX-RES-0008: XLSX workbook does not contain a worksheet.");

        using var sheetStream = sheetEntry.Open();
        var doc = XDocument.Load(sheetStream);
        XNamespace sNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var rows = new List<string[]>();
        foreach (var row in doc.Descendants(sNs + "row"))
        {
            var values = new SortedDictionary<int, string>();
            var colFallback = 0;
            foreach (var cell in row.Elements(sNs + "c"))
            {
                var refAttr = cell.Attribute("r")?.Value;
                var colIdx = string.IsNullOrWhiteSpace(refAttr) ? colFallback : ColumnIndex(refAttr);
                colFallback = colIdx + 1;
                var type = cell.Attribute("t")?.Value;
                string text;
                if (type == "s" && int.TryParse(cell.Element(sNs + "v")?.Value, out var sIdx) && sIdx >= 0 && sIdx < sharedStrings.Count)
                    text = sharedStrings[sIdx];
                else if (type == "inlineStr")
                    text = string.Concat(cell.Descendants(sNs + "t").Select(t => t.Value));
                else
                    text = cell.Element(sNs + "v")?.Value ?? "";
                values[colIdx] = text;
            }
            if (values.Count == 0) continue;
            var maxCol = values.Keys.Max();
            var arr = new string[maxCol + 1];
            for (var c = 0; c <= maxCol; c++) arr[c] = values.TryGetValue(c, out var val) ? val : "";
            if (arr.Any(s => !string.IsNullOrWhiteSpace(s))) rows.Add(arr);
        }
        return rows;
    }

    private static int ColumnIndex(string cellRef)
    {
        var index = 0;
        foreach (var ch in cellRef)
        {
            if (!char.IsLetter(ch)) break;
            index = index * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        }
        return Math.Max(0, index - 1);
    }

    public DiagnosticReport Report(string experiment)
    {
        var trials = History().Where(t => string.Equals(t.Experiment, experiment, StringComparison.OrdinalIgnoreCase)).OrderBy(t => t.CreatedAt).ToArray();
        if (trials.Length == 0) throw new HbxException("No trials exist for this experiment.");
        var sources = string.Join(", ", trials.Select(t => t.SourceTag).Distinct(StringComparer.OrdinalIgnoreCase));
        var facts = new List<Fact>
        {
            new("Experiment", trials[0].Experiment, "Local encrypted research history"),
            new("Source classification", sources, "Recorded measurement provenance", "Direct", "Available"),
            new("Workload", string.Join(", ", trials.Select(t => t.Workload).Distinct(StringComparer.OrdinalIgnoreCase)), "User supplied", "User Reported")
        };
        var hw = string.Join(", ", trials.Select(t => t.Hardware).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(hw)) facts.Add(new("Hardware", hw, "Dataset metadata", "Direct", "Available"));
        var os = string.Join(", ", trials.Select(t => t.OsVersion).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(os)) facts.Add(new("Windows version", os, "Dataset metadata", "Direct", "Available"));

        foreach (var metricGroup in trials.GroupBy(t => $"{t.Metric}\u001f{t.Unit}", StringComparer.OrdinalIgnoreCase))
        {
            var parts = metricGroup.Key.Split('\u001f');
            var baseline = metricGroup.Where(t => t.Variant == "A").Select(t => t.Value).ToArray();
            var baselineMean = baseline.Length == 0 ? (double?)null : baseline.Average();
            foreach (var variant in Variants)
            {
                var values = metricGroup.Where(t => t.Variant == variant).Select(t => t.Value).OrderBy(v => v).ToArray();
                if (values.Length == 0) continue;
                var mean = values.Average();
                var median = Percentile(values, 0.50);
                var p95 = Percentile(values, 0.95);
                var stdDev = values.Length > 1 ? Math.Sqrt(values.Select(v => Math.Pow(v - mean, 2)).Sum() / (values.Length - 1)) : 0d;
                var delta = baselineMean is null || variant == "A" ? "" : $" · Δ vs A {mean - baselineMean.Value:+0.####;-0.####;0}";
                var rel = baselineMean is null || variant == "A" || Math.Abs(baselineMean.Value) < 1e-9 ? "" : $" ({((mean - baselineMean.Value) / baselineMean.Value * 100):+0.##;-0.##;0}%)";
                facts.Add(new($"{parts[0]} · variant {variant}",
                    $"mean {mean.ToString("G6", CultureInfo.InvariantCulture)} · median {median.ToString("G6", CultureInfo.InvariantCulture)} · min {values[0].ToString("G6", CultureInfo.InvariantCulture)} · max {values[^1].ToString("G6", CultureInfo.InvariantCulture)} · P95 {p95.ToString("G6", CultureInfo.InvariantCulture)} · σ {stdDev.ToString("G4", CultureInfo.InvariantCulture)} {parts[1]} · n={values.Length}{delta}{rel}",
                    sources, "Calculated", "Available"));
            }
        }
        facts.Add(new("Methodology", "Use the same workload, measurement tool, duration, environment and run order. A/B/C/D labels do not prove causation; hardware-upgrade variants must be measured on actual hardware.", "Research Mode guardrail", "Guidance", "Available"));
        return new("Research Mode", DateTimeOffset.UtcNow, facts, []);
    }

    private static double Percentile(double[] sorted, double p)
    {
        if (sorted.Length == 1) return sorted[0];
        var index = p * (sorted.Length - 1);
        var low = (int)Math.Floor(index);
        var high = (int)Math.Ceiling(index);
        return low == high ? sorted[low] : sorted[low] + (sorted[high] - sorted[low]) * (index - low);
    }
}
