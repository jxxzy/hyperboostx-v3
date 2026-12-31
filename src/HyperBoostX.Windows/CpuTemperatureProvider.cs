using System.Management;
using System.Runtime.InteropServices;
using HyperBoostX.Core;
using LibreHardwareMonitor.Hardware;

namespace HyperBoostX.Windows;

public sealed record CpuThermalReading(
    double? Celsius,
    string Source,
    string ZoneName,
    bool IsDirectCpuDie,
    bool Available,
    string Detail);

/// <summary>
/// Live CPU / thermal zone temperature provider.
/// Elevated mode reads direct CPU die/package sensors via LibreHardwareMonitorLib (MPL-2.0).
/// Non-admin mode reads OS ACPI thermal zones via Win32_PerfFormattedData_Counters_ThermalZoneInformation
/// and explicitly labels them as ACPI thermal zones (never mislabeled as Ring0 CPU die temperature).
/// </summary>
public static class CpuTemperatureProvider
{
    private static readonly string[] PreferredCpuSensorNames =
    [
        "Package",
        "Tctl",
        "Tdie",
        "Core Average",
        "Core Max"
    ];

    public static Task<CpuThermalReading> ReadAsync(CancellationToken token) =>
        Task.Run(() => ReadSync(token), token);

    public static CpuThermalReading ReadSync(CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();

        if (HardwareSensorProvider.IsCurrentProcessElevated())
        {
            var direct = TryReadDirectCpuTempElevated(token);
            if (direct is { Available: true }) return direct;
        }

        token.ThrowIfCancellationRequested();
        var acpi = TryReadAcpiThermalZone(token);
        if (acpi is { Available: true }) return acpi;

        return new CpuThermalReading(
            null,
            "",
            "",
            false,
            false,
            HardwareSensorProvider.IsCurrentProcessElevated()
                ? "CPU die and ACPI thermal sensors are not exposed by this hardware/firmware."
                : "CPU die sensor requires Administrator elevation; no OS ACPI thermal zone exposed.");
    }

    private static CpuThermalReading? TryReadDirectCpuTempElevated(CancellationToken token)
    {
        var computer = new Computer { IsCpuEnabled = true };
        try
        {
            computer.Open();
            var candidates = new List<(string Name, double Value)>();
            foreach (var hw in computer.Hardware)
            {
                token.ThrowIfCancellationRequested();
                if (hw.HardwareType != HardwareType.Cpu) continue;
                try
                {
                    hw.Update();
                    CollectCpuTemps(hw, candidates);
                    foreach (var sub in hw.SubHardware)
                    {
                        try
                        {
                            sub.Update();
                            CollectCpuTemps(sub, candidates);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException) { }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { }
            }

            if (candidates.Count == 0) return null;

            (string Name, double Value)? chosen = null;
            foreach (var pref in PreferredCpuSensorNames)
            {
                var match = candidates.FirstOrDefault(c => c.Name.Contains(pref, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(match.Name))
                {
                    chosen = match;
                    break;
                }
            }
            var best = chosen ?? candidates.OrderByDescending(c => c.Value).First();
            return new CpuThermalReading(
                Math.Round(best.Value, 1),
                $"CPU {best.Name} (LHM)",
                best.Name,
                IsDirectCpuDie: true,
                Available: true,
                $"Direct CPU sensor read via LibreHardwareMonitorLib: {best.Name}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
        finally
        {
            try { computer.Close(); } catch { }
        }
    }

    private static void CollectCpuTemps(IHardware hw, List<(string Name, double Value)> dest)
    {
        foreach (var sensor in hw.Sensors)
        {
            if (sensor.SensorType != SensorType.Temperature || !sensor.Value.HasValue) continue;
            var val = (double)sensor.Value.Value;
            if (!double.IsFinite(val) || val is <= 0.0 or >= 125.0) continue;
            dest.Add((sensor.Name, val));
        }
    }

    private static CpuThermalReading? TryReadAcpiThermalZone(CancellationToken token)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\cimv2",
                "SELECT Name, Temperature, HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
            searcher.Options.Timeout = TimeSpan.FromSeconds(2);
            using var results = searcher.Get();

            (string Zone, double Celsius)? best = null;
            foreach (ManagementObject obj in results)
            {
                token.ThrowIfCancellationRequested();
                using (obj)
                {
                    var zone = obj["Name"]?.ToString()?.Trim() ?? "TZ";
                    var highPrec = TryToDouble(obj["HighPrecisionTemperature"]);
                    var temp = TryToDouble(obj["Temperature"]);

                    double? celsius = null;
                    if (highPrec is > 2000.0)
                        celsius = (highPrec.Value / 10.0) - 273.15;
                    else if (temp is > 200.0)
                        celsius = temp.Value - 273.15;

                    if (celsius is not { } c || !double.IsFinite(c) || c is <= 5.0 or >= 120.0)
                        continue;

                    if (best is null || c > best.Value.Celsius)
                        best = (zone, c);
                }
            }

            if (best is null) return null;

            return new CpuThermalReading(
                Math.Round(best.Value.Celsius, 1),
                $"ACPI Thermal ({best.Value.Zone}) · Admin: CPU Die",
                best.Value.Zone,
                IsDirectCpuDie: false,
                Available: true,
                $"OS ACPI thermal zone reading from {best.Value.Zone} (not guaranteed to equal direct CPU die temperature; run as Administrator for Ring0 CPU die sensor).");
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static double? TryToDouble(object? value)
    {
        if (value is null) return null;
        try
        {
            var d = Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
            return double.IsFinite(d) ? d : null;
        }
        catch
        {
            return null;
        }
    }
}
