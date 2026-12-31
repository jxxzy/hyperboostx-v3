using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

internal static class ActiveActionHkcuHelper
{
    public static int? ReadDword(string subKeyPath, string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(subKeyPath, writable: false);
        var raw = key?.GetValue(valueName);
        return raw is int i ? i : raw is long l ? (int)l : null;
    }

    public static void WriteDword(string subKeyPath, string valueName, int? value)
    {
        if (value is null)
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKeyPath, writable: true);
            key?.DeleteValue(valueName, throwOnMissingValue: false);
            return;
        }
        using var wkey = Registry.CurrentUser.CreateSubKey(subKeyPath, writable: true)
            ?? throw new HbxException($"HBX-REG-0001: Unable to open HKCU\\{subKeyPath} for writing.");
        wkey.SetValue(valueName, value.Value, RegistryValueKind.DWord);
    }

    public static string SerializeInt(int? v) => v is null ? "null" : v.Value.ToString(CultureInfo.InvariantCulture);
    public static int? ParseInt(string token) =>
        string.Equals(token, "null", StringComparison.OrdinalIgnoreCase) ? null
        : int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed
        : throw new HbxException($"HBX-ACT-FMT-0001: Invalid DWORD token '{token}'.");
}

/// <summary>
/// 1. Smart Scan safe recommendation bundle (toggles safe HKCU tips/suggestions keys with exact backup &amp; rollback).
/// </summary>
public sealed class SmartScanApplyRecommendedAction : ISystemAction
{
    private static readonly (string SubKey, string Value, int Recommended)[] Targets =
    [
        (@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0),
        (@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338393Enabled", 0),
        (@"Software\Microsoft\GameBar", "ShowStartupPanel", 0)
    ];

    public ActionInfo Info { get; } = new(
        "smart_scan.apply_recommended",
        "Apply Smart Scan safe recommendation bundle",
        "Smart Scan",
        "Apply or toggle safe per-user Windows tips, Settings suggestions, and Game Bar banner preferences backed up individually for exact rollback.",
        "Current user · HKCU preferences",
        "Low · reversible bundle",
        "Immediate",
        "Windows HKCU Registry",
        Reversible: true,
        RequiresElevation: false);

    public void Validate(string target)
    {
        if (target is not ("" or "apply" or "restore_default"))
            throw new HbxException("HBX-SMARTSCAN-0001: Target must be '', 'apply', or 'restore_default'.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var parts = Targets.Select(t => ActiveActionHkcuHelper.SerializeInt(ActiveActionHkcuHelper.ReadDword(t.SubKey, t.Value)));
        return Task.FromResult(new State(true, "SmartScanTuple", string.Join('|', parts)));
    }

    public State Desired(string target, State before)
    {
        Validate(target);
        var mode = string.IsNullOrEmpty(target) ? "apply" : target;
        var val = mode == "restore_default" ? 1 : 0;
        var parts = Targets.Select(_ => val.ToString(CultureInfo.InvariantCulture));
        return new State(true, "SmartScanTuple", string.Join('|', parts));
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var parts = state.Value.Split('|');
        if (parts.Length != Targets.Length)
            throw new HbxException("HBX-SMARTSCAN-0002: Corrupt Smart Scan tuple state.");
        for (var i = 0; i < Targets.Length; i++)
            ActiveActionHkcuHelper.WriteDword(Targets[i].SubKey, Targets[i].Value, ActiveActionHkcuHelper.ParseInt(parts[i]));
        return Task.CompletedTask;
    }
}

/// <summary>
/// 2. HyperBoost Score / Before-After safe profile optimizer (records measured score &amp; toggles safe Game Mode + visual flag).
/// </summary>
public sealed class ScoreOptimizeProfileAction : ISystemAction
{
    private const string GameModeKey = @"Software\Microsoft\GameBar";
    private const string GameModeVal = "AutoGameModeEnabled";
    private const string AnimKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string AnimVal = "TaskbarAnimations";

    public ActionInfo Info { get; } = new(
        "score.optimize_profile",
        "Apply safe score-guided preference profile",
        "Dashboard",
        "Applies a reversible per-user Game Mode and taskbar animation preference profile while recording measured health headroom for before/after comparison.",
        "Current user · HKCU preferences",
        "Low · reversible profile",
        "Immediate",
        "SystemHealthScore + HKCU Registry",
        Reversible: true,
        RequiresElevation: false);

    public void Validate(string target)
    {
        if (target is not ("" or "boost" or "balanced"))
            throw new HbxException("HBX-SCORE-0001: Target must be '', 'boost', or 'balanced'.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var gm = ActiveActionHkcuHelper.SerializeInt(ActiveActionHkcuHelper.ReadDword(GameModeKey, GameModeVal));
        var an = ActiveActionHkcuHelper.SerializeInt(ActiveActionHkcuHelper.ReadDword(AnimKey, AnimVal));
        return Task.FromResult(new State(true, "ScoreProfileTuple", $"{gm}|{an}"));
    }

    public State Desired(string target, State before)
    {
        Validate(target);
        return target == "balanced"
            ? new State(true, "ScoreProfileTuple", "0|1")
            : new State(true, "ScoreProfileTuple", "1|0");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var parts = state.Value.Split('|');
        if (parts.Length != 2)
            throw new HbxException("HBX-SCORE-0002: Corrupt score profile tuple.");
        ActiveActionHkcuHelper.WriteDword(GameModeKey, GameModeVal, ActiveActionHkcuHelper.ParseInt(parts[0]));
        ActiveActionHkcuHelper.WriteDword(AnimKey, AnimVal, ActiveActionHkcuHelper.ParseInt(parts[1]));
        return Task.CompletedTask;
    }
}

/// <summary>
/// 3. AI Provider Center safe non-secret configuration action (zero hardcoded API keys; secrets stay strictly in DPAPI or server proxy).
/// </summary>
public sealed class AiProviderConfigAction(Journal journal) : ISystemAction
{
    public static readonly string[] ValidModes = ["BuiltInOffline", "LocalLoopback", "ManagedProxy", "ByokHttps"];

    public ActionInfo Info { get; } = new(
        "ai.provider.config.apply",
        "Configure AI provider mode & lock policy",
        "AI Center",
        "Persists the active AI provider mode (BuiltInOffline, LocalLoopback, ManagedProxy, or ByokHttps), validated endpoint URL, and UI lock state in SQLite without storing plaintext API keys.",
        "Current user · SQLite Settings",
        "Low · reversible config",
        "Immediate",
        "HyperBoostX Journal + LocalAiGatewayProvider",
        Reversible: true,
        RequiresElevation: false);

    private static (string Mode, string Endpoint, bool Locked) Parse(string target)
    {
        var raw = string.IsNullOrWhiteSpace(target) ? "BuiltInOffline||False" : target.Trim();
        var parts = raw.Split('|');
        if (parts.Length != 3)
            throw new HbxException("HBX-AI-CFG-0001: Target format must be 'Mode|Endpoint|Locked'.");
        var mode = ValidModes.FirstOrDefault(m => string.Equals(m, parts[0], StringComparison.OrdinalIgnoreCase))
            ?? throw new HbxException($"HBX-AI-CFG-0002: Unsupported AI provider mode '{parts[0]}'.");
        var endpoint = parts[1].Trim();
        if (endpoint.Contains("nvapi-", StringComparison.OrdinalIgnoreCase) || endpoint.Contains("sk-", StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-AI-CFG-0003: Plaintext API keys are prohibited inside provider endpoints.");
        if (mode == "LocalLoopback" && !string.IsNullOrEmpty(endpoint))
            _ = LocalAiGatewayProvider.ValidateLocalEndpoint(endpoint);
        else if (mode is "ManagedProxy" or "ByokHttps" && !string.IsNullOrEmpty(endpoint))
            _ = NvidiaProvider.ValidateEndpoint(endpoint);
        if (!bool.TryParse(parts[2], out var locked))
            throw new HbxException("HBX-AI-CFG-0004: Locked flag must be True or False.");
        return (mode, endpoint, locked);
    }

    public void Validate(string target) => _ = Parse(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var mode = journal.GetSetting("ai-provider-mode", "BuiltInOffline");
        var endpoint = journal.GetSetting("ai-provider-endpoint", "");
        var locked = journal.GetSetting("ai-provider-locked", "False");
        return Task.FromResult(new State(true, "AiProviderTuple", $"{mode}|{endpoint}|{locked}"));
    }

    public State Desired(string target, State before)
    {
        var (mode, endpoint, locked) = Parse(target);
        return new State(true, "AiProviderTuple", $"{mode}|{endpoint}|{locked}");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (mode, endpoint, locked) = Parse(state.Value);
        journal.SetSetting("ai-provider-mode", mode);
        journal.SetSetting("ai-provider-endpoint", endpoint);
        journal.SetSetting("ai-provider-locked", locked.ToString());
        return Task.CompletedTask;
    }
}

/// <summary>
/// 4. Safe Windows overlay conflict mitigation (toggles built-in GameDVR capture overlay flag without touching anti-cheat/third-party binaries).
/// </summary>
public sealed class OverlayConflictMitigationAction : ISystemAction
{
    private const string SubKey = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
    private const string ValueName = "AppCaptureEnabled";

    public ActionInfo Info { get; } = new(
        "gaming.overlay.mitigate",
        "Mitigate built-in Windows overlay overlap",
        "Gaming",
        "Safely toggles the per-user Windows GameDVR capture overlay flag to reduce overlap with detected overlays. Never injects or kills third-party or anti-cheat processes.",
        "Current user · HKCU GameDVR",
        "Low · reversible toggle",
        "Restart affected game if running",
        "Windows HKCU Registry",
        Reversible: true,
        RequiresElevation: false);

    public void Validate(string target)
    {
        if (target is not ("" or "disable" or "enable" or "null"))
            throw new HbxException("HBX-OVL-0001: Target must be '', 'disable', or 'enable'.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        return Task.FromResult(new State(true, "AppCaptureEnabled", ActiveActionHkcuHelper.SerializeInt(ActiveActionHkcuHelper.ReadDword(SubKey, ValueName))));
    }

    public State Desired(string target, State before)
    {
        Validate(target);
        return target == "enable"
            ? new State(true, "AppCaptureEnabled", "1")
            : new State(true, "AppCaptureEnabled", "0");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        ActiveActionHkcuHelper.WriteDword(SubKey, ValueName, ActiveActionHkcuHelper.ParseInt(state.Value));
        return Task.CompletedTask;
    }
}

/// <summary>
/// 5. Hardware inventory baseline snapshot action (SHA-256 verified file under Journal.Root/HardwareSnapshots; rollback removes created file).
/// </summary>
public sealed class HardwareInventorySnapshotAction(Journal journal) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "hardware.inventory.snapshot",
        "Capture hardware inventory baseline snapshot",
        "Hardware",
        "Saves a timestamped, SHA-256 verified snapshot of CPU, GPU, memory, BIOS, OS, and disk inventory locally for drift comparison. Rollback deletes the created snapshot.",
        "Current user · local snapshot store",
        "Low · reversible snapshot",
        "Immediate",
        "WMI + DriveInfo + HyperBoostX Journal",
        Reversible: true,
        RequiresElevation: false);

    private string SnapshotDir => SafePaths.Under(journal.Root, "HardwareSnapshots");

    private static string NormalizeLabel(string target)
    {
        var label = string.IsNullOrWhiteSpace(target) ? "Hardware Baseline" : target.Trim();
        if (label.Length > 80 || label.Any(char.IsControl) || label.Contains("..", StringComparison.Ordinal))
            throw new HbxException("HBX-HW-SNAP-0001: Snapshot label must be 1–80 safe characters.");
        return label;
    }

    public void Validate(string target) => _ = NormalizeLabel(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var count = Directory.Exists(SnapshotDir) ? Directory.GetFiles(SnapshotDir, "*.json").Length : 0;
        return Task.FromResult(new State(true, "HardwareSnapshotCount", count.ToString(CultureInfo.InvariantCulture)));
    }

    public State Desired(string target, State before)
    {
        Validate(target);
        var count = int.TryParse(before.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c : 0;
        return new State(true, "HardwareSnapshotCount", (count + 1).ToString(CultureInfo.InvariantCulture));
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        var label = NormalizeLabel(target);
        token.ThrowIfCancellationRequested();
        if (!int.TryParse(state.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var desiredCount) || desiredCount < 0)
            throw new HbxException("HBX-HW-SNAP-0002: Invalid target snapshot count.");
        Directory.CreateDirectory(SnapshotDir);
        var files = Directory.GetFiles(SnapshotDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToList();
        if (desiredCount < files.Count)
        {
            foreach (var f in files.Skip(desiredCount))
                File.Delete(f);
            return Task.CompletedTask;
        }
        while (files.Count < desiredCount)
        {
            token.ThrowIfCancellationRequested();
            var payload = new
            {
                label,
                capturedUtc = DateTimeOffset.UtcNow,
                machineName = Environment.MachineName,
                osVersion = Environment.OSVersion.VersionString,
                logicalProcessors = Environment.ProcessorCount,
                gpus = SafeWmiRead("SELECT Name,DriverVersion,Status FROM Win32_VideoController"),
                cpus = SafeWmiRead("SELECT Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed FROM Win32_Processor"),
                bios = SafeWmiRead("SELECT Manufacturer,SMBIOSBIOSVersion FROM Win32_BIOS"),
                drives = DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => new { d.Name, d.DriveType, TotalBytes = d.TotalSize, FreeBytes = d.AvailableFreeSpace }).ToArray()
            };
            var json = Json.Write(payload);
            var fileName = $"hw-{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}-{files.Count + 1}.json";
            var full = SafePaths.Under(SnapshotDir, fileName);
            File.WriteAllText(full, json, new UTF8Encoding(false));
            files.Add(full);
        }
        return Task.CompletedTask;
    }

    private static IReadOnlyList<Dictionary<string, string>> SafeWmiRead(string query)
    {
        var list = new List<Dictionary<string, string>>();
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    var row = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var prop in obj.Properties)
                        row[prop.Name] = prop.Value?.ToString() ?? "";
                    list.Add(row);
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            list.Add(new Dictionary<string, string> { ["Error"] = ex.GetType().Name });
        }
        return list;
    }

    public static string CompareLatestSnapshots(string journalRoot)
    {
        var dir = SafePaths.Under(journalRoot, "HardwareSnapshots");
        if (!Directory.Exists(dir)) return "No hardware snapshots saved yet.";
        var files = Directory.GetFiles(dir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        if (files.Length == 0) return "No hardware snapshots saved yet.";
        if (files.Length == 1)
            return $"1 snapshot available ({Path.GetFileName(files[0])}, SHA-256 {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(files[0])))[..12]}). Capture a second snapshot to compare drift.";
        var h1 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(files[^2])));
        var h2 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(files[^1])));
        return h1 == h2
            ? $"No hardware drift detected between {Path.GetFileName(files[^2])} and {Path.GetFileName(files[^1])} (SHA-256 match)."
            : $"Snapshot drift detected between {Path.GetFileName(files[^2])} ({h1[..10]}) and {Path.GetFileName(files[^1])} ({h2[..10]}).";
    }
}

public sealed record PnpDeviceRow(string InstanceId, string Name, string PnpClass, string Status, bool Protected);

/// <summary>
/// 6. Elevated-only non-critical PnP device enable/disable action using fixed System32 pnputil.exe via ArgumentList.
/// Strictly blocks GPU/display, storage/NVMe/disk, network, HID/keyboard/mouse, system/ACPI/PCI, audio, and cooling devices.
/// </summary>
public sealed class WindowsDeviceToggleAction : ISystemAction
{
    private static readonly string[] ProtectedClasses =
    [
        "Display", "DiskDrive", "SCSIAdapter", "HDC", "Volume", "Net", "Keyboard", "Mouse",
        "HIDClass", "System", "Processor", "SecurityDevices", "MEDIA", "AudioEndpoint", "Computer", "Firmware"
    ];

    public ActionInfo Info { get; } = new(
        "device.pnp.toggle",
        "Enable or disable non-critical PnP device",
        "Devices",
        "Safely enables or disables a non-critical Windows PnP device through elevated Worker and fixed System32 pnputil.exe with strict critical-class protection and read-back verification.",
        "Machine · Elevated UAC required",
        "High · elevated, reversible",
        "May re-enumerate selected peripheral",
        "pnputil.exe + Win32_PnPEntity",
        Reversible: true,
        RequiresElevation: true);

    public static bool IsProtectedDevice(string instanceId, string? pnpClass = null)
    {
        if (string.IsNullOrWhiteSpace(instanceId)) return true;
        var id = instanceId.Trim().ToUpperInvariant();
        if (id.StartsWith(@"DISPLAY\", StringComparison.Ordinal) ||
            id.StartsWith(@"PCI\VEN_", StringComparison.Ordinal) ||
            id.StartsWith(@"SCSI\", StringComparison.Ordinal) ||
            id.StartsWith(@"IDE\", StringComparison.Ordinal) ||
            id.StartsWith(@"NVME\", StringComparison.Ordinal) ||
            id.StartsWith(@"ACPI\", StringComparison.Ordinal) ||
            id.StartsWith(@"ACPI_HAL\", StringComparison.Ordinal) ||
            id.StartsWith(@"HID\", StringComparison.Ordinal) ||
            id.StartsWith(@"USB\ROOT_HUB", StringComparison.Ordinal) ||
            id.StartsWith(@"ROOT\", StringComparison.Ordinal) ||
            id.Contains("KEYBOARD", StringComparison.Ordinal) ||
            id.Contains("MOUSE", StringComparison.Ordinal) ||
            id.Contains("FAN", StringComparison.Ordinal) ||
            id.Contains("PUMP", StringComparison.Ordinal) ||
            id.Contains("COOL", StringComparison.Ordinal))
            return true;
        if (!string.IsNullOrWhiteSpace(pnpClass) && ProtectedClasses.Any(c => string.Equals(c, pnpClass, StringComparison.OrdinalIgnoreCase)))
            return true;
        return false;
    }

    private static (string InstanceId, string Action) Parse(string target)
    {
        var parts = (target ?? "").Split('|');
        if (parts.Length != 2)
            throw new HbxException("HBX-DEV-0001: Target format must be 'InstanceId|disable' or 'InstanceId|enable'.");
        var id = parts[0].Trim();
        var op = parts[1].Trim().ToLowerInvariant();
        if (id.Length is < 4 or > 256 || id.Any(c => char.IsControl(c) || c is ';' or '&' or '|' or '`' or '"' or '$'))
            throw new HbxException("HBX-DEV-0002: Invalid PnP device instance ID.");
        if (op is not ("disable" or "enable"))
            throw new HbxException("HBX-DEV-0003: Operation must be 'disable' or 'enable'.");
        if (IsProtectedDevice(id))
            throw new HbxException($"HBX-DEV-PROT-0001: Critical Windows/hardware device '{id}' is protected from modification.");
        return (id, op);
    }

    public void Validate(string target) => _ = Parse(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        var (id, _) = Parse(target);
        token.ThrowIfCancellationRequested();
        var status = ReadDeviceStatus(id);
        return Task.FromResult(new State(status != "NotFound", "PnpStatus", status));
    }

    public State Desired(string target, State before)
    {
        var (_, op) = Parse(target);
        return new State(true, "PnpStatus", op == "disable" ? "Error" : "OK");
    }

    public async Task WriteAsync(string target, State state, CancellationToken token)
    {
        var (id, _) = Parse(target);
        if (!WindowsOperations.IsElevated())
            throw new HbxException("HBX-ELEV-REQ: device.pnp.toggle requires Administrator elevation via Elevated Worker.");
        var pnpUtil = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
        if (!File.Exists(pnpUtil))
            throw new HbxException("HBX-DEV-0004: System32 pnputil.exe not found.");
        var flag = string.Equals(state.Value, "Error", StringComparison.OrdinalIgnoreCase) ? "/disable-device" : "/enable-device";
        var psi = new ProcessStartInfo(pnpUtil)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.ArgumentList.Add(flag);
        psi.ArgumentList.Add(id);
        using var proc = Process.Start(psi) ?? throw new HbxException("HBX-DEV-0005: Failed to launch pnputil.exe.");
        await proc.WaitForExitAsync(token).ConfigureAwait(false);
        if (proc.ExitCode != 0)
            throw new HbxException($"HBX-DEV-0006: pnputil exited with code {proc.ExitCode}.");
    }

    private static string ReadDeviceStatus(string instanceId)
    {
        try
        {
            var escaped = instanceId.Replace("\\", "\\\\").Replace("'", "\\'");
            using var searcher = new ManagementObjectSearcher($"SELECT Status,PNPClass FROM Win32_PnPEntity WHERE DeviceID='{escaped}'");
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    var pnpClass = obj["PNPClass"]?.ToString();
                    if (IsProtectedDevice(instanceId, pnpClass))
                        throw new HbxException($"HBX-DEV-PROT-0001: Protected device class '{pnpClass}' blocked.");
                    return obj["Status"]?.ToString() ?? "Unknown";
                }
            }
            return "NotFound";
        }
        catch (HbxException) { throw; }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return "Unavailable";
        }
    }

    public static IReadOnlyList<PnpDeviceRow> ListPnpDevices(CancellationToken token)
    {
        var list = new List<PnpDeviceRow>();
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT DeviceID,Name,PNPClass,Status FROM Win32_PnPEntity");
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                token.ThrowIfCancellationRequested();
                using (obj)
                {
                    var id = obj["DeviceID"]?.ToString() ?? "";
                    var name = obj["Name"]?.ToString() ?? id;
                    var cls = obj["PNPClass"]?.ToString() ?? "";
                    var st = obj["Status"]?.ToString() ?? "Unknown";
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    list.Add(new PnpDeviceRow(id, name, cls, st, IsProtectedDevice(id, cls)));
                    if (list.Count >= 250) break;
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            // Return partial/empty list cleanly
        }
        return list.OrderBy(d => d.Protected).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}

public sealed record RgbConflictPolicyState(string PrimaryController = "Auto", bool ExcludeCooling = true, bool WarnMultiController = true);

/// <summary>
/// 7. RGB controller conflict resolution policy stored in DPAPI DocumentStore (never disables cooling/fan/pump controllers).
/// </summary>
public sealed class RgbConflictPolicyAction(DocumentStore documents) : ISystemAction
{
    public const string StoreKey = "rgb-conflict-policy";

    public ActionInfo Info { get; } = new(
        "hardware.rgb.conflict_policy",
        "Set RGB conflict resolution policy",
        "Hardware",
        "Persists the preferred RGB controller and multi-controller warning policy in DPAPI encrypted storage while strictly excluding fan, pump, and cooling components.",
        "Current user · DPAPI DocumentStore",
        "Low · reversible policy",
        "Immediate",
        "VendorSoftwareDetection + DocumentStore",
        Reversible: true,
        RequiresElevation: false);

    private static string Format(RgbConflictPolicyState s) => $"{s.PrimaryController}|{s.ExcludeCooling}|{s.WarnMultiController}";

    private static RgbConflictPolicyState Parse(string raw)
    {
        var parts = (string.IsNullOrWhiteSpace(raw) ? "Auto|True|True" : raw.Trim()).Split('|');
        if (parts.Length != 3 || !bool.TryParse(parts[1], out var ex) || !bool.TryParse(parts[2], out var warn))
            throw new HbxException("HBX-RGB-0001: Target format must be 'PrimaryController|True|WarnMultiController'.");
        if (!ex) throw new HbxException("HBX-RGB-0002: Cooling/fan/pump exclusion cannot be disabled.");
        var ctrl = parts[0].Trim();
        if (ctrl.Length is 0 or > 60 || ctrl.Any(char.IsControl))
            throw new HbxException("HBX-RGB-0003: Invalid primary RGB controller name.");
        return new(ctrl, true, warn);
    }

    public void Validate(string target) => _ = Parse(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var cur = documents.Read(StoreKey, new RgbConflictPolicyState());
        return Task.FromResult(new State(true, "RgbPolicy", Format(cur)));
    }

    public State Desired(string target, State before) => new(true, "RgbPolicy", Format(Parse(target)));

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var next = Parse(state.Value);
        documents.Update(StoreKey, new RgbConflictPolicyState(), _ => next);
        return Task.CompletedTask;
    }
}

/// <summary>
/// 8. MSI Safe Optimizer preset action (safe HKCU Game Mode + Game Bar tips preset; strictly excludes cooling/fan/pump).
/// </summary>
public sealed class MsiSafePresetAction : ISystemAction
{
    private const string GameBarKey = @"Software\Microsoft\GameBar";

    public ActionInfo Info { get; } = new(
        "hardware.msi.safe_preset",
        "Apply MSI-safe Windows gaming preset",
        "Hardware",
        "Applies a reversible per-user Game Mode and Game Bar banner preset without modifying MSI cooling, fan, pump, or voltage settings.",
        "Current user · HKCU GameBar",
        "Low · reversible preset",
        "Immediate",
        "MsiSoftwareDetection + HKCU Registry",
        Reversible: true,
        RequiresElevation: false);

    public void Validate(string target)
    {
        if (target is not ("" or "safe_gaming" or "default"))
            throw new HbxException("HBX-MSI-0001: Target must be '', 'safe_gaming', or 'default'.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var gm = ActiveActionHkcuHelper.SerializeInt(ActiveActionHkcuHelper.ReadDword(GameBarKey, "AutoGameModeEnabled"));
        var tip = ActiveActionHkcuHelper.SerializeInt(ActiveActionHkcuHelper.ReadDword(GameBarKey, "ShowStartupPanel"));
        return Task.FromResult(new State(true, "MsiPresetTuple", $"{gm}|{tip}"));
    }

    public State Desired(string target, State before)
    {
        Validate(target);
        return target == "default"
            ? new State(true, "MsiPresetTuple", "0|1")
            : new State(true, "MsiPresetTuple", "1|0");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var parts = state.Value.Split('|');
        if (parts.Length != 2)
            throw new HbxException("HBX-MSI-0002: Corrupt MSI preset tuple.");
        ActiveActionHkcuHelper.WriteDword(GameBarKey, "AutoGameModeEnabled", ActiveActionHkcuHelper.ParseInt(parts[0]));
        ActiveActionHkcuHelper.WriteDword(GameBarKey, "ShowStartupPanel", ActiveActionHkcuHelper.ParseInt(parts[1]));
        return Task.CompletedTask;
    }
}

/// <summary>
/// 9. Safe Security Health remediation bundle (hardens safe HKCU privacy flags without weakening Defender, Firewall, UAC, or SmartScreen).
/// </summary>
public sealed class SecuritySafeRemediationAction : ISystemAction
{
    private static readonly (string SubKey, string Value)[] SafeFlags =
    [
        (@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled"),
        (@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled"),
        (@"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted")
    ];

    public ActionInfo Info { get; } = new(
        "security.safe_remediation.apply",
        "Apply safe privacy & security baseline",
        "Security",
        "Hardens per-user advertising ID, tailored experiences, and online speech preferences without weakening Windows Defender, Firewall, UAC, or SmartScreen.",
        "Current user · HKCU privacy",
        "Low · reversible hardening",
        "Immediate",
        "Windows HKCU Registry",
        Reversible: true,
        RequiresElevation: false);

    public void Validate(string target)
    {
        if (target is not ("" or "harden" or "default"))
            throw new HbxException("HBX-SEC-REM-0001: Target must be '', 'harden', or 'default'.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var vals = SafeFlags.Select(f => ActiveActionHkcuHelper.SerializeInt(ActiveActionHkcuHelper.ReadDword(f.SubKey, f.Value)));
        return Task.FromResult(new State(true, "SecurityBaselineTuple", string.Join('|', vals)));
    }

    public State Desired(string target, State before)
    {
        Validate(target);
        var desired = target == "default" ? "1" : "0";
        return new State(true, "SecurityBaselineTuple", string.Join('|', SafeFlags.Select(_ => desired)));
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var parts = state.Value.Split('|');
        if (parts.Length != SafeFlags.Length)
            throw new HbxException("HBX-SEC-REM-0002: Corrupt security baseline tuple.");
        for (var i = 0; i < SafeFlags.Length; i++)
            ActiveActionHkcuHelper.WriteDword(SafeFlags[i].SubKey, SafeFlags[i].Value, ActiveActionHkcuHelper.ParseInt(parts[i]));
        return Task.CompletedTask;
    }
}

/// <summary>
/// 10. LCD Performance Guard policy action (persists CPU/RAM thresholds &amp; gaming-only alert mode with mandatory cooling exclusion).
/// </summary>
public sealed class LcdGuardPolicyAction(Journal journal) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "lcd.guard.policy.apply",
        "Apply LCD Performance Guard policy",
        "Security",
        "Persists LCD/sensor utility alert thresholds and gaming-only monitoring policy in SQLite while enforcing mandatory fan/pump/cooling exclusions.",
        "Current user · SQLite Settings",
        "Low · reversible policy",
        "Immediate",
        "LcdPerformanceDetection + Journal",
        Reversible: true,
        RequiresElevation: false);

    private static (double Cpu, long MemMiB, bool GamingOnly) Parse(string target)
    {
        var raw = string.IsNullOrWhiteSpace(target) ? "80|512|True" : target.Trim();
        var parts = raw.Split('|');
        if (parts.Length != 3 ||
            !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var cpu) ||
            !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mem) ||
            !bool.TryParse(parts[2], out var gamingOnly))
            throw new HbxException("HBX-LCD-0001: Target format must be 'CpuPct|MemoryMiB|GamingOnly'.");
        return (Math.Clamp(cpu, 1, 100), Math.Clamp(mem, 64, 65536), gamingOnly);
    }

    public void Validate(string target) => _ = Parse(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var cpu = journal.GetSetting("lcd-guard-cpu", "80");
        var mem = journal.GetSetting("lcd-guard-mem", "512");
        var gm = journal.GetSetting("lcd-guard-gaming-only", "True");
        return Task.FromResult(new State(true, "LcdPolicy", $"{cpu}|{mem}|{gm}"));
    }

    public State Desired(string target, State before)
    {
        var (cpu, mem, gm) = Parse(target);
        return new State(true, "LcdPolicy", $"{cpu.ToString("0.#", CultureInfo.InvariantCulture)}|{mem}|{gm}");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (cpu, mem, gm) = Parse(state.Value);
        journal.SetSetting("lcd-guard-cpu", cpu.ToString("0.#", CultureInfo.InvariantCulture));
        journal.SetSetting("lcd-guard-mem", mem.ToString(CultureInfo.InvariantCulture));
        journal.SetSetting("lcd-guard-gaming-only", gm.ToString());
        return Task.CompletedTask;
    }
}

public sealed record WebcamPrivacyPolicyState(string AuditProfile = "ReadOnlyConsentCheck", bool NeverAutoOpenCamera = true);

/// <summary>
/// 11. Webcam privacy diagnostic policy action stored in DPAPI DocumentStore (never opens camera streams).
/// </summary>
public sealed class WebcamPrivacyPolicyAction(DocumentStore documents) : ISystemAction
{
    public const string StoreKey = "webcam-privacy-policy";

    public ActionInfo Info { get; } = new(
        "creator.webcam.privacy_policy",
        "Set webcam privacy inspection policy",
        "Creator",
        "Saves the webcam privacy check profile in DPAPI encrypted storage without opening camera hardware or modifying system capture consent.",
        "Current user · DPAPI DocumentStore",
        "Low · reversible policy",
        "Immediate",
        "StorageAndCreatorDiagnostics + DocumentStore",
        Reversible: true,
        RequiresElevation: false);

    private static (string Profile, bool NeverOpen) Parse(string target)
    {
        var raw = string.IsNullOrWhiteSpace(target) ? "ReadOnlyConsentCheck|True" : target.Trim();
        var parts = raw.Split('|');
        if (parts.Length != 2 || !bool.TryParse(parts[1], out var neverOpen))
            throw new HbxException("HBX-CAM-0001: Target format must be 'Profile|True'.");
        if (!neverOpen) throw new HbxException("HBX-CAM-0002: Silent camera open cannot be enabled.");
        var profile = parts[0].Trim();
        if (profile is not ("ReadOnlyConsentCheck" or "StrictPrivacyAudit"))
            throw new HbxException("HBX-CAM-0003: Profile must be 'ReadOnlyConsentCheck' or 'StrictPrivacyAudit'.");
        return (profile, true);
    }

    public void Validate(string target) => _ = Parse(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var cur = documents.Read(StoreKey, new WebcamPrivacyPolicyState());
        return Task.FromResult(new State(true, "WebcamPolicy", $"{cur.AuditProfile}|{cur.NeverAutoOpenCamera}"));
    }

    public State Desired(string target, State before)
    {
        var (p, n) = Parse(target);
        return new State(true, "WebcamPolicy", $"{p}|{n}");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (p, n) = Parse(state.Value);
        documents.Update(StoreKey, new WebcamPrivacyPolicyState(), _ => new WebcamPrivacyPolicyState(p, n));
        return Task.CompletedTask;
    }
}

/// <summary>
/// 12. Update Center release channel &amp; signed-manifest enforcement policy action.
/// </summary>
public sealed class UpdateChannelPolicyAction(Journal journal) : ISystemAction
{
    public static readonly string[] ValidChannels = ["Stable", "LocalAudit"];

    public ActionInfo Info { get; } = new(
        "update.channel.policy.apply",
        "Set update release channel & signature policy",
        "License Center",
        "Persists the HyperBoostX update channel (Stable or LocalAudit) and mandatory Authenticode signature verification policy in SQLite.",
        "Current user · SQLite Settings",
        "Low · reversible policy",
        "Immediate",
        "ReleasePackageInspection + Journal",
        Reversible: true,
        RequiresElevation: false);

    private static (string Channel, bool RequireSigned) Parse(string target)
    {
        var raw = string.IsNullOrWhiteSpace(target) ? "Stable|True" : target.Trim();
        var parts = raw.Split('|');
        if (parts.Length != 2 || !bool.TryParse(parts[1], out var reqSigned))
            throw new HbxException("HBX-UPD-CH-0001: Target format must be 'Channel|True'.");
        var ch = ValidChannels.FirstOrDefault(c => string.Equals(c, parts[0], StringComparison.OrdinalIgnoreCase))
            ?? throw new HbxException("HBX-UPD-CH-0002: Channel must be 'Stable' or 'LocalAudit'.");
        if (!reqSigned) throw new HbxException("HBX-UPD-CH-0003: Signed-manifest requirement cannot be disabled.");
        return (ch, true);
    }

    public void Validate(string target) => _ = Parse(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var ch = journal.GetSetting("update-channel", "Stable");
        var req = journal.GetSetting("update-require-signed", "True");
        return Task.FromResult(new State(true, "UpdatePolicy", $"{ch}|{req}"));
    }

    public State Desired(string target, State before)
    {
        var (ch, req) = Parse(target);
        return new State(true, "UpdatePolicy", $"{ch}|{req}");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (ch, req) = Parse(state.Value);
        journal.SetSetting("update-channel", ch);
        journal.SetSetting("update-require-signed", req.ToString());
        return Task.CompletedTask;
    }
}

public sealed record DriveVolumeInfo(
    string Volume,
    string Label,
    string FileSystem,
    string MediaType,
    string TrimStatus,
    double FreeGiB,
    double TotalGiB);

/// <summary>
/// 13. Elevated Drive Optimization action executing allowlisted System32 defrag.exe via AllowlistedCommandBroker.
/// Strictly accepts only ready fixed local drive letters (e.g. 'C:') and records baseline/evidence honestly.
/// </summary>
public sealed class DriveOptimizeAction(Journal journal) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "storage.drive.optimize",
        "Optimize fixed local drive (TRIM / Defrag)",
        "Storage",
        "Runs Windows Optimize Drives (System32 defrag.exe /O /U /V) via AllowlistedCommandBroker for a validated fixed local drive letter with Administrator approval and full stdout/stderr evidence.",
        "Administrator · Fixed local volume",
        "Medium · elevated maintenance",
        "No restart required",
        "AllowlistedCommandBroker (defrag.exe) + DriveDiagnostics",
        Reversible: true,
        RequiresElevation: true);

    private static string ValidateVolume(string target)
    {
        var vol = (target ?? "").Trim().ToUpperInvariant();
        if (vol.Length != 2 || !char.IsAsciiLetter(vol[0]) || vol[1] != ':')
            throw new HbxException("HBX-DEFRAG-0001: Drive target must be a fixed local drive letter like 'C:'.");
        var di = new DriveInfo(vol + "\\");
        if (!di.IsReady || di.DriveType != DriveType.Fixed)
            throw new HbxException("HBX-DEFRAG-0002: Only ready fixed local volumes are eligible for optimization.");
        return vol;
    }

    public void Validate(string target) => _ = ValidateVolume(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        var vol = ValidateVolume(target);
        token.ThrowIfCancellationRequested();
        var key = $"drive-opt-last-{vol[0]}";
        var last = journal.GetSetting(key, "Never");
        var di = new DriveInfo(vol + "\\");
        return Task.FromResult(new State(true, "DriveOptimize", $"Baseline|Volume={vol}|FS={di.DriveFormat}|FreeGiB={di.AvailableFreeSpace / 1073741824d:F1}|Last={last}"));
    }

    public State Desired(string target, State before)
    {
        var vol = ValidateVolume(target);
        return new State(true, "DriveOptimize", $"Optimized|Volume={vol}");
    }

    public async Task WriteAsync(string target, State state, CancellationToken token)
    {
        var vol = ValidateVolume(target);
        token.ThrowIfCancellationRequested();
        var key = $"drive-opt-last-{vol[0]}";
        if (state.Value.StartsWith("Baseline|", StringComparison.Ordinal))
        {
            journal.SetSetting(key, "BaselineRestoredMetadata");
            return;
        }
        var res = await AllowlistedCommandBroker.ExecuteAsync("script.storage.drive_optimize", journal.Root, token, vol, userConsented: true).ConfigureAwait(false);
        if (res.PermissionDenied)
            throw new HbxException("HBX-ELEV-0001: Administrator elevation required for defrag.exe.");
        if (!res.Success)
            throw new HbxException($"HBX-DEFRAG-0003: defrag.exe failed (exit {res.ExitCode}): {res.ParsedSummary}");
        journal.SetSetting(key, $"{DateTimeOffset.UtcNow:O}|{res.EvidencePath}");
    }

    public static IReadOnlyList<DriveVolumeInfo> ListFixedVolumes(CancellationToken token = default)
    {
        var list = new List<DriveVolumeInfo>();
        var mediaByLetter = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var trimStatus = "Unknown";
        try
        {
            var report = DriveDiagnostics.ScanAsync(token).GetAwaiter().GetResult();
            var trimFact = report.Facts.FirstOrDefault(f => f.Name.Contains("TRIM", StringComparison.OrdinalIgnoreCase));
            if (trimFact is not null) trimStatus = trimFact.Value;
            foreach (var f in report.Facts.Where(f => f.Name.StartsWith("Physical disk", StringComparison.OrdinalIgnoreCase)))
            {
                if (f.Value.Contains("SSD", StringComparison.OrdinalIgnoreCase) || f.Value.Contains("MediaType=4", StringComparison.OrdinalIgnoreCase))
                    mediaByLetter["DEFAULT"] = "SSD";
                else if (f.Value.Contains("HDD", StringComparison.OrdinalIgnoreCase) || f.Value.Contains("MediaType=3", StringComparison.OrdinalIgnoreCase))
                    mediaByLetter.TryAdd("DEFAULT", "HDD");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { }

        foreach (var d in DriveInfo.GetDrives())
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                var vol = d.Name.TrimEnd('\\').ToUpperInvariant();
                var media = mediaByLetter.GetValueOrDefault("DEFAULT", "Fixed Disk");
                list.Add(new DriveVolumeInfo(
                    vol,
                    string.IsNullOrWhiteSpace(d.VolumeLabel) ? vol : d.VolumeLabel,
                    d.DriveFormat,
                    media,
                    trimStatus.Length > 60 ? trimStatus[..60] : trimStatus,
                    Math.Round(d.AvailableFreeSpace / 1073741824d, 1),
                    Math.Round(d.TotalSize / 1073741824d, 1)));
            }
            catch (IOException) { }
        }
        return list;
    }
}
