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
    bool MayBundle);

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
    string Source);

public static class ExternalToolRegistry
{
    public static IReadOnlyList<ExternalToolDefinition> Definitions { get; } =
    [
        new("presentmon", "Intel PresentMon", "Intel", ["PresentMon.exe", "PresentMon-2.3.1-x64.exe", "PresentMon-2.4.0-x64.exe"], "Review MIT notice before bundling", ["FPS", "frametime", "latency", "ETW"], ["CSV", "ETL"], "https://github.com/GameTechDev/PresentMon", false),
        new("capframex", "CapFrameX", "CXWorld", ["CapFrameX.exe"], "External application; do not bundle", ["FPS", "frametime", "percentiles", "comparison"], ["CSV", "JSON"], "https://github.com/CXWorld/CapFrameX", false),
        new("ocat", "AMD OCAT", "AMD GPUOpen", ["OCAT.exe", "OCATOverlay.exe"], "External application; do not bundle", ["Direct3D", "Vulkan", "PresentMon analysis"], ["CSV", "JSON"], "https://gpuopen.com/ocat/", false),
        new("frameview", "NVIDIA FrameView", "NVIDIA", ["FrameView.exe"], "External application; do not bundle", ["FPS", "frametime", "power", "performance-per-watt", "latency"], ["CSV", "JSON"], "https://www.nvidia.com/en-us/geforce/technologies/frameview/", false),
        new("hwinfo-sdk", "HWiNFO SDK", "REALiX", ["HWiNFO64.exe", "HWiNFO32.exe"], "License Required", ["hardware inventory", "sensors", "temperature", "voltage", "fan", "power"], ["CSV", "TXT", "JSON"], "https://www.hwinfo.com/sdk/", false),
        new("wpr", "Windows Performance Recorder", "Microsoft", ["wpr.exe"], "Windows component", ["ETW recording"], ["ETL"], "https://learn.microsoft.com/en-us/windows-hardware/test/wpt/windows-performance-recorder", false),
        new("wpa", "Windows Performance Analyzer", "Microsoft", ["wpa.exe"], "Windows SDK component", ["ETL analysis"], ["ETL"], "https://learn.microsoft.com/en-us/windows-hardware/test/wpt/windows-performance-analyzer", false),
        new("process-explorer", "Process Explorer", "Microsoft Sysinternals", ["procexp.exe", "procexp64.exe"], "External application; do not bundle", ["processes", "DLLs", "handles", "memory", "owner"], ["TXT", "CSV"], "https://learn.microsoft.com/en-us/sysinternals/downloads/process-explorer", false),
        new("autoruns", "Autoruns", "Microsoft Sysinternals", ["Autoruns.exe", "Autoruns64.exe"], "External application; do not bundle", ["startup inventory", "services", "scheduled tasks"], ["CSV", "TXT"], "https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns", false),
        new("cpu-z", "CPU-Z", "CPUID", ["cpuz.exe"], "External application; do not bundle", ["CPU", "RAM", "motherboard"], ["TXT", "HTML"], "https://www.cpuid.com/softwares/cpu-z.html", false),
        new("gpu-z", "GPU-Z", "TechPowerUp", ["GPU-Z.exe"], "External application; do not bundle", ["GPU", "VRAM", "BIOS", "driver", "sensors"], ["TXT", "CSV"], "https://www.techpowerup.com/gpuz/", false),
        new("crystaldiskinfo", "CrystalDiskInfo", "Crystal Dew World", ["DiskInfo64.exe", "DiskInfo.exe"], "External application; do not bundle", ["SMART", "health", "temperature", "storage"], ["TXT", "CSV"], "https://crystalmark.info/en/software/crystaldiskinfo/", false),
        new("occt", "OCCT", "OCBASE", ["OCCT.exe"], "External application; do not bundle", ["stress test", "thermal", "stability"], ["CSV", "HTML", "JSON"], "https://www.ocbase.com/", false),
        new("latencymon", "LatencyMon", "Resplendence", ["LatencyMon.exe"], "External application; do not bundle", ["DPC/ISR latency", "drivers"], ["HTML", "TXT"], "https://www.resplendence.com/latencymon", false),
        new("wiztree", "WizTree", "Antibody Software", ["WizTree64.exe", "WizTree.exe"], "External application; do not bundle", ["disk usage", "large files"], ["CSV", "XML"], "https://diskanalyzer.com/", false),
        new("treesize", "TreeSize", "JAM Software", ["TreeSizeFree.exe", "TreeSize.exe"], "External application; do not bundle", ["disk usage", "large files"], ["CSV", "XML"], "https://www.jam-software.com/treesize_free", false),
        new("everything", "Everything", "voidtools", ["Everything.exe"], "External application; do not bundle", ["file search"], ["CSV", "TXT"], "https://www.voidtools.com/", false),
        new("fancontrol", "FanControl", "Rem0o", ["FanControl.exe"], "External application; do not bundle", ["cooling visibility"], ["JSON", "CSV"], "https://github.com/Rem0o/FanControl.Releases", false),
        new("memtest86", "MemTest86", "PassMark", ["MemTest86.exe"], "External application; do not bundle", ["memory test", "RAM evidence"], ["HTML", "TXT"], "https://www.memtest86.com/", false)
    ];
}

public sealed record ExternalEvidenceImport(string ToolId, string SourcePath, string Format, long Bytes, string Sha256, DateTimeOffset ImportedAt, DiagnosticReport Report);
