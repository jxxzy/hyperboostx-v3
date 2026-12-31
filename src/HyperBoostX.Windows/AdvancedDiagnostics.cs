using System.Management;
using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public static class AdvancedDiagnostics
{
    public static Task<DiagnosticReport> ScanDriverHealthAsync(CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>();
        var findings = new List<Finding>();
        var total = 0;
        var unsignedCount = 0;
        var problemDevices = 0;

        facts.Add(new("Provider scope & limitations",
            "Win32_PnPSignedDriver enumerates only PnP driver entries exposed by WMI for this user context; kernel-only or non-PnP drivers may not appear.",
            "WMI provider boundary", "Guidance", "Available"));

        try
        {
            using var errSearcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name,DeviceID,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0");
            using var errRows = errSearcher.Get();
            foreach (ManagementObject row in errRows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    problemDevices++;
                    var name = row["Name"]?.ToString() ?? "Unknown device";
                    var code = row["ConfigManagerErrorCode"]?.ToString() ?? "?";
                    facts.Add(new($"Device error · {name}", $"ConfigManagerErrorCode {code}", "Win32_PnPEntity", "Direct", "Available"));
                    findings.Add(new($"Device error: {name}", $"Windows reports ConfigManagerErrorCode {code}.", "Inspect device in Windows Device Manager and install only official vendor drivers.", "Direct WMI device status"));
                }
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Device error scan", "Unavailable: " + e.GetType().Name, "Win32_PnPEntity", "Unavailable", "Unavailable"));
        }

        try
        {
            using var drvSearcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT DeviceName,DriverProviderName,DriverVersion,DriverDate,InfName,IsSigned FROM Win32_PnPSignedDriver");
            using var drvRows = drvSearcher.Get();
            foreach (ManagementObject row in drvRows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    var name = row["DeviceName"]?.ToString();
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    total++;
                    var signed = row["IsSigned"] as bool?;
                    if (signed == false) unsignedCount++;
                    if (facts.Count < 160)
                    {
                        var provider = row["DriverProviderName"]?.ToString() ?? "Unknown";
                        var ver = row["DriverVersion"]?.ToString() ?? "Unknown";
                        var inf = row["InfName"]?.ToString() ?? "N/A";
                        var sigLabel = signed == true ? "Signed" : signed == false ? "Unsigned" : "Unknown";
                        facts.Add(new($"Driver · {name}", $"{ver} · {provider} · {sigLabel} · {inf}", "Win32_PnPSignedDriver", "Direct", "Available"));
                    }
                }
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Signed driver inventory", "Unavailable: " + e.GetType().Name, "Win32_PnPSignedDriver", "Unavailable", "Unavailable"));
        }

        facts.Insert(0, new("Driver health summary", $"{total} WMI PnP driver entries inspected · {problemDevices} device error(s) · {unsignedCount} unsigned", "Win32_PnPSignedDriver + Win32_PnPEntity", "Calculated", "Available"));
        facts.AddRange(StorageAndCreatorDiagnostics.VendorDriverLinks());
        return new DiagnosticReport("Driver Health", DateTimeOffset.UtcNow, facts, findings);
    }, token);

    public static Task<DiagnosticReport> ScanDeviceManagerAsync(CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>();
        var findings = new List<Finding>();
        var byClass = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var errors = 0;

        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name,PNPClass,Status,ConfigManagerErrorCode FROM Win32_PnPEntity");
            using var rows = searcher.Get();
            var count = 0;
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    count++;
                    var cls = row["PNPClass"]?.ToString() ?? "Other";
                    byClass[cls] = byClass.GetValueOrDefault(cls) + 1;
                    var errCode = row["ConfigManagerErrorCode"] is {} c ? Convert.ToInt32(c) : 0;
                    if (errCode != 0)
                    {
                        errors++;
                        var name = row["Name"]?.ToString() ?? "Unknown";
                        facts.Add(new($"Problem device · {name}", $"Class {cls} · Error code {errCode} · Status {row["Status"]}", "Win32_PnPEntity", "Direct", "Available"));
                        findings.Add(new($"Device Manager alert: {name}", $"Class {cls} reported error code {errCode}.", "Open Windows Device Manager (devmgmt.msc) to inspect hardware state.", "Direct PnP status"));
                    }
                }
            facts.Insert(0, new("PnP device summary", $"{count} PnP devices across {byClass.Count} classes · {errors} error(s)", "Win32_PnPEntity", "Calculated", "Available"));
            foreach (var kv in byClass.OrderByDescending(k => k.Value).Take(25))
                facts.Add(new($"Device class · {kv.Key}", $"{kv.Value} device(s)", "Win32_PnPEntity", "Calculated", "Available"));
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Device Manager inventory", "Unavailable: " + e.GetType().Name, "Win32_PnPEntity", "Unavailable", "Unavailable"));
        }
        facts.Add(new("Safety boundary", "Device enable/disable and driver installation require Windows Device Manager (devmgmt.msc) with explicit user consent.", "Safety Guard", "Guidance", "Available"));
        return new DiagnosticReport("Device Manager", DateTimeOffset.UtcNow, facts, findings);
    }, token);

    public static Task<DiagnosticReport> ScanCpuTurboAsync(CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>();
        try
        {
            using var cpuSearcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name,NumberOfCores,NumberOfLogicalProcessors,CurrentClockSpeed,MaxClockSpeed,L2CacheSize,L3CacheSize,LoadPercentage,VirtualizationFirmwareEnabled FROM Win32_Processor");
            using var rows = cpuSearcher.Get();
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    facts.Add(new("Processor", row["Name"]?.ToString()?.Trim() ?? "Unavailable", "Win32_Processor", "Direct", "Available"));
                    facts.Add(new("Topology", $"{row["NumberOfCores"]} physical cores · {row["NumberOfLogicalProcessors"]} logical processors", "Win32_Processor", "Direct", "Available"));
                    facts.Add(new("Clock speed", $"{row["CurrentClockSpeed"]} MHz current / {row["MaxClockSpeed"]} MHz max rated (WMI nominal)", "Win32_Processor", "Measured", "Available"));
                    facts.Add(new("Cache", $"L2 {row["L2CacheSize"]} KiB · L3 {row["L3CacheSize"]} KiB", "Win32_Processor", "Direct", "Available"));
                    facts.Add(new("Virtualization firmware", row["VirtualizationFirmwareEnabled"]?.ToString() ?? "Unavailable", "Win32_Processor", "Direct", "Available"));
                }
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Processor topology", "Unavailable: " + e.GetType().Name, "Win32_Processor", "Unavailable", "Unavailable"));
        }

        try { facts.Add(new("Active power plan", PowerAction.Current(), "PowrProf", "Direct", "Available")); }
        catch { facts.Add(new("Active power plan", "Unavailable", "PowrProf", "Unavailable", "Unavailable")); }
        facts.AddRange(PowerPolicyDiagnostics.ReadPowerPolicyAndSource());

        // Read-only ACPI thermal zone probe — explicitly NEVER labeled as CPU die temperature!
        try
        {
            using var thermal = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName,CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            using var tRows = thermal.Get();
            var found = false;
            foreach (ManagementObject row in tRows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    if (row["CurrentTemperature"] is {} raw)
                    {
                        var celsius = (Convert.ToDouble(raw) / 10.0) - 273.15;
                        if (celsius is > 0 and < 125)
                        {
                            var zone = row["InstanceName"]?.ToString() ?? "Zone";
                            facts.Add(new($"ACPI board thermal zone ({zone})", $"{celsius:F1} °C (ACPI thermal zone; not guaranteed to be CPU die temperature)", "MSAcpi_ThermalZoneTemperature", "Measured", "Available"));
                            found = true;
                        }
                    }
                }
            if (!found) facts.Add(new("CPU die temperature", "Unavailable (no validated CPU die sensor; OEM ACPI thermal zones are not CPU die sensors and none were exposed)", "MSAcpi_ThermalZoneTemperature", "Unavailable", "Unavailable"));
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("CPU die temperature", "Unavailable (requires validated hardware sensor driver; ACPI thermal zone is not automatically CPU die temperature): " + e.GetType().Name, "MSAcpi_ThermalZoneTemperature", "Unavailable", "Unavailable"));
        }

        facts.Add(new("Safety policy", "HyperBoostX never modifies BIOS voltage, multiplier, or automated overclock settings.", "Safety Guard", "Guidance", "Available"));
        return new DiagnosticReport("CPU Turbo Diagnostics", DateTimeOffset.UtcNow, facts, []);
    }, token);

    public static async Task<DiagnosticReport> ScanCpuTurboTimelineAsync(CancellationToken token)
    {
        var baseReport = await ScanCpuTurboAsync(token).ConfigureAwait(false);
        var facts = baseReport.Facts.ToList();
        var samples = new List<string>();
        for (var index = 0; index < 4; index++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT CurrentClockSpeed,LoadPercentage FROM Win32_Processor");
                using var rows = searcher.Get();
                var row = rows.Cast<ManagementObject>().FirstOrDefault();
                if (row is not null)
                {
                    using (row)
                    {
                        samples.Add($"{DateTimeOffset.UtcNow:O}: {row["CurrentClockSpeed"] ?? "Unavailable"} MHz · load {row["LoadPercentage"] ?? "Unavailable"}%");
                    }
                }
                else samples.Add($"{DateTimeOffset.UtcNow:O}: Unavailable");
            }
            catch (Exception exception) when (exception is ManagementException or UnauthorizedAccessException or COMException)
            {
                samples.Add($"{DateTimeOffset.UtcNow:O}: Unavailable ({exception.GetType().Name})");
            }
            if (index < 3) await Task.Delay(TimeSpan.FromMilliseconds(500), token).ConfigureAwait(false);
        }
        var pdhSnap = await CpuTurboTelemetryProvider.SamplePerCoreAsync(token).ConfigureAwait(false);
        facts.AddRange(CpuTurboTelemetryProvider.ToFacts(pdhSnap));
        facts.Add(new("Clock/load timeline", string.Join("\n", samples), "Win32_Processor · 4 samples / 500 ms", "Measured", samples.Any(sample => sample.Contains("Unavailable", StringComparison.Ordinal)) ? "Limited" : "Available"));
        facts.Add(new("Turbo interpretation", "Clock samples are WMI current-clock observations. They do not prove turbo residency, multiplier state, voltage, throttling cause, or CPU-die temperature.", "Safety boundary", "Guidance", "Available"));
        return baseReport with { Center = "CPU Turbo Diagnostics", Facts = facts };
    }

    public static Task<DiagnosticReport> ScanWindowsUpdateHistoryAsync(CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>();

        // 1. Windows Update policy (WSUS), pending restart indicators, & service state (wuauserv)
        facts.AddRange(WindowsOperations.ReadWindowsUpdatePolicy());
        facts.AddRange(WindowsOperations.ReadPendingRestartIndicators());
        facts.Add(new("Update channel scope",
            "Separates WUA COM history (OS, Defender intelligence, and driver updates delivered via WUA) from Win32_QuickFixEngineering OS servicing hotfixes. Microsoft Store app updates are tracked separately by Microsoft Store.",
            "Windows Update provider boundary", "Guidance", "Available"));
        try
        {
            using var svcSearcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT State,StartMode,Status FROM Win32_Service WHERE Name='wuauserv'");
            using var svcRows = svcSearcher.Get();
            var foundSvc = false;
            foreach (ManagementObject row in svcRows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    foundSvc = true;
                    facts.Add(new("Windows Update service (wuauserv)", $"State: {row["State"]} · StartMode: {row["StartMode"]} · Status: {row["Status"]}", "Win32_Service", "Direct", "Available"));
                }
            if (!foundSvc) facts.Add(new("Windows Update service (wuauserv)", "Service record not returned", "Win32_Service", "Unavailable", "Unavailable"));
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Windows Update service (wuauserv)", "Unavailable: " + e.GetType().Name, "Win32_Service", "Unavailable", "Unavailable"));
        }

        // 2. Real Windows Update Agent (WUA) COM history (Microsoft.Update.Session)
        try
        {
            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (sessionType is not null)
            {
                dynamic session = Activator.CreateInstance(sessionType)!;
                dynamic searcher = session.CreateUpdateSearcher();
                int totalCount = (int)searcher.GetTotalHistoryCount();
                int take = Math.Min(totalCount, 25);
                facts.Add(new("Windows Update Agent (WUA) history", $"{totalCount} total update history record(s) exposed by WUA (showing latest {take})", "COM Microsoft.Update.Session", "Direct", "Available"));
                if (take > 0)
                {
                    dynamic history = searcher.QueryHistory(0, take);
                    int count = (int)history.Count;
                    for (int i = 0; i < count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        dynamic entry = history[i];
                        string title = Convert.ToString(entry.Title) ?? "Update";
                        DateTime date = Convert.ToDateTime(entry.Date);
                        int resCode = Convert.ToInt32(entry.ResultCode);
                        int hresult = Convert.ToInt32(entry.HResult);
                        string resultLabel = resCode switch
                        {
                            1 => "InProgress",
                            2 => "Succeeded",
                            3 => "SucceededWithErrors",
                            4 => "Failed",
                            5 => "Aborted",
                            _ => $"Code {resCode}"
                        };
                        var hrNote = hresult != 0 ? $" · HRESULT 0x{hresult:X8}" : "";
                        facts.Add(new($"WUA · {title}", $"{resultLabel} · {date.ToLocalTime():yyyy-MM-dd HH:mm}{hrNote}", "COM Microsoft.Update.Session", "Direct", "Available"));
                    }
                }
            }
            else
            {
                facts.Add(new("Windows Update Agent (WUA) history", "Unavailable (Microsoft.Update.Session COM ProgID not registered)", "COM Microsoft.Update.Session", "Unavailable", "Unavailable"));
            }
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            facts.Add(new("Windows Update Agent (WUA) history", "Unavailable: " + e.GetType().Name, "COM Microsoft.Update.Session", "Unavailable", "Unavailable"));
        }

        // 3. Supplementary OS servicing hotfixes (QFE)
        facts.Add(new("Supplementary QFE scope",
            "Win32_QuickFixEngineering lists Windows OS servicing hotfixes (CBS/QFE) only; it is supplementary to Windows Update Agent (WUA) history.",
            "WMI provider boundary", "Guidance", "Available"));
        try
        {
            using var qfe = new ManagementObjectSearcher(@"root\cimv2", "SELECT HotFixID,Description,InstalledOn FROM Win32_QuickFixEngineering");
            using var rows = qfe.Get();
            var list = new List<(string Id, string Desc, string Date)>();
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    list.Add((row["HotFixID"]?.ToString() ?? "Unknown", row["Description"]?.ToString() ?? "OS HotFix", row["InstalledOn"]?.ToString() ?? "Unknown"));
                }
            facts.Add(new("OS servicing hotfixes (QFE)", $"{list.Count} QFE record(s) reported by Win32_QuickFixEngineering", "Win32_QuickFixEngineering", "Direct", "Available"));
            foreach (var (id, desc, date) in list.Take(15))
                facts.Add(new($"HotFix · {id}", $"{desc} · Installed {date}", "Win32_QuickFixEngineering", "Direct", "Available"));
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("OS servicing hotfixes (QFE)", "Unavailable: " + e.GetType().Name, "Win32_QuickFixEngineering", "Unavailable", "Unavailable"));
        }

        facts.Add(new("Update safety policy", "HyperBoostX never permanently disables Windows Update or Defender.", "Safety Guard", "Guidance", "Available"));
        return new DiagnosticReport("Windows Update", DateTimeOffset.UtcNow, facts, []);
    }, token);

    public static async Task<DiagnosticReport> ScanGpuWorkloadAdvisoryAsync(CancellationToken token)
    {
        var facts = new List<Fact>();
        var adapters = GpuTelemetryProvider.DetectAdapters();
        var nvSensors = await GpuTelemetryProvider.ReadNvidiaSensorsAsync(token);

        foreach (var adapter in adapters)
        {
            facts.Add(new($"GPU adapter · {adapter.Name}", $"{adapter.Vendor} · Driver {adapter.Driver} · Status {adapter.Status}", "Win32_VideoController + PCI Vendor ID", "Direct", "Available"));
            if (adapter.Vendor == "NVIDIA")
            {
                // Bind NVIDIA VRAM/sensors strictly to the matching NVIDIA adapter name!
                var matched = nvSensors.FirstOrDefault(s =>
                    string.Equals(s.Name, adapter.Name, StringComparison.OrdinalIgnoreCase) ||
                    adapter.Name.Contains(s.Name, StringComparison.OrdinalIgnoreCase) ||
                    s.Name.Contains(adapter.Name, StringComparison.OrdinalIgnoreCase));
                if (matched is not null)
                {
                    facts.Add(new($"{adapter.Name} · Bound NVIDIA sensors",
                        $"Adapter '{matched.Name}' · Util {(matched.UtilizationPercent is {} u ? $"{u:F0}%" : "N/A")} · VRAM {(matched.VramUsedMiB is {} used && matched.VramTotalMiB is {} tot ? $"{used:F0}/{tot:F0} MiB" : "N/A")} · Clock {(matched.ClockMHz is {} clk ? $"{clk:F0} MHz" : "N/A")} · Temp {(matched.TemperatureC is {} t ? $"{t:F0} °C" : "N/A")}",
                        matched.Provider, "Measured", "Available"));
                    if (matched.VramUsedMiB is {} u2 && matched.VramTotalMiB is {} t2 && t2 > 0)
                    {
                        var pct = u2 / t2 * 100;
                        facts.Add(new($"{adapter.Name} · VRAM pressure",
                            pct >= 85 ? $"High ({pct:F1}% allocated on {matched.Name}) — lower texture quality or close GPU-heavy overlays" : $"Normal ({pct:F1}% allocated on {matched.Name})",
                            "Calculated from adapter-bound nvidia-smi", "Calculated", "Available"));
                    }
                }
                else
                {
                    facts.Add(new($"{adapter.Name} · NVIDIA telemetry", "Unavailable (no matching nvidia-smi adapter identity responded)", "GpuTelemetryProvider", "Unavailable", "Unavailable"));
                }
            }
            else
            {
                facts.Add(new($"{adapter.Name} · {adapter.Vendor} vendor telemetry", "Unavailable (Windows WMI does not provide reliable live VRAM/clock/temp for non-NVIDIA adapters without vendor SDK)", "Provider boundary", "Unavailable", "Unavailable"));
            }
        }

        if (adapters.Count == 0)
            facts.Add(new("GPU adapters", "No Win32_VideoController adapters reported", "Win32_VideoController", "Unavailable", "Unavailable"));

        facts.AddRange(GpuDxgiDiagnostics.ToFacts());
        facts.AddRange(GpuTelemetryProvider.ScanShaderCaches(token));
        facts.AddRange(StorageAndCreatorDiagnostics.VendorDriverLinks());
        return new DiagnosticReport("GPU AI Assistant", DateTimeOffset.UtcNow, facts, []);
    }

    public static Task<DiagnosticReport> ScanWindowsServicesOnlyAsync(CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>
        {
            new("Services scope", "Read-only Win32_Service inventory. Critical Windows, security, networking, and boot services are never stopped or disabled.", "Safety Guard", "Guidance", "Available")
        };
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name,DisplayName,State,StartMode FROM Win32_Service");
            using var rows = searcher.Get();
            var running = 0; var stopped = 0; var auto = 0;
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    var state = row["State"]?.ToString() ?? "Unknown";
                    var startMode = row["StartMode"]?.ToString() ?? "Unknown";
                    if (state == "Running") running++; else stopped++;
                    if (startMode == "Auto") auto++;
                    if (facts.Count < 250)
                        facts.Add(new($"Service · {row["DisplayName"] ?? row["Name"]}", $"{row["Name"]} · State: {state} · StartMode: {startMode}", "Win32_Service", "Direct", "Available"));
                }
            facts.Insert(0, new("Windows Services summary", $"{running + stopped} services · {running} Running · {stopped} Stopped · {auto} Auto-start", "Win32_Service", "Calculated", "Available"));
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Windows Services", "Unavailable: " + e.GetType().Name, "Win32_Service", "Unavailable", "Unavailable"));
        }
        return new DiagnosticReport("Windows Services", DateTimeOffset.UtcNow, facts, []);
    }, token);

    public static Task<DiagnosticReport> ScanScheduledTasksOnlyAsync(CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>
        {
            new("Scheduled Tasks scope", "Read-only MSFT_ScheduledTask inventory. Task trigger attribution and elevated task mutations are not performed.", "Safety Guard", "Guidance", "Available")
        };
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\TaskScheduler", "SELECT TaskName,TaskPath,State FROM MSFT_ScheduledTask");
            using var rows = searcher.Get();
            var total = 0; var ready = 0; var disabled = 0;
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    total++;
                    var stateVal = row["State"]?.ToString() ?? "Unknown";
                    var stateLabel = stateVal switch { "1" => "Disabled", "2" => "Queued", "3" => "Ready", "4" => "Running", _ => stateVal };
                    if (stateLabel == "Ready") ready++; else if (stateLabel == "Disabled") disabled++;
                    if (facts.Count < 250)
                        facts.Add(new($"Task · {row["TaskName"]}", $"Path: {row["TaskPath"]} · State: {stateLabel}", "MSFT_ScheduledTask", "Direct", "Available"));
                }
            facts.Insert(0, new("Scheduled Tasks summary", $"{total} tasks · {ready} Ready · {disabled} Disabled", "MSFT_ScheduledTask", "Calculated", "Available"));
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Scheduled Tasks", "Unavailable: " + e.GetType().Name, "MSFT_ScheduledTask", "Unavailable", "Unavailable"));
        }
        return new DiagnosticReport("Scheduled Tasks", DateTimeOffset.UtcNow, facts, []);
    }, token);
}
