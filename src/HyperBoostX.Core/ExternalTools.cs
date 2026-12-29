using System.Security.Cryptography;

namespace HyperBoostX.Core;

public sealed record ExternalToolDefinition(
    string ToolId,
    string Name,
    string Publisher,
    IReadOnlyList<string> ExecutableNames,
    string LicenseStatus,
    IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> SupportedFormats,
    string OfficialUrl,
    bool MayBundle,
    IReadOnlyList<string> MenuGroups,
    string PrivacyNotice,
    string FallbackNativeFeature,
    IReadOnlyList<string> ExpectedPublishers);

public sealed record ExternalToolObservation(
    string ToolId,
    string Name,
    string Publisher,
    string Status,
    string DetectedPath,
    string Version,
    string Sha256,
    string LicenseStatus,
    IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> SupportedFormats,
    string OfficialUrl,
    DateTimeOffset ObservedAt,
    string Source,
    string SignatureStatus = "Not checked",
    string PrivacyNotice = "",
    string FallbackNativeFeature = "",
    IReadOnlyList<string>? MenuGroups = null,
    bool Removed = false,
    string IntegrationStatus = "")
{
    public string CapabilitiesDisplay => string.Join(", ", Capabilities);
    public string SupportedFormatsDisplay => SupportedFormats.Count == 0 ? "Handoff only" : string.Join(", ", SupportedFormats);
    public string MenuGroupsDisplay => MenuGroups is { Count: > 0 } ? string.Join(", ", MenuGroups) : "General";
    public string EffectiveIntegrationStatus => string.IsNullOrWhiteSpace(IntegrationStatus) ? Status : IntegrationStatus;
}

public sealed record ExternalEvidenceRecord(
    string Id,
    string ToolId,
    string ToolName,
    string Format,
    string RedactedSource,
    string Sha256,
    long Bytes,
    DateTimeOffset ImportedAt);

public sealed record ExternalToolPreferences(
    HashSet<string> RemovedToolIds,
    List<ExternalEvidenceRecord> ImportedHistory);

public sealed record ExternalEvidenceImport(
    string ToolId,
    string SourcePath,
    string Format,
    long Bytes,
    string Sha256,
    DateTimeOffset ImportedAt,
    DiagnosticReport Report);

public static class ExternalToolPolicy
{
    public const bool NoSilentDownload = true;
    public const bool NoArbitraryCommand = true;
    public const bool NoArbitraryDllLoading = true;
    public const bool NoDllInjection = true;
    public static readonly TimeSpan DefaultDetectionTimeout = TimeSpan.FromSeconds(15);

    private static readonly string[] AllowedExtensions = [".csv", ".json", ".txt", ".log", ".etl", ".html", ".xml", ".hml"];
    private static readonly string[] AllowedStatuses =
    [
        "Detected", "DetectedButNoAdapter", "DetectedButLicenseRequired",
        "ImportedEvidenceOnly", "LiveProviderReady", "HandoffOnly",
        "Missing", "Unsupported", "License Required",
        "PublisherMismatch", "Unsigned", "InvalidEvidence"
    ];

    public static bool IsValidStatus(string status) => AllowedStatuses.Contains(status, StringComparer.Ordinal);
    public static bool IsAllowedEvidenceExtension(string extension) => AllowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);

    public static string ValidateOfficialWebsite(string toolId, string url)
    {
        var definition = ExternalToolRegistry.For(toolId);
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(url, definition.OfficialUrl, StringComparison.Ordinal))
        {
            throw new HbxException($"HBX-TOOL-0006: Official URL for '{definition.Name}' must be the registered HTTPS URL.");
        }
        return uri.AbsoluteUri;
    }

    public static string ValidateExecutableLaunch(string toolId, string detectedPath, bool userConsented)
    {
        if (!userConsented)
            throw new HbxException("HBX-TOOL-0010: Explicit user consent is required before launching an external application.");
        if (string.IsNullOrWhiteSpace(detectedPath))
            throw new HbxException("HBX-TOOL-0011: External executable path is empty.");
        var definition = ExternalToolRegistry.For(toolId);
        var full = SafePaths.Local(detectedPath);
        if (!File.Exists(full))
            throw new HbxException($"HBX-TOOL-0012: Executable for '{definition.Name}' was not found locally.");
        if (!string.Equals(Path.GetExtension(full), ".exe", StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-TOOL-0013: Only allowlisted .exe executables may be launched.");
        var fileName = Path.GetFileName(full);
        if (!definition.ExecutableNames.Any(name => string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase)))
            throw new HbxException($"HBX-TOOL-0013: '{fileName}' is not in the allowlist for '{definition.Name}'.");
        return full;
    }

    public static bool ValidateBundlingAllowed(string toolId)
    {
        var definition = ExternalToolRegistry.For(toolId);
        return definition.MayBundle && !string.Equals(definition.LicenseStatus, "License Required", StringComparison.OrdinalIgnoreCase);
    }
}

public static class ExternalToolRegistry
{
    public static IReadOnlyList<ExternalToolDefinition> Definitions { get; } =
    [
        new("presentmon", "Intel PresentMon", "Intel",
            ["PresentMon.exe", "PresentMon-2.3.1-x64.exe", "PresentMon-2.4.0-x64.exe"],
            "Review MIT notice before bundling",
            ["FPS", "frametime", "GPU/CPU/display latency", "ETW"],
            ["CSV", "ETL"],
            "https://github.com/GameTechDev/PresentMon",
            false,
            ["FPS"],
            "Reads local ETW/CSV capture files only; never injects DLLs into games or uploads captures.",
            "Stutter Analyzer CSV import & PresentMonCapture session controller",
            ["Intel"]),

        new("capframex", "CapFrameX", "CXWorld",
            ["CapFrameX.exe"],
            "External application; do not bundle",
            ["FPS", "frametime", "percentiles", "stutter", "comparison"],
            ["CSV", "JSON"],
            "https://github.com/CXWorld/CapFrameX",
            false,
            ["FPS"],
            "Imports user-exported CapFrameX CSV/JSON locally; original files are never modified.",
            "Stutter Analyzer CSV metrics (Average FPS, 1%/0.1% lows, P95/P99/P99.9)",
            ["CXWorld", "CapFrameX"]),

        new("ocat", "AMD OCAT", "AMD GPUOpen",
            ["OCAT.exe", "OCATOverlay.exe"],
            "External application; do not bundle",
            ["Direct3D", "Vulkan", "PresentMon analysis"],
            ["CSV", "JSON"],
            "https://gpuopen.com/ocat/",
            false,
            ["FPS"],
            "Imports user-exported OCAT captures locally; HyperBoostX never runs third-party overlays.",
            "Stutter Analyzer CSV import & native GPU Center diagnostics",
            ["AMD", "Advanced Micro Devices"]),

        new("frameview", "NVIDIA FrameView", "NVIDIA",
            ["FrameView.exe"],
            "External application; do not bundle",
            ["FPS", "frametime", "power", "performance-per-watt", "latency"],
            ["CSV", "JSON"],
            "https://www.nvidia.com/en-us/geforce/technologies/frameview/",
            false,
            ["FPS"],
            "Imports user-exported FrameView CSV/JSON locally; computes power and FPS/W strictly from imported values.",
            "NVIDIA nvidia-smi telemetry & Stutter Analyzer CSV import",
            ["NVIDIA"]),

        new("msi-afterburner", "MSI Afterburner / RTSS", "MSI / Guru3D",
            ["MSIAfterburner.exe", "RTSS.exe"],
            "External application; do not bundle",
            ["overlay", "telemetry log"],
            ["CSV", "HML", "TXT", "LOG"],
            "https://www.msi.com/Landing/afterburner/graphics-cards",
            false,
            ["FPS"],
            "Read-only log import and overlay conflict visibility; never injects RTSS or modifies GPU clocks/voltages.",
            "Overlay Conflict Detector & read-only GPU Center",
            ["MSI", "Micro-Star", "Guru3D", "RivaTuner"]),

        new("hwinfo-sdk", "HWiNFO SDK", "REALiX",
            ["HWiNFO64.exe", "HWiNFO32.exe"],
            "License Required",
            ["hardware inventory", "sensors", "temperature", "voltage", "fan", "power"],
            ["CSV", "TXT", "JSON"],
            "https://www.hwinfo.com/sdk/",
            false,
            ["Hardware"],
            "License Required before SDK bundling; only user-exported sensor logs are read locally.",
            "Native WMI Hardware Inventory, DXGI 1.4 & nvidia-smi sensors",
            ["REALiX", "Martin Malik", "HWiNFO"]),

        new("cpu-z", "CPU-Z", "CPUID",
            ["cpuz.exe"],
            "External application; do not bundle",
            ["CPU", "RAM", "timing", "motherboard"],
            ["TXT", "HTML"],
            "https://www.cpuid.com/softwares/cpu-z.html",
            false,
            ["Hardware"],
            "Imports user-exported CPU-Z TXT/HTML validation reports read-only; serial numbers redacted on export.",
            "Native Win32_Processor / Win32_PhysicalMemory / Win32_BaseBoard inventory",
            ["CPUID"]),

        new("gpu-z", "GPU-Z", "TechPowerUp",
            ["GPU-Z.exe"],
            "External application; do not bundle",
            ["GPU", "VRAM", "BIOS", "driver", "sensors"],
            ["TXT", "CSV"],
            "https://www.techpowerup.com/gpuz/",
            false,
            ["Hardware"],
            "Imports user-exported GPU-Z sensor logs read-only; never flashes GPU BIOS.",
            "Native DXGI 1.4 adapter budget & adapter-bound nvidia-smi telemetry",
            ["TechPowerUp"]),

        new("crystaldiskinfo", "CrystalDiskInfo", "Crystal Dew World",
            ["DiskInfo64.exe", "DiskInfo.exe"],
            "External application; do not bundle",
            ["SMART", "health", "temperature", "storage"],
            ["TXT", "CSV"],
            "https://crystalmark.info/en/software/crystaldiskinfo/",
            false,
            ["Hardware"],
            "Imports user-exported SMART text/CSV snapshots read-only; never issues disk write commands.",
            "Native MSFT_PhysicalDisk & MSFT_StorageReliabilityCounter diagnostics",
            ["Crystal Dew World", "hiyohiyo"]),

        new("fancontrol", "FanControl", "Rem0o",
            ["FanControl.exe"],
            "External application; do not bundle",
            ["cooling visibility (read-only)"],
            ["JSON", "CSV"],
            "https://github.com/Rem0o/FanControl.Releases",
            false,
            ["Hardware"],
            "Strictly read-only visibility; HyperBoostX never stops cooling software or modifies fan/pump curves.",
            "LCD Performance Guard cooling/fan/pump protection policy",
            ["Rem0o", "FanControl"]),

        new("autoruns", "Autoruns", "Microsoft Sysinternals",
            ["Autoruns.exe", "Autoruns64.exe"],
            "External application; do not bundle",
            ["startup inventory", "services", "scheduled tasks"],
            ["CSV", "TXT"],
            "https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns",
            false,
            ["Startup"],
            "Imports Autoruns exports locally for read-only cross-checking against Startup Manager; user paths redacted.",
            "Native Startup Manager (HKCU Run & Startup folder quarantine) + Boot Optimizer",
            ["Microsoft"]),

        new("process-explorer", "Process Explorer", "Microsoft Sysinternals",
            ["procexp.exe", "procexp64.exe"],
            "External application; do not bundle",
            ["processes", "DLLs", "handles", "memory", "owner"],
            ["TXT", "CSV"],
            "https://learn.microsoft.com/en-us/sysinternals/downloads/process-explorer",
            false,
            ["Process"],
            "Imports user-exported process/DLL/handle text or CSV locally; never attaches debuggers or terminates processes.",
            "Native Process & Task Manager DataGrid with safe Priority/Affinity controls",
            ["Microsoft"]),

        new("windows-task-manager", "Windows Task Manager", "Microsoft",
            ["Taskmgr.exe"],
            "Windows component",
            ["process cross-check", "performance cross-check"],
            ["CSV", "TXT"],
            "https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/taskmgr",
            false,
            ["Process"],
            "Official Windows component handoff and read-only process snapshot import; launched only with explicit user consent.",
            "Native Process & Task Manager and Dashboard live telemetry",
            ["Microsoft"]),

        new("wpr", "Windows Performance Recorder", "Microsoft",
            ["wpr.exe"],
            "Windows component",
            ["ETW recording"],
            ["ETL"],
            "https://learn.microsoft.com/en-us/windows-hardware/test/wpt/windows-performance-recorder",
            false,
            ["Repair"],
            "Records ETL file metadata/SHA-256 only; HyperBoostX never executes WPR profiles silently.",
            "Native Event Log diagnostics, CBS.log inspector & allowlisted DISM checks",
            ["Microsoft"]),

        new("wpa", "Windows Performance Analyzer", "Microsoft",
            ["wpa.exe"],
            "Windows SDK component",
            ["ETL analysis"],
            ["ETL"],
            "https://learn.microsoft.com/en-us/windows-hardware/test/wpt/windows-performance-analyzer",
            false,
            ["Repair"],
            "Metadata import & consented official handoff to WPA for deep ETW trace inspection.",
            "Native Reliability / Boot Diagnostics Event 100–110 analyzer",
            ["Microsoft"]),

        new("latencymon", "LatencyMon", "Resplendence",
            ["LatencyMon.exe"],
            "External application; do not bundle",
            ["DPC/ISR latency", "drivers"],
            ["HTML", "TXT"],
            "https://www.resplendence.com/latencymon",
            false,
            ["Repair"],
            "Imports user-exported DPC/ISR latency reports read-only; no kernel drivers installed by HyperBoostX.",
            "Native Driver Health (Win32_PnPSignedDriver) & Core Audio endpoint diagnostics",
            ["Resplendence"]),

        new("wiztree", "WizTree", "Antibody Software",
            ["WizTree64.exe", "WizTree.exe"],
            "External application; do not bundle",
            ["disk usage", "large files"],
            ["CSV", "XML"],
            "https://diskanalyzer.com/",
            false,
            ["Storage"],
            "Imports user-exported disk usage CSV/XML read-only; HyperBoostX never deletes files automatically.",
            "Native Duplicate & Large Files SHA-256 scanner & Storage Center",
            ["Antibody"]),

        new("treesize", "TreeSize", "JAM Software",
            ["TreeSizeFree.exe", "TreeSize.exe"],
            "External application; do not bundle",
            ["disk usage", "large files"],
            ["CSV", "XML"],
            "https://www.jam-software.com/treesize_free",
            false,
            ["Storage"],
            "Imports user-exported TreeSize reports read-only with user paths redacted.",
            "Native Duplicate & Large Files scanner & Cleanup Center preview",
            ["JAM Software"]),

        new("everything", "Everything", "voidtools",
            ["Everything.exe"],
            "External application; do not bundle",
            ["fast file search"],
            ["CSV", "TXT"],
            "https://www.voidtools.com/",
            false,
            ["Storage"],
            "Imports exported search lists read-only; never queries NTFS USN journal or background service directly.",
            "Native bounded folder scanner (Duplicate & Large Files)",
            ["voidtools", "David Carpenter"]),

        new("memtest86", "MemTest86 / MemTest86+", "PassMark",
            ["MemTest86.exe"],
            "External application; do not bundle",
            ["memory test", "RAM evidence"],
            ["HTML", "TXT", "LOG"],
            "https://www.memtest86.com/",
            false,
            ["Memory"],
            "Imports user-exported offline RAM test logs as evidence; HyperBoostX never modifies boot loaders.",
            "Native Smart Memory Guard & 32 MiB memory throughput benchmark",
            ["PassMark", "MemTest86"]),

        new("occt", "OCCT", "OCBASE",
            ["OCCT.exe"],
            "External application; do not bundle",
            ["stress test", "thermal", "stability"],
            ["CSV", "HTML", "JSON"],
            "https://www.ocbase.com/",
            false,
            ["Memory"],
            "Imports user-exported stress/thermal validation reports read-only; never launches automated stress tests.",
            "Native CPU/Memory/Storage bounded benchmarks & Smart Memory Guard",
            ["OCBASE"])
    ];

    public static ExternalToolDefinition For(string toolId) =>
        Definitions.FirstOrDefault(definition => string.Equals(definition.ToolId, toolId, StringComparison.OrdinalIgnoreCase))
        ?? throw new HbxException("HBX-TOOL-0001: External tool is not registered.");

    public static IReadOnlyList<ExternalToolDefinition> ForMenuGroup(string group) =>
        Definitions.Where(definition => definition.MenuGroups.Contains(group, StringComparer.OrdinalIgnoreCase)).ToArray();

    public static IReadOnlyList<IntegrationContract> IntegrationContracts() =>
        Definitions.Select(def =>
        {
            var (coverage, adapterType) = ExternalToolAdapterRegistry.CoverageFor(def.ToolId, def.LicenseStatus);
            var (tier, roleLabel) = def.ToolId switch
            {
                "hwinfo-sdk" => (ToolIntegrationTier.LICENSE_REQUIRED, "License required — optional external evidence importer"),
                "presentmon" => (ToolIntegrationTier.CONTROLLED_LOCAL_EXECUTION, "Controlled local execution (optional fallback; never bundled)"),
                "wpa" or "windows-task-manager" => (ToolIntegrationTier.OFFICIAL_HANDOFF, "Official handoff"),
                _ => (ToolIntegrationTier.VERIFIED_IMPORTER, "External evidence importer")
            };
            return new IntegrationContract(
                def.ToolId,
                def.Name,
                def.Publisher,
                def.LicenseStatus,
                coverage,
                adapterType,
                def.FallbackNativeFeature,
                def.SupportedFormats,
                def.MenuGroups,
                def.OfficialUrl,
                def.MayBundle,
                def.PrivacyNotice,
                tier,
                roleLabel);
        }).ToArray();
}

public sealed class ExternalToolConfigStore(DocumentStore store)
{
    private const string DocumentKey = "external-tools-config";

    private ExternalToolPreferences Load()
    {
        var prefs = store.Read(DocumentKey, new ExternalToolPreferences([], []));
        return new ExternalToolPreferences(
            prefs.RemovedToolIds is null ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : new HashSet<string>(prefs.RemovedToolIds, StringComparer.OrdinalIgnoreCase),
            prefs.ImportedHistory ?? []);
    }

    public IReadOnlySet<string> RemovedIds() => Load().RemovedToolIds;

    public IReadOnlyList<ExternalEvidenceRecord> ImportedHistory() =>
        Load().ImportedHistory.AsEnumerable().Reverse().ToArray();

    public bool HasDuplicateImport(string toolId, string sha256) =>
        Load().ImportedHistory.Any(r =>
            string.Equals(r.ToolId, toolId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(r.Sha256, sha256, StringComparison.OrdinalIgnoreCase));

    public void RemoveIntegration(string toolId)
    {
        var definition = ExternalToolRegistry.For(toolId);
        store.Update(DocumentKey, new ExternalToolPreferences([], []), current =>
        {
            var removed = new HashSet<string>(current.RemovedToolIds ?? [], StringComparer.OrdinalIgnoreCase) { definition.ToolId };
            return new ExternalToolPreferences(removed, current.ImportedHistory ?? []);
        });
    }

    public void RestoreIntegration(string toolId)
    {
        var definition = ExternalToolRegistry.For(toolId);
        store.Update(DocumentKey, new ExternalToolPreferences([], []), current =>
        {
            var removed = new HashSet<string>(current.RemovedToolIds ?? [], StringComparer.OrdinalIgnoreCase);
            removed.Remove(definition.ToolId);
            return new ExternalToolPreferences(removed, current.ImportedHistory ?? []);
        });
    }

    public void RestoreAll()
    {
        store.Update(DocumentKey, new ExternalToolPreferences([], []), current =>
            new ExternalToolPreferences(new HashSet<string>(StringComparer.OrdinalIgnoreCase), current.ImportedHistory ?? []));
    }

    public ExternalEvidenceRecord RecordImport(ExternalEvidenceImport import)
    {
        var definition = ExternalToolRegistry.For(import.ToolId);
        var record = new ExternalEvidenceRecord(
            Guid.NewGuid().ToString("N"),
            definition.ToolId,
            definition.Name,
            import.Format,
            ReportExport.Redact(import.SourcePath),
            import.Sha256,
            import.Bytes,
            import.ImportedAt);
        store.Update(DocumentKey, new ExternalToolPreferences([], []), current =>
        {
            var history = (current.ImportedHistory ?? []).Append(record).TakeLast(200).ToList();
            return new ExternalToolPreferences(new HashSet<string>(current.RemovedToolIds ?? [], StringComparer.OrdinalIgnoreCase), history);
        });
        return record;
    }
}

public static class ExternalEvidenceImporter
{
    public const long MaximumBytes = 64L * 1024 * 1024;

    public static ExternalEvidenceImport Import(string toolId, string path)
    {
        var definition = ExternalToolRegistry.For(toolId);
        var full = SafePaths.Local(path);
        if (!File.Exists(full)) throw new HbxException("HBX-TOOL-0002: Evidence file does not exist.");
        var info = new FileInfo(full);
        if (info.Length > MaximumBytes) throw new HbxException("HBX-TOOL-0003: Evidence file exceeds the 64 MiB limit.");
        var extension = Path.GetExtension(full).ToLowerInvariant();
        if (!ExternalToolPolicy.IsAllowedEvidenceExtension(extension))
            throw new HbxException("HBX-TOOL-0004: Evidence format is not allowlisted.");
        var format = extension switch
        {
            ".csv" => "CSV",
            ".json" => "JSON",
            ".txt" or ".log" => "Text log",
            ".etl" => "ETL metadata",
            ".html" => "HTML",
            ".xml" => "XML",
            ".hml" => "HML",
            _ => throw new HbxException("HBX-TOOL-0004: Evidence format is not allowlisted.")
        };
        if (!definition.SupportedFormats.Any(candidate =>
                candidate.Equals(format, StringComparison.OrdinalIgnoreCase) ||
                (format == "Text log" && candidate is "TXT" or "LOG") ||
                (format == "ETL metadata" && candidate == "ETL")))
            throw new HbxException($"HBX-TOOL-0005: {definition.Name} does not declare support for {format} evidence.");

        var rawBytes = File.ReadAllBytes(full);
        var hash = Convert.ToHexString(SHA256.HashData(rawBytes));
        var importedAt = DateTimeOffset.UtcNow;

        var facts = new List<Fact>
        {
            new("Evidence source", ReportExport.Redact(full), definition.Name, "Direct", "Available"),
            new("Provider", definition.Name, "ExternalToolRegistry", "Direct", "Available"),
            new("Publisher", definition.Publisher, "ExternalToolRegistry", "Direct", "Available"),
            new("License policy", definition.LicenseStatus, "ExternalToolRegistry", "Direct", "Available"),
            new("Format", format, "ExternalToolRegistry", "Direct", "Available"),
            new("Bytes", info.Length.ToString("N0"), "FileInfo", "Measured", "Available"),
            new("SHA-256", hash, "SHA256", "Measured", "Available"),
            new("Imported at", importedAt.ToString("O"), "HyperBoostX EvidenceImportService", "Direct", "Available")
        };

        var adapter = ExternalToolAdapterRegistry.For(definition.ToolId);
        facts.AddRange(adapter.ParseEvidence(definition.ToolId, full, format, rawBytes));

        var sanitized = ReportExport.Sanitize(new DiagnosticReport($"External Evidence · {definition.Name}", importedAt, facts, []));
        return new ExternalEvidenceImport(definition.ToolId, full, format, info.Length, hash, importedAt, sanitized);
    }
}
