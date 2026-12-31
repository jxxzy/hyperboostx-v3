using System.Diagnostics;
using System.Management;
using System.Security;
using Microsoft.Win32;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record RgbSoftwareSignature(string Vendor,string Product,IReadOnlyList<string> Patterns);

public static class VendorSoftwareDetection
{
    private static readonly RgbSoftwareSignature[] RgbSignatures=
    [
        new("Corsair","iCUE",["icue","corsair.service"]),
        new("ASUS","Armoury Crate / Aura",["armoury crate","armourycrate","lightingservice","aura service"]),
        new("MSI","MSI Center / Mystic Light",["msi center","msicenter","mystic light","ledkeeper","lightkeeperservice"]),
        new("Razer","Synapse / Chroma",["razer synapse","razersynapse","razer chroma","razersynapseservice"]),
        new("Logitech","G HUB",["logitech g hub","lghub"]),
        new("OpenRGB","OpenRGB",["openrgb"]),
        new("Whirlwind FX","SignalRGB",["signalrgb","whirlwindfx"]),
        new("GIGABYTE","RGB Fusion",["rgb fusion","rgbfusion"]),
        new("ASRock","Polychrome RGB",["polychrome","asrpolychrome"]),
        new("NZXT","CAM",["nzxt cam","nzxtcam"]),
        new("Cooler Master","MasterPlus+",["masterplus","coolermaster masterplus"])
    ];

    public static RgbSoftwareSignature? ClassifyRgb(string? value)
    {
        if(string.IsNullOrWhiteSpace(value))return null;
        return RgbSignatures.FirstOrDefault(signature=>signature.Patterns.Any(pattern=>value.Contains(pattern,StringComparison.OrdinalIgnoreCase)));
    }

    public static Task<DiagnosticReport> ScanRgbAsync(CancellationToken token)=>Task.Run(()=>ScanRgb(token),token);

    private static async Task<DiagnosticReport> ScanRgb(CancellationToken token)
    {
        var observations=new List<(RgbSoftwareSignature Signature,string Source,string Identity,string State)>();var issues=new List<Fact>();
        var processSamples=new List<(int ProcessId,RgbSoftwareSignature Signature,string Identity,TimeSpan Cpu,long WorkingSet,long Timestamp)>();
        void Observe(string source,string identity,string state){var signature=ClassifyRgb(identity);if(signature is not null)observations.Add((signature,source,identity,state));}
        foreach(var process in Process.GetProcesses())
        {
            using(process)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var signature=ClassifyRgb(process.ProcessName);
                    if(signature is not null)processSamples.Add((process.Id,signature,process.ProcessName,process.TotalProcessorTime,process.WorkingSet64,Stopwatch.GetTimestamp()));
                }
                catch(Exception exception) when(exception is InvalidOperationException or System.ComponentModel.Win32Exception){issues.Add(new("Process inspection issue",ReportExport.Redact(exception.Message),"System.Diagnostics.Process","Unavailable","Unavailable"));}
            }
        }
        if(processSamples.Count>0)
        {
            await Task.Delay(500,token);
            foreach(var sample in processSamples)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    using var process=Process.GetProcessById(sample.ProcessId);var elapsed=Stopwatch.GetElapsedTime(sample.Timestamp);var cpuDelta=process.TotalProcessorTime-sample.Cpu;
                    var cpu=elapsed.TotalMilliseconds<=0?0:Math.Clamp(cpuDelta.TotalMilliseconds/(elapsed.TotalMilliseconds*Math.Max(1,Environment.ProcessorCount))*100,0,100);
                    observations.Add((sample.Signature,"Running process",sample.Identity,$"Running · PID {sample.ProcessId} · interval CPU {cpu:F2}% · working set {FileAnalysisFormatting.Size(process.WorkingSet64)}"));
                }
                catch(Exception exception) when(exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {issues.Add(new("RGB process ended during sampling",ReportExport.Redact(exception.Message),$"PID {sample.ProcessId}","Unavailable","Unavailable"));}
            }
        }
        try
        {
            using var searcher=new ManagementObjectSearcher(new ManagementScope(@"\\.\root\cimv2"),new ObjectQuery("SELECT Name,DisplayName,State,PathName FROM Win32_Service"),new System.Management.EnumerationOptions{ReturnImmediately=false,Rewindable=false,Timeout=TimeSpan.FromSeconds(10)});using var rows=searcher.Get();
            foreach(ManagementObject row in rows){using(row){token.ThrowIfCancellationRequested();var name=$"{row["Name"]} {row["DisplayName"]} {row["PathName"]}";Observe("Windows service",name,$"{row["State"]??"Unknown"} · {row["DisplayName"]??row["Name"]}");}}
        }
        catch(Exception exception) when(exception is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {issues.Add(new("Service inventory unavailable",ReportExport.Redact(exception.Message),"Win32_Service","Unavailable","Unavailable"));}
        foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var baseKey=RegistryKey.OpenBaseKey(hive,view);using var uninstall=baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");if(uninstall is null)continue;
                foreach(var subName in uninstall.GetSubKeyNames()){token.ThrowIfCancellationRequested();using var sub=uninstall.OpenSubKey(subName);var display=sub?.GetValue("DisplayName")?.ToString();if(display is not null)Observe("Installed application",display,$"Installed · {display}");}
            }
            catch(Exception exception) when(exception is UnauthorizedAccessException or SecurityException or IOException)
            {issues.Add(new("Application inventory issue",ReportExport.Redact(exception.Message),$"{hive} {view} uninstall registry","Unavailable","Unavailable"));}
        }
        var distinct=observations.GroupBy(item=>$"{item.Signature.Vendor}|{item.Signature.Product}|{item.Source}|{item.Identity}",StringComparer.OrdinalIgnoreCase).Select(group=>group.First()).OrderBy(item=>item.Signature.Vendor).ThenBy(item=>item.Signature.Product).ToArray();
        var facts=distinct.Select(item=>new Fact(item.Signature.Product,item.State,$"{item.Source} · {item.Signature.Vendor}","Direct","Available")).Concat(issues).ToList();
        if(distinct.Length==0)facts.Insert(0,new("RGB control software","No supported signature observed","Processes, Win32_Service and uninstall registry","Direct","Available"));
        var activeControllers=distinct.Where(item=>(item.Source=="Running process"||item.Source=="Windows service")&&item.State.StartsWith("Running",StringComparison.OrdinalIgnoreCase)).Select(item=>item.Signature.Product).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var findings=activeControllers.Length>1?new[]{new Finding("Multiple RGB controllers observed",string.Join(", ",activeControllers),"Review vendor utilities for overlapping device ownership. HyperBoostX did not stop or reconfigure them.","Direct process/service inventory")}:Array.Empty<Finding>();
        return new("RGB Software Detector",DateTimeOffset.UtcNow,facts,findings);
    }

    private sealed record VendorCatalogEntry(string Vendor, string[] Patterns, string CoolingNote, string OfficialSupportUrl);

    private static readonly VendorCatalogEntry[] HardwareVendors =
    [
        new("MSI", ["msi", "mystic light", "ledkeeper", "lightkeeper", "frozr", "dragon center"], "Protected: MSI Center / Frozr AI Cooling / pump controls", "https://www.msi.com/support"),
        new("ASUS", ["asus", "armoury crate", "armourycrate", "lightingservice", "aura service", "fan xpert"], "Protected: Armoury Crate / Fan Xpert cooling controls", "https://www.asus.com/support/"),
        new("Corsair", ["corsair", "icue", "linksystem"], "Protected: iCUE fan/pump/AIO cooling services", "https://www.corsair.com/us/en/s/downloads"),
        new("NZXT", ["nzxt", "cam_helper", "nzxt cam"], "Protected: NZXT CAM Kraken pump/fan controls", "https://nzxt.com/software/cam"),
        new("Lian Li", ["lian li", "lianli", "l-connect", "lconnect"], "Protected: L-Connect fan/LCD/pump controls", "https://lian-li.com/l-connect3/"),
        new("Logitech", ["logitech", "lghub", "g hub"], "Peripheral suite; never stopped automatically", "https://support.logi.com/"),
        new("Razer", ["razer", "synapse", "chroma"], "Peripheral/lighting suite; never stopped automatically", "https://www.razer.com/synapse-3"),
        new("Gigabyte", ["gigabyte", "gcc", "rgb fusion", "aorus", "siv"], "Protected: GCC / Smart Fan cooling controls", "https://www.gigabyte.com/Support")
    ];

    public static Task<DiagnosticReport> ScanHardwareVendorsAsync(CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>
        {
            new("Vendor center policy", "Read-only inventory across 8 major hardware vendors (MSI, ASUS, Corsair, NZXT, Lian Li, Logitech, Razer, Gigabyte). Cooling/fan/pump software is excluded from modification; no vendor SDK is bundled.", "Safety Guard", "Guidance", "Available")
        };

        var hwNames = new List<string>();
        foreach (var (scope, query, label) in new[]
        {
            (@"root\cimv2", "SELECT Manufacturer,Product FROM Win32_BaseBoard", "Motherboard"),
            (@"root\cimv2", "SELECT Manufacturer,Model FROM Win32_ComputerSystem", "System"),
            (@"root\cimv2", "SELECT Name,AdapterCompatibility FROM Win32_VideoController", "GPU")
        })
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(scope, query);
                using var rows = searcher.Get();
                foreach (ManagementObject row in rows)
                    using (row)
                    {
                        token.ThrowIfCancellationRequested();
                        var text = string.Join(" ", row.Properties.Cast<PropertyData>().Select(p => p.Value?.ToString() ?? "")).Trim();
                        if (!string.IsNullOrWhiteSpace(text)) hwNames.Add($"{label}: {text}");
                    }
            }
            catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }
        }

        var procNames = new List<string>();
        foreach (var p in Process.GetProcesses())
            using (p) { try { procNames.Add(p.ProcessName); } catch { } }

        var svcNames = new List<string>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name,DisplayName,State FROM Win32_Service");
            using var rows = searcher.Get();
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    svcNames.Add($"{row["Name"]} ({row["State"]}) {row["DisplayName"]}");
                }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }

        var appNames = new List<string>();
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;
                foreach (var subName in uninstall.GetSubKeyNames().Take(400))
                {
                    using var sub = uninstall.OpenSubKey(subName);
                    var display = sub?.GetValue("DisplayName")?.ToString();
                    var pub = sub?.GetValue("Publisher")?.ToString() ?? "";
                    if (!string.IsNullOrWhiteSpace(display)) appNames.Add($"{display} ({pub})");
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException) { }
        }

        var driverNames = new List<string>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT DeviceName,DriverProviderName FROM Win32_PnPSignedDriver");
            using var rows = searcher.Get();
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    var dn = $"{row["DeviceName"]} · {row["DriverProviderName"]}";
                    if (dn.Length > 4) driverNames.Add(dn);
                    if (driverNames.Count >= 300) break;
                }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }

        var activeVendors = new List<string>();
        foreach (var entry in HardwareVendors)
        {
            token.ThrowIfCancellationRequested();
            bool Match(string s) => entry.Patterns.Any(pat => s.Contains(pat, StringComparison.OrdinalIgnoreCase));
            var hw = hwNames.Where(Match).Take(2).ToArray();
            var apps = appNames.Where(Match).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToArray();
            var procs = procNames.Where(Match).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToArray();
            var svcs = svcNames.Where(Match).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToArray();
            var drvs = driverNames.Where(Match).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();

            var detected = hw.Length > 0 || apps.Length > 0 || procs.Length > 0 || svcs.Length > 0 || drvs.Length > 0;
            if (procs.Length > 0 || svcs.Any(s => s.Contains("(Running)", StringComparison.OrdinalIgnoreCase)))
                activeVendors.Add(entry.Vendor);

            var summary = detected
                ? $"HW: {(hw.Length > 0 ? string.Join("; ", hw) : "None")} | Apps: {apps.Length} | Procs: {procs.Length} | Services: {svcs.Length} | Drivers: {drvs.Length} | {entry.CoolingNote} | Official: {entry.OfficialSupportUrl}"
                : $"Not detected locally | {entry.CoolingNote} | Official: {entry.OfficialSupportUrl}";
            facts.Add(new($"Vendor · {entry.Vendor}", summary, "WMI/Registry/Process/Driver inventory (read-only)", detected ? "Direct" : "Direct", "Available"));
        }

        var findings = activeVendors.Count > 1
            ? new[] { new Finding("Multiple vendor control suites active", string.Join(", ", activeVendors), "Multiple running vendor suites may compete for RGB or monitoring endpoints. HyperBoostX never stops cooling or vendor services automatically.", "Direct process/service inventory") }
            : Array.Empty<Finding>();

        return new DiagnosticReport("Hardware Vendor Center", DateTimeOffset.UtcNow, facts, findings);
    }, token);

    public sealed record VendorSuiteRow(
        string Vendor,
        string Status,
        int ProcessCount,
        int ServiceCount,
        int InstalledApps,
        double MemoryMiB,
        bool CoolingProtected,
        string ConflictNote,
        string OfficialPortalUrl);

    public static Task<IReadOnlyList<VendorSuiteRow>> ScanVendorRowsAsync(CancellationToken token) => Task.Run(() =>
    {
        var procs = new List<(string Name, double MemMiB)>();
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                try { procs.Add((p.ProcessName, p.WorkingSet64 / 1_048_576d)); }
                catch { }
            }

        var svcs = new List<string>();
        try
        {
            using var s = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name,DisplayName,State FROM Win32_Service");
            using var rows = s.Get();
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    svcs.Add($"{row["Name"]} {row["DisplayName"]} ({row["State"]})");
                }
        }
        catch { }

        var apps = new List<string>();
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;
                foreach (var subName in uninstall.GetSubKeyNames().Take(400))
                {
                    using var sub = uninstall.OpenSubKey(subName);
                    var display = sub?.GetValue("DisplayName")?.ToString();
                    if (!string.IsNullOrWhiteSpace(display)) apps.Add(display);
                }
            }
            catch { }
        }

        var catalog = new (string Vendor, string[] Patterns, bool Cooling, string Url)[]
        {
            ("NVIDIA", ["nvidia", "geforce", "nvcontainer"], false, "https://www.nvidia.com/Download/index.aspx"),
            ("AMD", ["radeon", "amd ", "adrenalin", "amdrsserv"], false, "https://www.amd.com/en/support"),
            ("Intel", ["intel", "igfx", "arc control"], false, "https://www.intel.com/content/www/us/en/download-center/home.html"),
            ("MSI", ["msi center", "msicenter", "mystic light", "ledkeeper", "frozr"], true, "https://www.msi.com/support"),
            ("ASUS", ["asus", "armoury crate", "armourycrate", "lightingservice", "fan xpert"], true, "https://www.asus.com/support/"),
            ("Corsair", ["corsair", "icue", "linksystem"], true, "https://www.corsair.com/us/en/s/downloads"),
            ("NZXT", ["nzxt", "cam_helper", "nzxt cam"], true, "https://nzxt.com/software/cam"),
            ("Lian Li", ["lian li", "lianli", "l-connect", "lconnect"], true, "https://lian-li.com/l-connect3/"),
            ("Logitech", ["logitech", "lghub", "g hub"], false, "https://support.logi.com/"),
            ("Razer", ["razer", "synapse", "chroma"], false, "https://www.razer.com/synapse-3"),
            ("Gigabyte", ["gigabyte", "gcc", "rgb fusion", "aorus"], true, "https://www.gigabyte.com/Support")
        };

        var result = new List<VendorSuiteRow>(catalog.Length);
        var activeCount = 0;
        foreach (var entry in catalog)
        {
            token.ThrowIfCancellationRequested();
            bool Match(string s) => entry.Patterns.Any(pat => s.Contains(pat, StringComparison.OrdinalIgnoreCase));
            var mp = procs.Where(x => Match(x.Name)).ToArray();
            var ms = svcs.Where(Match).ToArray();
            var ma = apps.Where(Match).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var mem = Math.Round(mp.Sum(x => x.MemMiB), 1);
            var running = mp.Length > 0 || ms.Any(x => x.Contains("(Running)", StringComparison.OrdinalIgnoreCase));
            if (running) activeCount++;
            var status = running ? "Active" : (ma.Length > 0 || ms.Length > 0 ? "Installed (Idle)" : "Not Detected");
            result.Add(new(entry.Vendor, status, mp.Length, ms.Length, ma.Length, mem, entry.Cooling, "", entry.Url));
        }

        if (activeCount > 1)
        {
            for (var i = 0; i < result.Count; i++)
            {
                if (result[i].Status == "Active")
                    result[i] = result[i] with { ConflictNote = "Multiple active vendor suites detected; review overlapping RGB/sensor utilities." };
            }
        }
        return (IReadOnlyList<VendorSuiteRow>)result.AsReadOnly();
    }, token);
}
