using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public static class StorageAndCreatorDiagnostics
{
    public static Fact QueryRecycleBin()
    {
        try
        {
            var info = new ShQueryRbInfo { Size = (uint)Marshal.SizeOf<ShQueryRbInfo>() };
            var hr = SHQueryRecycleBinW(null, ref info);
            if (hr != 0) return new("Recycle Bin", "Unavailable", $"SHQueryRecycleBinW HRESULT 0x{hr:X8}", "Unavailable", "Unavailable");
            return new("Recycle Bin", $"{info.Items:N0} item(s) · {info.Bytes / 1048576d:F1} MiB (read-only; use Windows Storage Settings or Recycle Bin to empty)", "Win32 SHQueryRecycleBinW", "Measured", "Available");
        }
        catch (Exception exception) when (exception is SEHException or ExternalException or UnauthorizedAccessException)
        {
            return new("Recycle Bin", "Unavailable", $"SHQueryRecycleBinW: {exception.GetType().Name}", "Unavailable", "Unavailable");
        }
    }

    public static IReadOnlyList<Fact> ReadStorageReliability(CancellationToken token)
    {
        var facts = new List<Fact>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                "SELECT DeviceId,Temperature,Wear,ReadErrorsTotal,WriteErrorsTotal,PowerOnHours FROM MSFT_StorageReliabilityCounter");
            using var rows = searcher.Get();
            var count = 0;
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    if (++count > 32) break;
                    var id = row["DeviceId"]?.ToString() ?? count.ToString();
                    var temp = row["Temperature"] is {} t && Convert.ToInt32(t) > 0 ? $"{t} °C" : "Unavailable";
                    var wear = row["Wear"] is {} w ? $"{w}%" : "Unavailable";
                    var powerOn = row["PowerOnHours"] is {} h ? $"{h} h" : "Unavailable";
                    var readErr = row["ReadErrorsTotal"]?.ToString() ?? "Unavailable";
                    var writeErr = row["WriteErrorsTotal"]?.ToString() ?? "Unavailable";
                    facts.Add(new($"SMART / NVMe counter · Disk {id}", $"Temp {temp} · Wear {wear} · Power-on {powerOn} · ReadErr {readErr} · WriteErr {writeErr}", "MSFT_StorageReliabilityCounter", "Measured", "Available"));
                }
            if (count == 0)
                facts.Add(new("SMART / NVMe counters", "No reliability counter records exposed by storage driver or privilege level", "MSFT_StorageReliabilityCounter", "Unavailable", "Unavailable"));
        }
        catch (Exception exception) when (exception is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("SMART / NVMe counters", "Unavailable (requires supported drive driver / Administrator access): " + exception.GetType().Name, "MSFT_StorageReliabilityCounter", "Unavailable", "Unavailable"));
        }
        return facts;
    }

    public static IReadOnlyList<Fact> ReadCreatorCapabilities(CancellationToken token)
    {
        var facts = new List<Fact>();
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var obsRunning = Process.GetProcessesByName("obs64").Length > 0 || Process.GetProcessesByName("obs32").Length > 0;
        var obsConfig = Directory.Exists(Path.Combine(appData, "obs-studio"));
        facts.Add(new("OBS Studio", obsRunning ? "Running" : obsConfig ? "Configuration folder detected (not running)" : "Not detected", "Process API + %APPDATA%\\obs-studio", "Direct", "Available"));

        var slobsRunning = Process.GetProcessesByName("Streamlabs Desktop").Length > 0 || Process.GetProcessesByName("Streamlabs OBS").Length > 0;
        var slobsConfig = Directory.Exists(Path.Combine(appData, "slobs-client"));
        facts.Add(new("Streamlabs Desktop", slobsRunning ? "Running" : slobsConfig ? "Configuration folder detected (not running)" : "Not detected", "Process API + %APPDATA%\\slobs-client", "Direct", "Available"));

        var gpus = GpuTelemetryProvider.DetectAdapters();
        var sys32 = Environment.SystemDirectory;
        var hasNvidia = gpus.Any(g => g.Vendor == "NVIDIA");
        var hasAmd = gpus.Any(g => g.Vendor == "AMD");
        var hasIntel = gpus.Any(g => g.Vendor == "Intel");

        var nvencDll = File.Exists(Path.Combine(sys32, "nvEncodeAPI64.dll"));
        var amfDll = File.Exists(Path.Combine(sys32, "amfrt64.dll"));
        var qsvDll = File.Exists(Path.Combine(sys32, "libmfxhw64.dll")) || File.Exists(Path.Combine(sys32, "mfx64.dll")) || File.Exists(Path.Combine(sys32, "vpl.dll"));

        facts.Add(new("Hardware encoder · NVIDIA NVENC", hasNvidia && nvencDll ? "GPU + nvEncodeAPI64.dll present" : hasNvidia ? "NVIDIA GPU present; nvEncodeAPI64.dll not found" : "Not present", "Win32_VideoController + System32 runtime check", "Derived", "Available"));
        facts.Add(new("Hardware encoder · AMD AMF", hasAmd && amfDll ? "GPU + amfrt64.dll present" : hasAmd ? "AMD GPU present; amfrt64.dll not found" : "Not present", "Win32_VideoController + System32 runtime check", "Derived", "Available"));
        facts.Add(new("Hardware encoder · Intel Quick Sync", hasIntel && qsvDll ? "GPU + Media/VPL runtime present" : hasIntel ? "Intel GPU present; Quick Sync runtime DLL not found in System32" : "Not present", "Win32_VideoController + System32 runtime check", "Derived", "Available"));

        // Privacy consent store (strictly read-only — never opens camera or microphone!)
        facts.Add(ReadConsentStore("Microphone privacy policy", "microphone"));
        facts.Add(ReadConsentStore("Webcam privacy policy", "webcam"));
        facts.AddRange(ReadAudioAndCameraDevices(token));
        facts.AddRange(DetectAudioDjSoftware(token));
        return facts;
    }

    public static IReadOnlyList<Fact> ReadAudioAndCameraDevices(CancellationToken token)
    {
        var facts = new List<Fact>();
        try
        {
            using var audioSearcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name,Manufacturer,Status,StatusInfo FROM Win32_SoundDevice");
            using var rows = audioSearcher.Get();
            var count = 0;
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    count++;
                    facts.Add(new($"Audio device · {row["Name"]}", $"Manufacturer: {row["Manufacturer"] ?? "Unknown"} · Status: {row["Status"] ?? "Unknown"} (read-only; mic not opened)", "Win32_SoundDevice", "Direct", "Available"));
                }
            if (count == 0) facts.Add(new("Audio devices", "No Win32_SoundDevice endpoints reported", "Win32_SoundDevice", "Unavailable", "Unavailable"));
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Audio devices", "Unavailable: " + e.GetType().Name, "Win32_SoundDevice", "Unavailable", "Unavailable"));
        }

        try
        {
            using var camSearcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name,PNPClass,Status,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE PNPClass='Camera' OR PNPClass='Image'");
            using var rows = camSearcher.Get();
            var count = 0;
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    count++;
                    facts.Add(new($"Camera device · {row["Name"]}", $"Class: {row["PNPClass"]} · Status: {row["Status"] ?? "Unknown"} · ErrorCode: {row["ConfigManagerErrorCode"] ?? 0} (read-only; camera not opened)", "Win32_PnPEntity", "Direct", "Available"));
                }
            if (count == 0) facts.Add(new("Camera devices", "No camera/imaging devices detected", "Win32_PnPEntity", "Direct", "Available"));
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Camera devices", "Unavailable: " + e.GetType().Name, "Win32_PnPEntity", "Unavailable", "Unavailable"));
        }
        return facts;
    }

    public static IReadOnlyList<Fact> ReadBitLockerStatus(CancellationToken token)
    {
        var facts = new List<Fact>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftVolumeEncryption", "SELECT DriveLetter,ProtectionStatus,ConversionStatus FROM Win32_EncryptableVolume");
            using var rows = searcher.Get();
            var count = 0;
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    count++;
                    var drive = row["DriveLetter"]?.ToString() ?? "Volume";
                    var prot = Convert.ToInt32(row["ProtectionStatus"] ?? 0) switch { 0 => "Protection Off", 1 => "Protection On", 2 => "Unknown", _ => "Other" };
                    facts.Add(new($"BitLocker · {drive}", prot, "Win32_EncryptableVolume", "Direct", "Available"));
                }
            if (count == 0) facts.Add(new("BitLocker status", "No encryptable volumes reported", "Win32_EncryptableVolume", "Unavailable", "Unavailable"));
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("BitLocker status", "Unavailable (requires Administrator privileges or BitLocker WMI provider): " + e.GetType().Name, "Win32_EncryptableVolume", "Unavailable", "Unavailable"));
        }
        return facts;
    }

    public static IReadOnlyList<Fact> DetectAudioDjSoftware(CancellationToken token)
    {
        (string Name, string[] Processes)[] catalog =
        [
            ("FL Studio", ["fl64", "fl"]),
            ("Ableton Live", ["Ableton Live 12 Suite", "Ableton Live 11 Suite", "Ableton Live 12 Standard", "Ableton Live 11 Standard"]),
            ("Audacity", ["Audacity"]),
            ("REAPER", ["reaper"]),
            ("Voicemeeter", ["voicemeeter", "voicemeeterpro", "voicemeeter8", "voicemeeter8x64"]),
            ("VirtualDJ", ["virtualdj"]),
            ("rekordbox", ["rekordbox"]),
            ("Serato DJ", ["Serato DJ Pro", "Serato DJ Lite"]),
            ("Traktor", ["Traktor"])
        ];
        var running = new HashSet<string>(Process.GetProcesses().Select(p => { using (p) return p.ProcessName; }), StringComparer.OrdinalIgnoreCase);
        var detected = new List<string>();
        foreach (var (name, procs) in catalog)
        {
            token.ThrowIfCancellationRequested();
            if (procs.Any(running.Contains)) detected.Add(name);
        }
        return
        [
            new("Running Audio / DJ software", detected.Count > 0 ? string.Join(", ", detected) : "None currently running",
                "Process inventory (read-only; audio/MIDI devices not opened)", "Direct", "Available")
        ];
    }

    public static DiagnosticReport ScanHighMemoryProcesses(CancellationToken token)
    {
        var facts = new List<Fact>();
        var items = new List<(string Name, int Pid, long WorkingSet, long PrivateBytes)>();
        foreach (var proc in Process.GetProcesses())
        {
            using (proc)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    items.Add((proc.ProcessName, proc.Id, proc.WorkingSet64, proc.PrivateMemorySize64));
                }
                catch { }
            }
        }
        var top = items.OrderByDescending(i => i.WorkingSet).Take(15).ToArray();
        facts.Add(new("Memory Guard policy", "Read-only inspection. HyperBoostX never purges standby RAM, trims working sets, or terminates processes automatically.", "Safety policy", "Guidance", "Available"));
        foreach (var (name, pid, ws, priv) in top)
            facts.Add(new($"Process · {name} (PID {pid})", $"Working set {ws / 1048576d:F1} MiB · Private {priv / 1048576d:F1} MiB", "Windows Process API", "Measured", "Available"));
        return new("Smart Memory Guard", DateTimeOffset.UtcNow, facts, []);
    }

    public static DiagnosticReport AnalyzeErrorCode(string rawCode)
    {
        var code = (rawCode ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 64)
            throw new HbxException("HBX-REPAIR-0001: Enter a Windows or HyperBoostX error code (e.g., 0x80070005, 0x800F081F, HBX-SAFE-0006).");
        var normalized = code.ToUpperInvariant();
        var (category, meaning, guidance) = normalized switch
        {
            "0X80070005" or "E_ACCESSDENIED" => ("Permissions / UAC", "Access denied.", "Verify account permissions or run the supported Windows Settings/Recovery tool with Administrator consent. Never disable UAC or Defender."),
            "0X800F081F" => ("Windows Update / Servicing", "CBS_E_SOURCE_MISSING — component source files could not be found.", "Ensure Windows Update connectivity, then review official Microsoft DISM /RestoreHealth documentation from an elevated Windows Terminal."),
            "0X80070002" => ("Filesystem / Update", "ERROR_FILE_NOT_FOUND — a required file or update payload is missing.", "Verify disk free space, check Windows Update troubleshooter in Settings, and avoid deleting Windows system folders."),
            "0X80240022" => ("Windows Update", "WU_E_ALL_UPDATES_FAILED — update operation failed for all targeted updates.", "Check free space on C:, pending reboot status, and run Windows Update Troubleshooter in Windows Settings."),
            "0X80070422" => ("Windows Services", "ERROR_SERVICE_DISABLED — a required Windows service is disabled.", "Inspect Windows Services (read-only) and verify core update/network services were not disabled by third-party scripts."),
            "0X80070070" => ("Storage", "ERROR_DISK_FULL — insufficient disk space on the target volume.", "Use Storage Center and Duplicate & Large Files to identify large files safely before retrying."),
            "0X80070570" => ("Filesystem Integrity", "ERROR_FILE_CORRUPT — file or directory is corrupted and unreadable.", "Back up important data first, inspect Drive Optimization / SMART reliability counters, and run Windows drive error checking."),
            "0XC0000005" => ("Application / Memory", "STATUS_ACCESS_VIOLATION — application attempted an invalid memory access.", "Check GPU/chipset driver versions from official vendor sites, disable unstable overlays, and review Windows Event Viewer."),
            var s when s.StartsWith("HBX-SAFE-", StringComparison.Ordinal) => ("HyperBoostX Safety Guard", "Mutation blocked by Environment or Protection Safety Guard.", "HyperBoostX blocked the change intentionally to protect Windows security, Safe Mode, RDP, MDM, or critical system components."),
            var s when s.StartsWith("HBX-DNS-", StringComparison.Ordinal) => ("HyperBoostX DNS Action", "DNS adapter or preset validation error.", "Select an active IP-enabled adapter in Network Profiles and ensure Administrator consent is granted for DNS changes."),
            var s when s.StartsWith("HBX-PROC-", StringComparison.Ordinal) => ("HyperBoostX Process Priority", "Process identity validation or protection check rejected the target.", "Refresh the process list; protected Windows, security, anti-cheat, and cooling processes cannot be modified."),
            _ => ("General Lookup", "Unrecognized or application-specific code.", "Check Windows Event Viewer (Application/System logs) and official Microsoft Learn error code documentation. HyperBoostX does not execute automated repairs for unknown codes.")
        };
        return new("Repair & Troubleshooting", DateTimeOffset.UtcNow,
        [
            new("Error code", normalized, "User input", "Direct", "Available"),
            new("Category", category, "Offline error knowledge base", "Guidance", "Available"),
            new("Meaning", meaning, "Offline error knowledge base", "Guidance", "Available"),
            new("Safe recovery guidance", guidance, "HyperBoostX Safety Contract", "Guidance", "Available")
        ], []);
    }

    private static Fact ReadConsentStore(string label, string capability)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\{capability}");
            var value = key?.GetValue("Value")?.ToString();
            return new(label, value ?? "Unavailable", $"HKCU ConsentStore\\{capability} (read-only; capture device not opened)", value is null ? "Unavailable" : "Direct", value is null ? "Unavailable" : "Available");
        }
        catch (Exception exception) when (exception is SecurityException or UnauthorizedAccessException or IOException)
        {
            return new(label, "Unavailable", $"ConsentStore: {exception.GetType().Name}", "Unavailable", "Unavailable");
        }
    }

    public static IReadOnlyList<Fact> ReadBatteryHealth()
    {
        var facts = new List<Fact>();
        try
        {
            using var staticSearcher = new ManagementObjectSearcher(@"root\wmi", "SELECT DesignedCapacity FROM BatteryStaticData");
            using var fullSearcher = new ManagementObjectSearcher(@"root\wmi", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity");
            var design = staticSearcher.Get().Cast<ManagementObject>().Select(o => { using (o) return Convert.ToUInt64(o["DesignedCapacity"] ?? 0); }).FirstOrDefault();
            var full = fullSearcher.Get().Cast<ManagementObject>().Select(o => { using (o) return Convert.ToUInt64(o["FullChargedCapacity"] ?? 0); }).FirstOrDefault();
            if (design > 0 && full > 0)
            {
                var health = Math.Clamp(100d * full / design, 0, 100);
                facts.Add(new("Battery wear health", $"{health:F1}% ({full:N0} mWh full / {design:N0} mWh design)", "WMI root\\wmi BatteryStaticData + BatteryFullChargedCapacity", "Measured", "Available"));
            }
            else facts.Add(new("Battery wear health", "Unavailable (desktop PC or battery WMI capacity not exposed)", "WMI root\\wmi", "Unavailable", "Unavailable"));
        }
        catch (Exception exception) when (exception is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Battery wear health", "Unavailable (desktop PC or provider unavailable): " + exception.GetType().Name, "WMI root\\wmi", "Unavailable", "Unavailable"));
        }
        return facts;
    }

    public static IReadOnlyList<Fact> VendorDriverLinks()
    {
        var links = new List<Fact>();
        var vendors = GpuTelemetryProvider.DetectAdapters().Select(g => g.Vendor).Distinct(StringComparer.Ordinal).ToArray();
        if (vendors.Contains("NVIDIA")) links.Add(new("Official driver source · NVIDIA", "https://www.nvidia.com/drivers", "Official vendor URL (manual download only)", "Guidance"));
        if (vendors.Contains("AMD")) links.Add(new("Official driver source · AMD", "https://www.amd.com/en/support", "Official vendor URL (manual download only)", "Guidance"));
        if (vendors.Contains("Intel")) links.Add(new("Official driver source · Intel", "https://www.intel.com/content/www/us/en/download-center/home.html", "Official vendor URL (manual download only)", "Guidance"));
        links.Add(new("Driver safety policy", "HyperBoostX never downloads or installs drivers from third-party mirrors automatically.", "Safety Guard", "Guidance"));
        return links;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private struct ShQueryRbInfo { public uint Size; public long Bytes; public long Items; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? rootPath, ref ShQueryRbInfo info);
}
