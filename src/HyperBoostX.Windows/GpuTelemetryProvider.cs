using System.Diagnostics;
using System.Globalization;
using System.Management;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record GpuSensorReading(
    string Name,
    string Vendor,
    double? UtilizationPercent,
    double? VramUsedMiB,
    double? VramTotalMiB,
    double? ClockMHz,
    double? TemperatureC,
    string DriverVersion,
    string Provider,
    bool Available,
    string Reason);

public static class GpuTelemetryProvider
{
    public static string ClassifyVendor(string? name, string? pnpDeviceId = null)
    {
        var combined = (name ?? "") + " " + (pnpDeviceId ?? "");
        if (combined.Contains("VEN_10DE", StringComparison.OrdinalIgnoreCase) || combined.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return "NVIDIA";
        if (combined.Contains("VEN_1002", StringComparison.OrdinalIgnoreCase) || combined.Contains("AMD", StringComparison.OrdinalIgnoreCase) || combined.Contains("Radeon", StringComparison.OrdinalIgnoreCase)) return "AMD";
        if (combined.Contains("VEN_8086", StringComparison.OrdinalIgnoreCase) || combined.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return "Intel";
        return "Other";
    }

    public static IReadOnlyList<GpuSensorReading> ParseNvidiaSmiCsv(string csv)
    {
        var list = new List<GpuSensorReading>();
        if (string.IsNullOrWhiteSpace(csv)) return list;
        foreach (var rawLine in csv.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = rawLine.Split(',').Select(p => p.Trim()).ToArray();
            if (parts.Length < 7) continue;
            list.Add(new GpuSensorReading(
                parts[0],
                "NVIDIA",
                ParseMetric(parts[1]),
                ParseMetric(parts[2]),
                ParseMetric(parts[3]),
                ParseMetric(parts[4]),
                ParseMetric(parts[5]),
                parts[6],
                "NVIDIA nvidia-smi",
                true,
                "Measured via NVIDIA NVML CLI"));
        }
        return list;
    }

    private static double? ParseMetric(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) && value >= 0
            ? value
            : null;

    public static async Task<IReadOnlyList<GpuSensorReading>> ReadNvidiaSensorsAsync(CancellationToken token)
    {
        var candidates = new[]
        {
            Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe")
        };
        var exe = candidates.FirstOrDefault(File.Exists);
        if (exe is null) return [];
        try
        {
            using var process = Process.Start(new ProcessStartInfo(
                exe,
                "--query-gpu=name,utilization.gpu,memory.used,memory.total,clocks.gr,temperature.gpu,driver_version --format=csv,noheader,nounits")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (process is null) return [];
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            var stdout = await stdoutTask.ConfigureAwait(false);
            _ = await stderrTask.ConfigureAwait(false);
            return process.ExitCode == 0 ? ParseNvidiaSmiCsv(stdout) : [];
        }
        catch (Exception exception) when (exception is OperationCanceledException or System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return [];
        }
    }

    public static IReadOnlyList<Fact> ScanShaderCaches(CancellationToken token)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var targets = new (string Label, string Path)[]
        {
            ("DirectX Shader Cache", Path.Combine(local, "D3DSCache")),
            ("NVIDIA DXCache", Path.Combine(local, "NVIDIA", "DXCache")),
            ("NVIDIA GLCache", Path.Combine(local, "NVIDIA", "GLCache")),
            ("AMD DxCache", Path.Combine(local, "AMD", "DxCache")),
            ("Intel ShaderCache", Path.Combine(local, "Intel", "ShaderCache"))
        };
        var facts = new List<Fact>();
        foreach (var (label, folder) in targets)
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(folder))
            {
                facts.Add(new($"Shader cache · {label}", "Not present", "LocalAppData read-only inspection", "Direct", "Available"));
                continue;
            }
            long bytes = 0; var files = 0; var truncated = false;
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                {
                    token.ThrowIfCancellationRequested();
                    if (++files > 5000) { truncated = true; break; }
                    try { bytes += new FileInfo(file).Length; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
                var suffix = truncated ? " (truncated at 5,000 files)" : "";
                facts.Add(new($"Shader cache · {label}", $"{bytes / 1048576d:F1} MiB · {files:N0} files{suffix} (read-only; clearing can cause recompilation stutter)", "LocalAppData read-only inspection", "Measured", "Available"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                facts.Add(new($"Shader cache · {label}", "Unavailable: " + e.GetType().Name, "LocalAppData read-only inspection", "Unavailable", "Unavailable"));
            }
        }
        return facts;
    }

    public static Task<GpuSensorReading?> ReadWindowsPdhDxgiGpuAsync(CancellationToken token) =>
        Task.Run(() => ReadWindowsPdhDxgiGpuSync(token), token);

    private static GpuSensorReading? ReadWindowsPdhDxgiGpuSync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var adapters = GpuDxgiDiagnostics.EnumerateAdapters();
            var primary = adapters
                .Where(a => a.VendorId != 0x1414 && !a.Name.Contains("Basic Render", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(a => a.DedicatedVideoMemoryMiB)
                .FirstOrDefault();
            if (primary is null) return null;

            double? usedMiB = null;
            try
            {
                using var memSearcher = new ManagementObjectSearcher(
                    @"root\cimv2",
                    "SELECT DedicatedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory");
                memSearcher.Options.Timeout = TimeSpan.FromSeconds(2);
                using var memRows = memSearcher.Get();
                double maxBytes = 0;
                var anyRow = false;
                foreach (ManagementObject row in memRows)
                {
                    token.ThrowIfCancellationRequested();
                    using (row)
                    {
                        if (row["DedicatedUsage"] is not { } raw) continue;
                        var b = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                        if (double.IsFinite(b) && b >= 0)
                        {
                            anyRow = true;
                            if (b > maxBytes) maxBytes = b;
                        }
                    }
                }
                if (anyRow) usedMiB = maxBytes / 1048576d;
            }
            catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }

            double? gpu3dPct = null;
            try
            {
                using var engSearcher = new ManagementObjectSearcher(
                    @"root\cimv2",
                    "SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine");
                engSearcher.Options.Timeout = TimeSpan.FromSeconds(2);
                using var engRows = engSearcher.Get();
                double sum = 0;
                var anyEng = false;
                foreach (ManagementObject row in engRows)
                {
                    token.ThrowIfCancellationRequested();
                    using (row)
                    {
                        var name = row["Name"]?.ToString() ?? "";
                        if (!name.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase)) continue;
                        if (row["UtilizationPercentage"] is not { } raw) continue;
                        var u = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                        if (double.IsFinite(u) && u >= 0)
                        {
                            anyEng = true;
                            sum += u;
                        }
                    }
                }
                if (anyEng) gpu3dPct = Math.Clamp(sum, 0, 100);
            }
            catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }

            return new GpuSensorReading(
                primary.Name,
                ClassifyVendor(primary.Name),
                gpu3dPct,
                usedMiB,
                primary.DedicatedVideoMemoryMiB,
                null,
                null,
                "",
                "Windows DXGI + WMI GPU",
                true,
                "Measured via Windows DXGI & GPU Performance Counters");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    public static IReadOnlyList<(string Name, string Vendor, string Driver, string Status)> DetectAdapters()
    {
        var adapters = new List<(string, string, string, string)>();
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name,PNPDeviceID,DriverVersion,Status FROM Win32_VideoController");
            using var rows = searcher.Get();
            foreach (ManagementObject row in rows)
                using (row)
                {
                    var name = row["Name"]?.ToString() ?? "Unknown GPU";
                    var pnp = row["PNPDeviceID"]?.ToString();
                    var vendor = ClassifyVendor(name, pnp);
                    var driver = row["DriverVersion"]?.ToString() ?? "Unavailable";
                    var status = row["Status"]?.ToString() ?? "Unknown";
                    adapters.Add((name, vendor, driver, status));
                }
        }
        catch (Exception exception) when (exception is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }
        return adapters;
    }
}
