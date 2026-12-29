using System.Globalization;
using System.Security.Principal;
using HyperBoostX.Core;
using LibreHardwareMonitor.Hardware;

namespace HyperBoostX.Windows;

/// <summary>
/// Legal MPL-2.0 native hardware sensor provider powered by LibreHardwareMonitorLib (0.9.6).
/// Strictly read-only. Never fabricates temperatures, clocks, or voltages; reports
/// HardwareUnavailable or PermissionRequired honestly when kernel/Ring0 access is absent.
/// </summary>
public sealed class HardwareSensorProvider : IHardwareSensorProvider
{
    public Task<CapabilityResult<HardwareSensorSnapshot>> SampleAsync(CancellationToken token) =>
        Task.Run(() => SampleCore(token), token);

    public static CapabilityResult<HardwareSensorSnapshot> SampleSync(CancellationToken token = default) =>
        SampleCore(token);

    public static bool IsCurrentProcessElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private static CapabilityResult<HardwareSensorSnapshot> SampleCore(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var elevated = IsCurrentProcessElevated();
        var computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = elevated, // SuperIO/SMBus requires Ring0/Admin
            IsControllerEnabled = elevated,
            IsStorageEnabled = true,
            IsNetworkEnabled = true,
            IsBatteryEnabled = true
        };

        var samples = new List<HardwareSensorSample>();
        var facts = new List<Fact>();

        try
        {
            computer.Open();
            foreach (var hw in computer.Hardware)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    hw.Update();
                    CollectHardware(hw, samples);
                    foreach (var sub in hw.SubHardware)
                    {
                        try
                        {
                            sub.Update();
                            CollectHardware(sub, samples);
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new CapabilityResult<HardwareSensorSnapshot>(
                "HardwareSensorProvider (LibreHardwareMonitorLib)",
                elevated ? CapabilityStatus.HardwareUnavailable : CapabilityStatus.PermissionRequired,
                $"LibreHardwareMonitorLib could not open sensor bus: {e.GetType().Name}",
                new HardwareSensorSnapshot("LibreHardwareMonitorLib", elevated ? CapabilityStatus.HardwareUnavailable : CapabilityStatus.PermissionRequired, elevated, [], e.Message),
                [new("Hardware sensor provider (LibreHardwareMonitorLib)", $"Unavailable ({e.GetType().Name}); elevated={elevated}", "LibreHardwareMonitorLib", "Unavailable", "Unavailable")],
                elevated ? "Hardware sensors not exposed by firmware/OS." : "Run elevated for Ring0 CPU die / motherboard SuperIO sensors.");
        }
        finally
        {
            try { computer.Close(); } catch { }
        }

        var measured = samples.Where(s => s.Value.HasValue && !double.IsNaN(s.Value.Value) && !double.IsInfinity(s.Value.Value)).ToList();
        var hasCpuTemp = measured.Any(s => s.HardwareType.Equals("Cpu", StringComparison.OrdinalIgnoreCase) && s.SensorType.Equals("Temperature", StringComparison.OrdinalIgnoreCase));
        var hasGpuTemp = measured.Any(s => s.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase) && s.SensorType.Equals("Temperature", StringComparison.OrdinalIgnoreCase));

        var note = elevated
            ? $"LibreHardwareMonitorLib (MPL-2.0) read {measured.Count} live sensor value(s) across {samples.Select(s => s.HardwareName).Distinct().Count()} hardware node(s)."
            : $"Non-elevated mode: LibreHardwareMonitorLib (MPL-2.0) read {measured.Count} user-mode sensor(s). Ring0 CPU package/die temperature and motherboard SuperIO fans require elevation (PermissionRequired) when not exposed to standard users.";

        var status = measured.Count > 0 ? CapabilityStatus.EmbeddedSdkReady : (elevated ? CapabilityStatus.HardwareUnavailable : CapabilityStatus.PermissionRequired);

        facts.Add(new("Hardware sensor engine (LibreHardwareMonitorLib)",
            $"{measured.Count} live sensor(s) measured (elevated={elevated}, CPU die temp={(hasCpuTemp ? "Available" : (elevated ? "HardwareUnavailable" : "PermissionRequired"))}, GPU temp={(hasGpuTemp ? "Available" : "HardwareUnavailable")})",
            "LibreHardwareMonitorLib (MPL-2.0)",
            measured.Count > 0 ? "Measured" : "Unavailable",
            measured.Count > 0 ? "Available" : "Unavailable"));

        // Surface high-value representative sensors (Temperature, Load, Clock, Power, Fan, Data)
        var priorityTypes = new[] { "Temperature", "Load", "Clock", "Power", "Fan", "SmallData", "Data" };
        foreach (var group in measured
                     .Where(s => priorityTypes.Contains(s.SensorType, StringComparer.OrdinalIgnoreCase))
                     .GroupBy(s => s.HardwareName)
                     .Take(8))
        {
            var topSensors = group.Take(5).Select(s =>
                string.Create(CultureInfo.InvariantCulture, $"{s.SensorName}: {s.Value!.Value:F1} {s.Unit}").Trim());
            facts.Add(new($"Sensors · {group.Key}", string.Join(" · ", topSensors), "LibreHardwareMonitorLib", "Measured", "Available"));
        }

        if (!hasCpuTemp)
        {
            facts.Add(new("CPU die temperature",
                elevated
                    ? "HardwareUnavailable: Motherboard/CPU MSR thermal sensor not exposed on this machine."
                    : "PermissionRequired: CPU MSR/Ring0 die temperature requires Administrator elevation (never substituted with ACPI thermal zone or fake values).",
                "LibreHardwareMonitorLib",
                "Unavailable",
                "Unavailable"));
        }

        var snapshot = new HardwareSensorSnapshot("LibreHardwareMonitorLib", status, elevated, measured, note);
        return new CapabilityResult<HardwareSensorSnapshot>(
            "HardwareSensorProvider",
            status,
            note,
            snapshot,
            facts,
            hasCpuTemp ? null : (elevated ? "CPU die sensor not exposed by host hardware." : "Ring0 CPU die / motherboard sensors require elevation."));
    }

    private static void CollectHardware(IHardware hw, List<HardwareSensorSample> dest)
    {
        foreach (var sensor in hw.Sensors)
        {
            dest.Add(new HardwareSensorSample(
                hw.Name,
                hw.HardwareType.ToString(),
                sensor.Name,
                sensor.SensorType.ToString(),
                sensor.Value.HasValue ? Math.Round(sensor.Value.Value, 3) : null,
                UnitFor(sensor.SensorType),
                "LibreHardwareMonitorLib"));
        }
    }

    private static string UnitFor(SensorType type) => type switch
    {
        SensorType.Temperature => "C",
        SensorType.Load => "%",
        SensorType.Clock => "MHz",
        SensorType.Power => "W",
        SensorType.Fan => "RPM",
        SensorType.Voltage => "V",
        SensorType.Current => "A",
        SensorType.Data => "GB",
        SensorType.SmallData => "MB",
        SensorType.Throughput => "B/s",
        SensorType.Level => "%",
        SensorType.Control => "%",
        SensorType.Frequency => "Hz",
        _ => ""
    };
}
