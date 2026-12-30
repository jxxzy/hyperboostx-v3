using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace HyperBoostX.App;

public sealed record Navigation(
    string Name,
    string Group,
    string Short,
    [property: JsonPropertyName("desc")] string Description,
    string Action,
    string Kind,
    IReadOnlyList<string> Features)
{
    public string FeatureId => $"ui.{FeatureRouteCatalog.Slug(Group)}.{FeatureRouteCatalog.Slug(Name)}";
    public string Aliases => string.Join(' ', new[] { Short, Description, Action }.Concat(Features));
    public string Icon => Name switch
    {
        "Dashboard" => "◈",
        "Smart Scan" => "⌕",
        "One Click Boost" => "✦",
        "HyperBoost Score" => "◉",
        "Activity & Notifications" => "♧",
        "AI Assistant" or "GPU AI Assistant" => "✧",
        "Game Boost Engine" or "Gaming" => "◆",
        "Game Library" or "Per-Game Profiles" => "▣",
        "Benchmark Center" or "FPS & Frame Time" => "↗",
        "Settings" or "Plugin Manager" => "⚙",
        _ => "◇"
    };
    public override string ToString() => Name;
}

public enum RouteSupport
{
    Implemented,
    Limited,
    Unsupported
}

public sealed record NativeRouteBinding(string Surface, RouteSupport Support, string Detail);

public static class FeatureRouteCatalog
{
    private static readonly IReadOnlyList<Navigation> Routes = Load();
    private static readonly IReadOnlyDictionary<string, NativeRouteBinding> Bindings = CreateBindings();

    public static IReadOnlyList<Navigation> All => Routes;

    public static string Slug(string value) =>
        Regex.Replace(value.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');

    public static NativeRouteBinding BindingFor(string routeName) =>
        Bindings.TryGetValue(routeName, out var binding)
            ? binding
            : throw new InvalidOperationException($"No native route binding exists for '{routeName}'.");

    private static IReadOnlyList<Navigation> Load()
    {
        var resource = Assembly.GetExecutingAssembly().GetManifestResourceNames()
            .SingleOrDefault(name => name.EndsWith(".Assets.navigation.json", StringComparison.Ordinal));
        if (resource is null)
            throw new InvalidOperationException("The embedded 73-route navigation catalog is missing.");

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The embedded navigation catalog could not be opened.");
        var routes = JsonSerializer.Deserialize<Navigation[]>(stream, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? throw new InvalidOperationException("The embedded navigation catalog is empty.");
        if (routes.Length != 73 ||
            routes.Any(route => string.IsNullOrWhiteSpace(route.Name) ||
                                string.IsNullOrWhiteSpace(route.Group) ||
                                route.Features is null) ||
            routes.Select(route => route.Name).Distinct(StringComparer.Ordinal).Count() != routes.Length ||
            routes.Select(route => route.FeatureId).Distinct(StringComparer.Ordinal).Count() != routes.Length)
            throw new InvalidOperationException("The reference navigation catalog must contain 73 unique, complete routes.");
        return Array.AsReadOnly(routes);
    }

    private static IReadOnlyDictionary<string, NativeRouteBinding> CreateBindings()
    {
        var bindings = new Dictionary<string, NativeRouteBinding>(StringComparer.Ordinal);

        void Add(RouteSupport support, string surface, string detail, params string[] names)
        {
            foreach (var name in names)
                if (!bindings.TryAdd(name, new(surface, support, detail)))
                    throw new InvalidOperationException($"Duplicate native route binding: {name}.");
        }

        Add(RouteSupport.Implemented, "Dashboard",
            "Live CPU, physical memory and network readings are available. GPU sensors and a readiness score are not provided by a validated source.",
            "Dashboard");
        Add(RouteSupport.Implemented, "Smart Scan",
            "Runs the local diagnostic centers that are implemented in this build; no Windows setting is changed by a scan.",
            "Smart Scan");
        Add(RouteSupport.Implemented, "Dashboard",
            "Calculates a timestamped, transparent six-component score from measured CPU and memory headroom, network sampling readiness, Windows GPU/driver readiness, system-volume free-space readiness, and bounded 24-hour System reliability events. Missing providers are excluded and coverage is reported.",
            "HyperBoost Score");
        Add(RouteSupport.Limited, "Notifications",
            "Shows bounded local alerts with persistent read state and filtering, journal action history, and CBS/Windows Update restart indicators. Broader system notices and per-subfeature UI qualification remain incomplete; optional webhook delivery requires explicit consent.",
            "Activity & Notifications");
        Add(RouteSupport.Implemented, "Game Library",
            "Executable registration, profile CRUD, validated import/export, approved session changes and restore are available.",
            "Game Library");
        Add(RouteSupport.Implemented, "Restore",
            "Managed action history, state verification and conflict-aware rollback are available.",
            "Restore & Rollback");
        Add(RouteSupport.Implemented, "Reports",
            "Saved local reports, export and a redacted support bundle are available.",
            "Reports Center");
        Add(RouteSupport.Implemented, "Knowledge Base",
            "Offline guidance is available; articles do not perform Windows changes.",
            "Knowledge Base");
        Add(RouteSupport.Implemented, "Settings",
            "Local appearance, goal, experience level, sidebar and window preferences are available.",
            "Settings");
        Add(RouteSupport.Implemented, "License Center",
            "Version, local entitlement and release limitations are shown. This build has no paid tiers or activation requirement.",
            "License Center", "About HyperBoostX");

        Add(RouteSupport.Implemented, "Optimize",
            "Composes registered reversible performance profiles (Safe Boost, Gaming, Competitive, Streaming, Low-End, Default Restore) with conflict checks, batch preview, DPAPI backup, read-back verification, and full session rollback.",
            "One Click Boost");
        Add(RouteSupport.Implemented, "Game Library",
            "Built-in and custom performance profiles plus per-game profiles with conflict detection, batch preview, verification, and session rollback.",
            "Performance Profiles");
        Add(RouteSupport.Implemented, "Optimize",
            "Exposes all registered safe reversible Windows visual, notification, and Explorer preferences with search filter, preview, DPAPI backup, verification, and rollback.",
            "Safe Tweak Library", "Windows Optimization");
        Add(RouteSupport.Limited, "Optimize",
            "Exposes only registered user-scope reversible preferences. Elevated kernel, driver, and service tweaks remain intentionally excluded without isolated VM verification.",
            "Advanced Tweaks");
        Add(RouteSupport.Implemented, "Dashboard",
            "Smart Memory Guard provides configurable RAM pressure threshold (60–98%), cooldown (1–60 min), encrypted alert history, and read-only top high-memory process inspection without automatic RAM purging or process termination.",
            "Smart Memory Guard");
        Add(RouteSupport.Implemented, "Power",
            "Existing Windows power plans can be inspected and switched with DPAPI backup, read-back verification, and rollback, alongside WMI battery wear health diagnostics.",
            "Power Optimization", "Laptop & Battery");
        Add(RouteSupport.Implemented, "Processes",
            "Process inventory, interval CPU/memory sampling, and reversible current-session process priority (BelowNormal/Normal/AboveNormal) and CPU affinity mask controls with PID/start-time/session validation and Safety Guard protection.",
            "CPU Optimization", "Process & Task Manager");
        Add(RouteSupport.Implemented, "Hardware",
            "Reads motherboard, read-only BIOS, RAM modules, processor topology, and battery wear health.",
            "Hardware Inventory");
        Add(RouteSupport.Limited, "Hardware",
            "Reads CPU topology, L2/L3 cache, WMI nominal clocks, active power plan, and OEM ACPI board thermal zones when exposed. Validated CPU die temperature sensors, voltage, and overclocking controls are unavailable.",
            "CPU Turbo Diagnostics", "Hardware Tuner");
        Add(RouteSupport.Implemented, "GPU",
            "NVIDIA/AMD/Intel detection, live NVIDIA nvidia-smi telemetry (utilization, VRAM pressure, clock, temperature) when present with explicit Unavailable fallback, shader cache inspection, and official vendor driver links.",
            "GPU AI Assistant", "GPU Center");
        Add(RouteSupport.Implemented, "Gaming",
            "Game Library discovers installed Steam/Epic/GOG/Rockstar/Xbox titles, launches registered executables with approved reversible profiles, process-identity validation, opt-in Auto Gaming Mode, and session reports.",
            "Game Boost Engine", "Auto Gaming Mode");
        Add(RouteSupport.Implemented, "Game Library",
            "Per-game profile CRUD, search, rename, launcher discovery, JSON import/export, and verified session apply/restore.",
            "Per-Game Profiles");
        Add(RouteSupport.Implemented, "Benchmark Lab",
            "Measured CPU SHA-256, 32 MiB memory copy, and 64 MiB storage benchmarks, Research Mode CSV/XLSX dataset import/export, and user-reported comparison.",
            "Benchmark Center");
        Add(RouteSupport.Limited, "Benchmark Lab",
            "Supports imported frametime CSV analysis (Stutter Analyzer) and user-reported FPS logging. Live PresentMon/ETW frame capture is unavailable.",
            "FPS & Frame Time");
        Add(RouteSupport.Implemented, "Hardware",
            "Win32_PnPSignedDriver inventory, signed/unsigned summary, device error codes, INF metadata, and official vendor driver links without unsafe third-party auto-installers.",
            "Driver Health", "Device Manager");
        Add(RouteSupport.Implemented, "Startup",
            "Registry/folder startup entries, auto-start services, scheduled tasks, Diagnostics-Performance boot durations, and reversible disable/restore for both HKCU Run entries and user Startup folder items.",
            "Startup Manager");
        Add(RouteSupport.Limited, "Apps",
            "Installed desktop & MSIX/AppX application inventory, essential-app protection classification, and encrypted user exclusions are available. Automated bulk uninstall is intentionally blocked; use Windows Settings.",
            "Debloat Center");
        Add(RouteSupport.Limited, "Windows",
            "Reads Windows OS servicing hotfixes (Win32_QuickFixEngineering — not complete Store/driver/Defender update history) and pending-restart indicators. Elevated update repair is unavailable.",
            "Windows Update");
        Add(RouteSupport.Limited, "Repair",
            "Offline Windows & HyperBoostX error-code analyzer (0x80070005, 0x800F081F, HBX-*) plus safe Windows recovery handoffs. Elevated SFC/DISM execution is not implemented.",
            "Repair & Troubleshooting");
        Add(RouteSupport.Implemented, "Storage",
            "Volumes, Recycle Bin size, SMART/NVMe reliability counters when exposed, Storage Sense reversible toggle, and capacity inspection. Duplicate/large-file analysis and Drive Optimization are available on their dedicated routes.",
            "Storage Center");
        Add(RouteSupport.Implemented, "Cleanup",
            "Scans old temporary files with SHA-256 reversible quarantine/restore plus read-only previews of Crash Dumps, Windows Error Reporting Archive, and DirectX Shader Cache without silent deletion.",
            "Cleanup Center");
        Add(RouteSupport.Implemented, "Network",
            "Measures 6-probe ICMP ping/jitter/loss, Windows system DNS resolution timing, and read-only UDP/53 DNS benchmarks across Cloudflare, Google, and Quad9 without changing DNS settings.",
            "DNS & Latency");
        Add(RouteSupport.Implemented, "Network",
            "Interface/IP/DNS configuration, 6-probe ICMP ping/jitter/loss, system DNS resolution, RFC-1035 UDP/53 DNS benchmark, and reversible per-adapter DNS profiles.",
            "Network Center");
        Add(RouteSupport.Implemented, "Creator",
            "OBS/Streamlabs detection, derived NVENC/AMF/Quick Sync runtime presence, Audio/DJ software detection, audio/camera device inventory, and read-only microphone/webcam privacy policy inspection without opening capture devices.",
            "Streaming Center", "Audio & DJ Performance", "Webcam Diagnostics");
        Add(RouteSupport.Implemented, "Security",
            "Local privacy preferences, consent, and reversible Windows privacy toggles (Advertising ID, Tailored Experiences, Start App Launch Tracking, Online Speech Recognition) without weakening Windows security.",
            "Privacy Center");
        Add(RouteSupport.Implemented, "Security",
            "Reads real Windows Defender, Domain/Private/Public firewall, UAC, Secure Boot, and pending-update/restart indicators through WMI, Windows Firewall policy, and registry providers. The route is intentionally diagnostic and never weakens a protection.",
            "Security Health");
        Add(RouteSupport.Limited, "License Center",
            "Local release verification, Authenticode/WinVerifyTrust update-package inspection, and fail-closed plugin manifest review are available. Online revocation feeds and plugin runtime isolation remain unavailable.",
            "Trust Center");
        Add(RouteSupport.Implemented, "Restore",
            "Encrypted configuration snapshots with live-state diffing, managed action journal, batch session rollback, journal reconciliation, SQLite integrity verification, and local database backup.",
            "Backup Snapshot Center", "Emergency Recovery");
        Add(RouteSupport.Implemented, "Reports",
            "Compares any two saved diagnostic or benchmark reports side by side, highlighting changed vs unchanged observations with explicit non-causation methodology.",
            "Before / After Report");
        Add(RouteSupport.Implemented, "Test Center",
            "Runs safe, read-only application health, SQLite, DPAPI, telemetry, and packaged worker IPC checks with timestamped persisted results.",
            "Test Center");
        Add(RouteSupport.Implemented, "Application Health",
            "Reports actual runtime, 73-route bindings, 70-action registry, database, configuration, recovery, telemetry, and packaged worker health checks.",
            "Application Health");
        Add(RouteSupport.Implemented, "AI Center",
            "Opt-in NVIDIA-compatible BYOK HTTPS gateway with DPAPI key storage, model discovery, explicit data-sharing consent, offline fallback advisor, and registered-ActionId-only suggestions.",
            "AI Assistant", "AI Provider Center");
        Add(RouteSupport.Limited, "Devices",
            "Inventories vendor software suites (MSI, ASUS, Corsair, NZXT, Lian Li, Logitech, Razer, Gigabyte) and Windows device observations. Vendor-specific RGB/fan/cooling SDK controls are unavailable.",
            "Hardware Vendor Center");
        Add(RouteSupport.Implemented, "Notifications",
            "Opt-in redacted Discord error-metadata webhook with HTTPS validation, DPAPI storage, explicit privacy consent, 1/min rate limit, and local history fallback.",
            "Discord Webhook");

        Add(RouteSupport.Implemented, "Benchmark Lab",
            "Imports bounded frametime CSV captures, calculates average FPS, 1% and 0.1% lows, percentiles and spike counts, and correlates optional CPU, GPU, disk and thermal columns. Imported data is never represented as live capture.",
            "Stutter Analyzer");
        Add(RouteSupport.Implemented, "Gaming",
            "Inventories supported overlay-capable software and measures interval CPU plus working-set memory for running processes. Presence does not prove an overlay is enabled; no application is stopped or reconfigured.",
            "Overlay Conflict Detector");
        Add(RouteSupport.Implemented, "Devices",
            "Enumerates supported RGB controller signatures from running processes, Windows services and installed-application records. It reports possible controller conflicts and never stops or reconfigures vendor software.",
            "RGB Software Detector");
        Add(RouteSupport.Implemented, "Devices",
            "Inventories MSI Center, Mystic Light and Dragon Center signatures across processes, services and installed applications, measures running-process overhead, reports service dependencies, and enforces cooling/fan/pump exclusions. It never stops services or changes hardware.",
            "MSI Safe Optimizer");
        Add(RouteSupport.Implemented, "Startup",
            "Reads up to ten Windows Diagnostics-Performance Event 100 boot records, Event 101–110 startup degradation evidence, and automatic-service dependencies when available. This analysis route does not change boot, service, or task configuration.",
            "Boot Optimizer");
        Add(RouteSupport.Implemented, "Windows",
            "Inventories installed applications from bounded Windows registry providers. It launches a user-selected local executable after explicit confirmation and records process-creation time, GUI input-idle time when exposed, an initial resource sample, and local report history. It never closes or reconfigures the launched application.",
            "App Load Optimizer");
        Add(RouteSupport.Limited, "Windows",
            "Searchable read-only Win32_Service inventory with status and startup mode; elevated service mutations and dependency-aware start-type changes are not implemented.",
            "Windows Services");
        Add(RouteSupport.Limited, "Windows",
            "Searchable read-only MSFT_ScheduledTask inventory; trigger attribution and elevated task mutations are not implemented.",
            "Scheduled Tasks");
        Add(RouteSupport.Implemented, "Storage",
            "Scans a user-selected local folder, groups duplicates by size and SHA-256 content, lists files above a configurable threshold, reports incomplete coverage explicitly, skips reparse points, and never deletes files.",
            "Duplicate & Large Files");
        Add(RouteSupport.Implemented, "Storage",
            "Inventories physical media, volumes, health, TRIM delete-notification policy, and the Windows ScheduledDefrag task using read-only providers. Windows Optimize Drives is available as an explicit external handoff; HyperBoostX does not start maintenance automatically.",
            "Drive Optimization");
        Add(RouteSupport.Implemented, "Network",
            "Previews Balanced or Gaming diagnostics profiles using real adapter, Windows profile, DHCP/DNS policy and optional gateway latency evidence. An optional per-adapter DNS profile uses compiled resolver presets, explicit review and Administrator consent, durable backup, read-back verification and rollback; no QoS, MTU or offload tweak is applied.",
            "Network Profiles");
        Add(RouteSupport.Implemented, "Security",
            "Measures supported LCD/sensor utility process CPU and memory against user-configured thresholds. Gaming-only alert gating is available, and processes that may control cooling, fans, or pumps are explicitly protected; no process is stopped.",
            "LCD Performance Guard");
        Add(RouteSupport.Implemented, "Settings",
            "Provides opt-in in-app schedules for allowlisted read-only Smart Scan, cleanup discovery, and reminders. Rules support bounded intervals, conditions, cooldowns, pause/remove, emergency stop, and encrypted local history; no command, script, or unattended mutation is accepted.",
            "Scheduled Automation", "Task & Rule System");
        Add(RouteSupport.Implemented, "Benchmark Lab",
            "Records repeat A/B/C/D trials with explicit workload, metric, unit and notes in encrypted local storage, then calculates per-variant means and deltas against A without claiming causation or simulating unmeasured hardware.",
            "Research Mode");
        Add(RouteSupport.Implemented, "License Center",
            "Reviews bounded local plugin packages using strict manifests, app-version compatibility, SHA-256, an explicit permission allowlist and Windows Authenticode trust. Plugin execution is fail-closed and disabled; untrusted code is never loaded.",
            "Plugin Manager");
        Add(RouteSupport.Implemented, "License Center",
            "Inspects the current executable or a user-selected local release package using SHA-256, Windows Authenticode trust, signer and version metadata, and retains report history. It never downloads, executes or installs a package automatically.",
            "Update Center");

        var catalogNames = Routes.Select(route => route.Name).ToHashSet(StringComparer.Ordinal);
        if (bindings.Count != Routes.Count || !catalogNames.SetEquals(bindings.Keys))
        {
            var missing = catalogNames.Except(bindings.Keys, StringComparer.Ordinal);
            var extra = bindings.Keys.Except(catalogNames, StringComparer.Ordinal);
            throw new InvalidOperationException(
                $"Native route bindings do not match the catalog. Missing: {string.Join(", ", missing)}. Extra: {string.Join(", ", extra)}.");
        }
        return bindings;
    }
}
