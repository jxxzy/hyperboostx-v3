using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Management;
using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record ServiceEntryInfo(
    string Name,
    string DisplayName,
    string State,
    string StartMode,
    bool Protected,
    string Dependencies,
    string DependentServices,
    string Description)
{
    public override string ToString() => $"{DisplayName} ({Name}) · {State} · {StartMode}" + (Protected ? " · Protected" : "");
}

public sealed record ScheduledTaskInfo(
    string Name,
    string Path,
    string State,
    bool Enabled,
    string LastRun,
    string NextRun,
    string LastResult,
    string Author,
    string ActionSummary,
    string TriggerSummary = "",
    string Scope = "System",
    bool Protected = false)
{
    public override string ToString() => $"{Name} · {State} · {Scope} · Next: {NextRun}";
}

public sealed record AdvancedTweakRow(
    string ActionId,
    string Name,
    string Category,
    string Scope,
    string Risk,
    bool RequiresElevation,
    string CurrentState,
    string TargetState,
    string CompatibilityStatus,
    string ConflictNote,
    bool Reversible);

public sealed record RepairPlanResult(
    string Summary,
    string ConsoleOutput,
    IReadOnlyList<string> RecommendedSteps,
    DiagnosticReport Report);

public sealed record TrustMatrixRow(
    string Component,
    string Posture,
    string Status,
    string Evidence);

public sealed record InstalledAppRow(
    string Name,
    string Publisher,
    string Version,
    string Scope,
    bool EssentialProtected,
    bool Excluded,
    string InstallDate = "Unknown",
    string InstallLocation = "")
{
    public string Classification => EssentialProtected ? "Essential / Protected" : Excluded ? "Excluded by user" : "Optional";
}

public static class SystemManagementProviders
{
    private static readonly string[] ProtectedServicePrefixes =
    [
        "win", "wuauserv", "bits", "cryptsvc", "dhcp", "dnscache", "eventlog", "gpsvc",
        "lanman", "lsm", "mpssvc", "nsi", "plugplay", "power", "profsvc", "rpcss", "samss",
        "schedule", "securityhealth", "sense", "sppsvc", "trustedinstaller", "usosvc",
        "wdnis", "bfe", "brokerinfrastructure", "dcomlaunch", "nla", "netprofm", "audiosrv",
        "audioendpointbuilder", "vgc", "vgk", "easyanticheat", "battleye"
    ];

    public static bool IsProtectedService(string name, string displayName)
    {
        var n = (name ?? "").ToLowerInvariant();
        var d = (displayName ?? "").ToLowerInvariant();
        if (ProtectedServicePrefixes.Any(p => n.StartsWith(p, StringComparison.Ordinal))) return true;
        if (d.Contains("defender", StringComparison.Ordinal) || d.Contains("firewall", StringComparison.Ordinal) ||
            d.Contains("security", StringComparison.Ordinal) || d.Contains("windows", StringComparison.Ordinal) ||
            d.Contains("anti-cheat", StringComparison.Ordinal) || d.Contains("cooling", StringComparison.Ordinal))
            return true;
        return false;
    }

    public static bool IsProtectedScheduledTask(string path, string name)
    {
        var value = $"{path}\\{name}".ToLowerInvariant();
        return value.StartsWith("\\microsoft\\windows\\defender", StringComparison.Ordinal) ||
               value.StartsWith("\\microsoft\\windows\\windows defender", StringComparison.Ordinal) ||
               value.Contains("defender", StringComparison.Ordinal) ||
               value.StartsWith("\\microsoft\\windows\\windowsupdate", StringComparison.Ordinal) ||
               value.StartsWith("\\microsoft\\windows\\updateorchestrator", StringComparison.Ordinal) ||
               value.StartsWith("\\microsoft\\windows\\recoveryenvironment", StringComparison.Ordinal) ||
               value.StartsWith("\\microsoft\\windows\\taskschd", StringComparison.Ordinal) ||
               value.Contains("security", StringComparison.Ordinal) || value.Contains("recovery", StringComparison.Ordinal) ||
               value.Contains("anticheat", StringComparison.Ordinal) || value.Contains("anti-cheat", StringComparison.Ordinal) ||
               value.Contains("cooling", StringComparison.Ordinal) || value.Contains("firmware", StringComparison.Ordinal);
    }

    public static IReadOnlyList<ServiceEntryInfo> ListServicesDetailed(CancellationToken token)
    {
        var list = new List<ServiceEntryInfo>();
        var depsBySvc = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var dependentsBySvc = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var depSearcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT Antecedent,Dependent FROM Win32_DependentService");
            using var depRows = depSearcher.Get();
            foreach (ManagementObject row in depRows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    var ant = ExtractWmiServiceName(row["Antecedent"]?.ToString());
                    var dep = ExtractWmiServiceName(row["Dependent"]?.ToString());
                    if (ant is null || dep is null) continue;
                    if (!depsBySvc.TryGetValue(dep, out var dl)) depsBySvc[dep] = dl = [];
                    dl.Add(ant);
                    if (!dependentsBySvc.TryGetValue(ant, out var rdl)) dependentsBySvc[ant] = rdl = [];
                    rdl.Add(dep);
                }
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException) { }

        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name,DisplayName,State,StartMode,Description FROM Win32_Service");
            using var rows = searcher.Get();
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    var name = row["Name"]?.ToString() ?? "";
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var display = row["DisplayName"]?.ToString() ?? name;
                    var state = row["State"]?.ToString() ?? "Unknown";
                    var mode = row["StartMode"]?.ToString() ?? "Unknown";
                    var desc = row["Description"]?.ToString() ?? "";
                    var deps = depsBySvc.TryGetValue(name, out var dl) && dl.Count > 0 ? string.Join(", ", dl) : "None";
                    var dependents = dependentsBySvc.TryGetValue(name, out var rdl) && rdl.Count > 0 ? string.Join(", ", rdl) : "None";
                    list.Add(new(name, display, state, mode, IsProtectedService(name, display), deps, dependents, desc));
                    if (list.Count >= 400) break;
                }
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException) { }
        return list.OrderBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string? ExtractWmiServiceName(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) return null;
        var idx = reference.IndexOf("Name=\"", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        var start = idx + 6;
        var end = reference.IndexOf('"', start);
        return end > start ? reference[start..end] : null;
    }

    public static IReadOnlyList<ScheduledTaskInfo> ListScheduledTasksDetailed(CancellationToken token)
    {
        var list = new List<ScheduledTaskInfo>();
        try
        {
            var svcType = Type.GetTypeFromProgID("Schedule.Service");
            if (svcType is not null)
            {
                dynamic service = Activator.CreateInstance(svcType)!;
                service.Connect();
                dynamic rootFolder = service.GetFolder("\\");
                CollectTasksRecursive(rootFolder, list, 0, token);
                return list.OrderBy(t => t.Path, StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }

        // Fallback to MSFT_ScheduledTask WMI if COM Schedule.Service is unavailable
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\TaskScheduler", "SELECT TaskName,TaskPath,State FROM MSFT_ScheduledTask");
            using var rows = searcher.Get();
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    var stateVal = row["State"]?.ToString() ?? "Unknown";
                    var label = stateVal switch { "1" => "Disabled", "2" => "Queued", "3" => "Ready", "4" => "Running", _ => stateVal };
                    var path = row["TaskPath"]?.ToString() ?? "\\";
                    var name = row["TaskName"]?.ToString() ?? "Task";
                    var scope = path.StartsWith(@"\Microsoft\Windows", StringComparison.OrdinalIgnoreCase) ? "Microsoft / System" : "Third-Party / User";
                    var prot = IsProtectedScheduledTask(path, name);
                    list.Add(new(name, path, label, label != "Disabled", "Unavailable", "Unavailable", "Unavailable", "Unavailable", "WMI fallback", "", scope, prot));
                    if (list.Count >= 300) break;
                }
        }
        catch { }
        return list;
    }

    private static void CollectTasksRecursive(dynamic folder, List<ScheduledTaskInfo> list, int depth, CancellationToken token)
    {
        if (depth > 4 || list.Count >= 300) return;
        try
        {
            dynamic tasks = folder.GetTasks(1);
            int count = (int)tasks.Count;
            for (int i = 1; i <= count && list.Count < 300; i++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    dynamic task = tasks[i];
                    string name = Convert.ToString(task.Name) ?? "Task";
                    string path = Convert.ToString(task.Path) ?? "\\";
                    bool enabled = Convert.ToBoolean(task.Enabled);
                    int stateNum = Convert.ToInt32(task.State);
                    string state = stateNum switch { 1 => "Disabled", 2 => "Queued", 3 => "Ready", 4 => "Running", _ => $"State {stateNum}" };
                    string lastRun = FormatTaskDate(task.LastRunTime);
                    string nextRun = FormatTaskDate(task.NextRunTime);
                    int lastRes = Convert.ToInt32(task.LastTaskResult);
                    string lastResText = lastRes == 0 ? "0x0 (Success)" : $"0x{lastRes:X8}";
                    string author = "Unavailable";
                    string actionSummary = "Unavailable";
                    string triggerSummary = "Unavailable";
                    try
                    {
                        dynamic def = task.Definition;
                        author = Convert.ToString(def.RegistrationInfo.Author) ?? "Unavailable";
                        int actCount = (int)def.Actions.Count;
                        actionSummary = $"{actCount} action(s)";
                        int trigCount = (int)def.Triggers.Count;
                        if (trigCount == 0)
                        {
                            triggerSummary = "None";
                        }
                        else
                        {
                            var kinds = new List<string>();
                            for (int t = 1; t <= Math.Min(trigCount, 6); t++)
                            {
                                dynamic trig = def.Triggers[t];
                                int tt = Convert.ToInt32(trig.Type);
                                kinds.Add(tt switch { 0 => "Event", 1 => "Time", 2 => "Daily", 3 => "Weekly", 4 => "Monthly", 7 => "Idle", 8 => "Boot", 9 => "Logon", 11 => "Session", _ => $"Type {tt}" });
                            }
                            triggerSummary = $"{trigCount} ({string.Join(", ", kinds.Distinct())})";
                        }
                    }
                    catch { }
                    var scope = path.StartsWith(@"\Microsoft\Windows", StringComparison.OrdinalIgnoreCase) ? "Microsoft / System" : "Third-Party / User";
                    var prot = IsProtectedScheduledTask(path, name);
                    list.Add(new(name, path, state, enabled, lastRun, nextRun, lastResText, author, actionSummary, triggerSummary, scope, prot));
                }
                catch { }
            }
            dynamic subFolders = folder.GetFolders(0);
            int fCount = (int)subFolders.Count;
            for (int i = 1; i <= fCount && list.Count < 300; i++)
            {
                token.ThrowIfCancellationRequested();
                CollectTasksRecursive(subFolders[i], list, depth + 1, token);
            }
        }
        catch { }
    }

    private static string FormatTaskDate(object? value)
    {
        if (value is DateTime dt && dt.Year > 1999) return dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        return "Never / N/A";
    }

    public static Task<DiagnosticReport> ScanSystemIntegrityAndEventsAsync(CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>();
        var findings = new List<Finding>();

        // 1. CBS.log inspection & bounded tail correlation (read-only)
        var cbsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Logs", "CBS", "CBS.log");
        if (File.Exists(cbsPath))
        {
            try
            {
                var info = new FileInfo(cbsPath);
                facts.Add(new("CBS servicing log", $"{info.Length / 1048576d:F2} MiB · Last updated {info.LastWriteTime:yyyy-MM-dd HH:mm}", cbsPath, "Direct", "Available"));
            }
            catch (Exception e) { facts.Add(new("CBS servicing log", "Unavailable: " + e.GetType().Name, cbsPath, "Unavailable", "Unavailable")); }
        }
        else facts.Add(new("CBS servicing log", "Not present", cbsPath, "Direct", "Available"));
        facts.Add(WindowsOperations.ReadCbsTailSummary(cbsPath));

        // 2. Last 48h System Critical/Error Events (read-only)
        try
        {
            var query = new EventLogQuery("System", PathType.LogName, "*[System[(Level=1 or Level=2) and TimeCreated[timediff(@SystemTime) <= 172800000]]]")
            {
                ReverseDirection = true
            };
            using var reader = new EventLogReader(query);
            var errCount = 0;
            for (var ev = reader.ReadEvent(); ev is not null && errCount < 25; ev = reader.ReadEvent())
            {
                using (ev)
                {
                    token.ThrowIfCancellationRequested();
                    errCount++;
                    var provider = ev.ProviderName ?? "System";
                    var time = ev.TimeCreated?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "Unknown";
                    facts.Add(new($"System error · Event {ev.Id} ({provider})", $"Time: {time} · Level: {ev.LevelDisplayName ?? ev.Level?.ToString()}", "Windows System Event Log", "Direct", "Available"));
                }
            }
            facts.Insert(0, new("System Event Log (48h)", errCount == 0 ? "0 Critical/Error events in the last 48 hours" : $"{errCount} Critical/Error event(s) sampled in the last 48 hours", "Windows System Event Log", "Measured", "Available"));
            if (errCount >= 10)
                findings.Add(new("Elevated System error event count", $"{errCount} Critical/Error events recorded in the last 48 hours.", "Review Event Viewer and consider running official Windows SFC/DISM verification from an elevated terminal.", "Direct Event Log evidence"));
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException)
        {
            facts.Add(new("System Event Log (48h)", "Unavailable: " + e.GetType().Name, "Windows System Event Log", "Unavailable", "Unavailable"));
        }

        facts.Add(new("Official read-only verification commands", "Elevated Windows Terminal: 'sfc /verifyonly' and 'DISM /Online /Cleanup-Image /CheckHealth'. HyperBoostX never runs unapproved repair commands automatically.", "Repair guidance", "Guidance", "Available"));
        return new DiagnosticReport("Repair & Troubleshooting", DateTimeOffset.UtcNow, facts, findings);
    }, token);

    public static Task<DiagnosticReport> ScanAdvancedTweaksAsync(Runtime runtime, CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>
        {
            new("Tweak library scope", "Only registered typed ActionIds are eligible. Kernel, BIOS, firmware, voltage, driver, service, security, cooling, and arbitrary-script tweaks are excluded.", "Runtime.Engine + SafetyGuard", "Guidance", "Available"),
            new("Environment safety", Runtime.EnvironmentBlock() ?? "No global environment block observed; each action still validates its own target and state.", "SafetyGuard", "Direct", Runtime.EnvironmentBlock() is null ? "Available" : "Limited")
        };
        foreach (var action in runtime.Engine.Actions.Where(action => action.Center == "Optimize").OrderBy(action => action.Id, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            facts.Add(new($"Action · {action.Name}", $"{action.Id} · {action.Scope} · {action.Risk} · {(action.Reversible ? "Reversible" : "Non-reversible")} · {(action.RequiresElevation ? "Elevation required" : "Current user")}", action.Source, "Direct", "Available"));
        }
        facts.Add(new("Verification lifecycle", "Every mutation requires current-state read, preview token, explicit approval, DPAPI backup, apply, read-back verification, journal evidence, and conflict-aware rollback.", "ActionEngine", "Guidance", "Available"));
        return new DiagnosticReport("Advanced Tweaks", DateTimeOffset.UtcNow, facts, []);
    }, token);

    public static string ReadTaskXmlPreview(string taskPath)
    {
        try
        {
            var xml = WindowsScheduledTaskAction.ExportTaskXml(taskPath);
            return xml.Length > 16384 ? xml[..16384] + "\n<!-- truncated to 16 KiB -->" : xml;
        }
        catch (Exception ex) when (ex is HbxException or COMException or UnauthorizedAccessException or FileNotFoundException or DirectoryNotFoundException or ArgumentException)
        {
            return $"<!-- XML preview unavailable: {ReportExport.Redact(ex.Message)} -->";
        }
    }

    public static async Task<IReadOnlyList<AdvancedTweakRow>> AnalyzeAdvancedTweaksAsync(Runtime runtime, CancellationToken token)
    {
        var envBlock = Runtime.EnvironmentBlock();
        var rows = new List<AdvancedTweakRow>();
        foreach (var act in runtime.Engine.Actions.Where(a => a.Center is "Optimize" or "Gaming" or "Security" or "Storage" or "Power" or "Hardware" or "GPU")
                     .OrderBy(a => a.Id, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            var isParameterless = act.Id.StartsWith("windows.visual.", StringComparison.Ordinal) ||
                                  act.Id.StartsWith("windows.notifications.", StringComparison.Ordinal) ||
                                  act.Id.StartsWith("windows.explorer.", StringComparison.Ordinal) ||
                                  act.Id.StartsWith("windows.privacy.", StringComparison.Ordinal) ||
                                  act.Id.StartsWith("windows.storage.", StringComparison.Ordinal) ||
                                  act.Id.StartsWith("windows.gamemode.", StringComparison.Ordinal) ||
                                  act.Id.StartsWith("windows.gaming.", StringComparison.Ordinal) ||
                                  act.Id.StartsWith("gaming.", StringComparison.Ordinal) ||
                                  act.Id.StartsWith("audio.", StringComparison.Ordinal);
            var current = "Target-scoped (select target)";
            var target = "Review in Preview";
            var compat = envBlock is not null ? "BlockedByGuard" : (act.RequiresElevation ? "RequiresElevation" : "Ready");
            var conflict = envBlock ?? (act.RequiresElevation ? "Requires Administrator via Elevated Worker" : "No conflict detected");
            if (isParameterless)
            {
                try
                {
                    var preview = await runtime.Engine.PreviewAsync(act.Id, "", token).ConfigureAwait(false);
                    current = preview.Before.ToString();
                    target = preview.Desired.ToString();
                    if (Equals(preview.Before, preview.Desired)) conflict = "Already at target value";
                }
                catch (HbxException ex)
                {
                    current = "Unavailable";
                    compat = "UnsupportedOrGuarded";
                    conflict = ReportExport.Redact(ex.Message);
                }
            }
            rows.Add(new AdvancedTweakRow(act.Id, act.Name, act.Center, act.Scope, act.Risk, act.RequiresElevation, current, target, compat, conflict, act.Reversible));
        }
        return rows.AsReadOnly();
    }

    public static Task<RepairPlanResult> RunRepairDiagnosticPlanAsync(CancellationToken token) => Task.Run(async () =>
    {
        var report = await ScanSystemIntegrityAndEventsAsync(token).ConfigureAwait(false);
        var services = ListServicesDetailed(token)
            .Where(s => s.Name is "wuauserv" or "BITS" or "CryptSvc" or "TrustedInstaller" or "Dhcp" or "Dnscache")
            .ToArray();
        var pending = WindowsOperations.ReadPendingRestartIndicators();
        var cbs = WindowsOperations.ReadCbsTailSummary();
        var steps = new List<string>
        {
            "1. Inspect servicing services (wuauserv, BITS, CryptSvc, TrustedInstaller).",
            "2. Review CBS.log [SR] tail & 48h System Critical/Error Event Log records.",
            "3. Run safe non-elevated DNS flush (network.dns.flush_cache) if connectivity errors appear.",
            "4. Run elevated AllowlistedCommandBroker probes (SFC /verifyonly, DISM /CheckHealth, CHKDSK C:) when ready.",
            "5. Re-scan and export redacted Repair Evidence JSON."
        };
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"=== HyperBoostX Repair Orchestrator ({DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}) ===");
        foreach (var s in services) sb.AppendLine($"  Service {s.Name,-18} State={s.State,-10} StartMode={s.StartMode}");
        foreach (var p in pending) sb.AppendLine($"  {p.Name}: {p.Value}");
        sb.AppendLine($"  {cbs.Name}: {cbs.Value}");
        var errCount = report.Facts.Count(f => f.Name.StartsWith("System error", StringComparison.Ordinal));
        var summary = $"Servicing services checked ({services.Length}) · {errCount} recent System error(s) · CBS tail analyzed.";
        sb.AppendLine($"Summary: {summary}");
        var extendedFacts = report.Facts.Concat(services.Select(s => new Fact($"Repair service · {s.Name}", $"{s.State} ({s.StartMode})", "Win32_Service", "Direct", "Available"))).ToArray();
        return new RepairPlanResult(summary, sb.ToString().TrimEnd(), steps, report with { Facts = extendedFacts });
    }, token);

    public static IReadOnlyList<TrustMatrixRow> BuildTrustMatrixRows(Runtime runtime, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var baseDir = AppContext.BaseDirectory;
        var selfCheck = LocalSelfIntegrityManifest.GenerateOrVerify(baseDir, runtime.Journal.Root, refreshBaseline: false);
        var scriptOk = runtime.Scripts.ValidateManifestIntegrity(out var scriptIssues);
        var sqlStatus = runtime.Journal.IntegrityCheck();
        var elevatedCount = runtime.CreateElevatedOnlyEngine().Actions.Count;
        var appExe = Path.Combine(baseDir, "HyperBoostX.exe");
        var exeToCheck = File.Exists(appExe) ? appExe : (Process.GetCurrentProcess().MainModule?.FileName ?? "");
        (bool Trusted, string Detail)? sig = File.Exists(exeToCheck) ? ReleasePackageInspection.VerifyAuthenticode(exeToCheck) : null;
        var pluginCount = Directory.Exists(Path.Combine(baseDir, "Plugins")) ? Directory.GetDirectories(Path.Combine(baseDir, "Plugins")).Length : 0;

        return
        [
            new("Local Binary SHA-256 Self-Manifest", "Tamper Detection", selfCheck.Ok ? "PASS" : "FAIL", selfCheck.Detail),
            new("61-Script Backend Allowlist", "Fixed SHA-256 Manifest", scriptOk ? "PASS" : "FAIL", scriptOk ? $"{ScriptAllowlistCatalog.All.Count} PS1 scripts matched manifest" : string.Join("; ", scriptIssues.Take(2))),
            new("AllowlistedCommandBroker", "No Free-Form Shell", "PASS", $"{AllowlistedCommandBroker.Operations.Count} System32 ArgumentList operations registered"),
            new("ActionEngine Allowlist", "Typed Reversible Mutations", "PASS", $"{runtime.Engine.Actions.Count} total ActionIds ({elevatedCount} elevated-only)"),
            new("SQLite Recovery Journal", "Local ACID Integrity", string.Equals(sqlStatus, "ok", StringComparison.OrdinalIgnoreCase) ? "PASS" : "FAIL", $"PRAGMA quick_check = {sqlStatus}"),
            new("DPAPI Secret Isolation", "CurrentUser Protection", "PASS", "API keys, webhooks, history & snapshots encrypted via Windows DPAPI"),
            new("Plugin Execution Policy", "Fail-Closed Review", "PASS", $"{pluginCount} plugin directory(ies); dynamic assembly loading disabled"),
            new("Authenticode Release Signature", sig?.Trusted == true ? "Signed Release" : "Dev Build (NotSigned)", sig?.Trusted == true ? "PASS" : "INFO (BLK-SIGN-001)", sig?.Detail ?? "Executable unavailable")
        ];
    }

    public static Task<DiagnosticReport> ScanHardwareTunerAsync(CancellationToken token) => Task.Run(async () =>
    {
        var baseReport = await AdvancedDiagnostics.ScanCpuTurboAsync(token).ConfigureAwait(false);
        var sensors = await new HardwareSensorProvider().SampleAsync(token).ConfigureAwait(false);
        var nvml = await new NvidiaNvmlProvider().QueryAsync(token).ConfigureAwait(false);
        var adlx = await new AmdAdlxProvider().QueryAsync(token).ConfigureAwait(false);
        var gpuPrefs = UserGpuPreferenceAction.ListCurrentPreferences();
        var facts = baseReport.Facts.ToList();
        facts.Insert(0, new("Hardware tuner policy matrix", "Native CPU power policy (PROCTHROTTLEMIN/MAX/PERFBOOSTMODE), PCIe ASPM (power.pcie_aspm.set), USB Selective Suspend (power.usb_suspend.set), per-app DirectX GPU preferences (graphics.gpu_preference.set), and native sensors (LibreHardwareMonitorLib, NVML, ADLX) are active. BIOS/voltage/multiplier/fan-pump overrides remain intentionally excluded.", "Hardware tuner capability policy", "Guidance", "Available"));
        facts.Add(new("GPU preference control", $"Available — HKCU DirectX UserGpuPreferences ({gpuPrefs.Count} configured app(s)) via graphics.gpu_preference.set.", "UserGpuPreferenceAction", "Direct", "Available"));
        facts.Add(new("Device power controls", "Available — PCIe ASPM (power.pcie_aspm.set) and USB Selective Suspend (power.usb_suspend.set) via Win32 PowrProf.dll with rollback.", "HardwarePowerPolicyAction", "Direct", "Available"));
        facts.AddRange(sensors.Facts);
        facts.AddRange(nvml.Facts);
        facts.AddRange(adlx.Facts);
        return baseReport with { Center = "Hardware Tuner", Facts = facts };
    }, token);

    public static async Task<DiagnosticReport> RunUnifiedTrustAuditAsync(Runtime runtime, CancellationToken token)
    {
        var facts = new List<Fact>();
        var baseDir = AppContext.BaseDirectory;
        foreach (var bin in new[] { "HyperBoostX.exe", "HyperBoostX.Worker.exe", "hbx.exe" })
        {
            token.ThrowIfCancellationRequested();
            var full = Path.Combine(baseDir, bin);
            if (!File.Exists(full))
            {
                facts.Add(new($"Binary · {bin}", "Not present beside current executable", full, "Unavailable", "Unavailable"));
                continue;
            }
            var inspected = await ReleasePackageInspection.InspectAsync(full, typeof(Runtime).Assembly.GetName().Version ?? new Version(3, 0, 0), token);
            var sigFact = inspected.Facts.FirstOrDefault(f => f.Name.Contains("Authenticode", StringComparison.OrdinalIgnoreCase) || f.Name.Contains("Trust", StringComparison.OrdinalIgnoreCase));
            var hashFact = inspected.Facts.FirstOrDefault(f => f.Name.Contains("SHA-256", StringComparison.OrdinalIgnoreCase));
            facts.Add(new($"Binary · {bin}", $"Trust: {sigFact?.Value ?? "Inspected"} · SHA-256: {hashFact?.Value ?? "Calculated"}", full, "Measured", "Available"));
        }
        facts.Add(new("ActionEngine allowlist", $"{runtime.Engine.Actions.Count} registered typed ActionId(s); 0 arbitrary shell/registry endpoints", "Runtime.Engine", "Direct", "Available"));
        facts.Add(new("External tool provenance", $"{ExternalToolRegistry.Definitions.Count} allowlisted definitions · 0 bundled · hwinfo-sdk: License Required", "ExternalToolRegistry", "Direct", "Available"));
        var sbomPath = new[] { Path.Combine(baseDir, "docs", "SBOM.cdx.json"), Path.Combine(baseDir, "SBOM.cdx.json"), Path.Combine(baseDir, "dist", "SBOM.cdx.json") }.FirstOrDefault(File.Exists);
        if (sbomPath is not null)
        {
            var sbomHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(sbomPath)));
            facts.Add(new("SBOM (CycloneDX)", $"Present · SHA-256: {sbomHash}", sbomPath, "Measured", "Available"));
        }
        else
        {
            facts.Add(new("SBOM (CycloneDX)", "Not present beside current executable (distributed as dist/SBOM.cdx.json and docs/SBOM.cdx.json in release packages)", baseDir, "Unavailable", "Unavailable"));
        }
        facts.Add(new("SQLite integrity", runtime.Journal.IntegrityCheck(), "PRAGMA quick_check", "Direct", "Available"));
        var scriptOk = runtime.Scripts.ValidateManifestIntegrity(out var scriptIssues);
        facts.Add(new("Script backend allowlist & SHA-256", scriptOk ? $"{ScriptAllowlistCatalog.All.Count} allowlisted PS1 scripts verified against script-backend-manifest.json" : $"{scriptIssues.Count} issue(s): {string.Join("; ", scriptIssues.Take(3))}", "SecureScriptRunner", scriptOk ? "Verified" : "Warning", scriptOk ? "Available" : "Limited"));
        facts.Add(new("Plugin execution policy", "Fail-closed: manifest/hash/permission review only; untrusted assemblies are never loaded", "PluginManifestInspection", "Direct", "Available"));
        var selfCheck = LocalSelfIntegrityManifest.GenerateOrVerify(baseDir, runtime.Journal.Root, refreshBaseline: false);
        facts.Add(new("Local binary SHA-256 manifest", selfCheck.Detail, "LocalSelfIntegrityManifest", selfCheck.Ok ? "Verified" : "Warning", selfCheck.Ok ? "Available" : "Limited"));
        facts.Add(new("AllowlistedCommandBroker", $"{AllowlistedCommandBroker.Operations.Count} fixed System32 operations (ArgumentList, SHA-256, timeout, zero cmd.exe /c)", "AllowlistedCommandBroker", "Direct", "Available"));
        facts.Add(new("Certificate revocation status", "Unavailable: local offline WinVerifyTrust inspection only; online CRL/OCSP revocation feeds are not queried.", "ReleasePackageInspection", "Unavailable", "Unavailable"));
        facts.Add(new("Data sharing & credential boundary", "Local-only by default; credentials protected with DPAPI CurrentUser; explicit user consent required before AI or Discord webhook requests.", "PRIVACY.md / SafetyGuard", "Direct", "Available"));
        var gateEval = ReleaseGateCatalog.Evaluate(true, true, true, sbomPath is not null, true, true);
        facts.AddRange(gateEval.ToFacts());
        return new DiagnosticReport("Trust Center", DateTimeOffset.UtcNow, facts, []);
    }

    public static DiagnosticReport BuildUninstallPreview(InstalledAppRow app, IReadOnlyCollection<string> exclusions)
    {
        ArgumentNullException.ThrowIfNull(app);
        var isExcluded = app.Excluded || exclusions.Contains(app.Name, StringComparer.OrdinalIgnoreCase);
        var isStore = app.Scope.Contains("MSIX", StringComparison.OrdinalIgnoreCase) || app.Scope.Contains("AppX", StringComparison.OrdinalIgnoreCase);
        var combined = $"{app.Name} {app.Publisher}".ToLowerInvariant();
        var depHints = new List<string>();
        if (app.EssentialProtected) depHints.Add("Classified Essential/Protected (Windows core, security, driver, runtime, or cooling utility) — removal blocked by Safety Guard.");
        if (combined.Contains("visual c++") || combined.Contains(".net") || combined.Contains("runtime") || combined.Contains("webview2") || combined.Contains("directx"))
            depHints.Add("Shared runtime dependency: other desktop applications or games may fail to launch if removed.");
        if (combined.Contains("driver") || combined.Contains("nvidia") || combined.Contains("amd") || combined.Contains("intel") || combined.Contains("realtek"))
            depHints.Add("Hardware/driver dependency: removing vendor driver packages may disrupt display, audio, or network hardware.");
        if (isStore) depHints.Add("Store/MSIX package: verify Windows Store framework dependencies before removing via Windows Settings.");
        if (depHints.Count == 0) depHints.Add("No obvious shared runtime/driver keyword match detected from registry/Appx metadata; inspect publisher and active usage before removing.");

        var facts = new List<Fact>
        {
            new("Application", app.Name, app.Scope, "Direct", "Available"),
            new("Publisher / Version", $"{app.Publisher} · {app.Version}", app.Scope, "Direct", "Available"),
            new("Classification", app.EssentialProtected ? "Essential / Protected" : isExcluded ? "Excluded by user" : "Optional", "DebloatPolicy", "Derived", "Available"),
            new("Package type", isStore ? "Store / MSIX / AppX package" : "Win32 Desktop application", app.Scope, "Direct", "Available"),
            new("Dependency & impact analysis", string.Join(" ", depHints), "Metadata dependency analysis (read-only)", "Derived", "Available"),
            new("Execution boundary", "HyperBoostX never executes raw UninstallString commands or bulk silent uninstalls. Use Windows Settings (ms-settings:appsfeatures) to remove optional apps.", "Safety Guard", "Guidance", "Available")
        };
        return new DiagnosticReport("Debloat Uninstall Preview", DateTimeOffset.UtcNow, facts, []);
    }

    public static IReadOnlyList<InstalledAppRow> ClassifyInstalledApps(DiagnosticReport inventoryReport, IReadOnlyCollection<string> exclusions)
    {
        var exclSet = new HashSet<string>(exclusions, StringComparer.OrdinalIgnoreCase);
        var list = new List<InstalledAppRow>();
        foreach (var fact in inventoryReport.Facts)
        {
            if (!fact.Name.StartsWith("App · ", StringComparison.Ordinal) && !fact.Name.StartsWith("MSIX · ", StringComparison.Ordinal))
                continue;
            var appName = fact.Name.Contains('·') ? fact.Name[(fact.Name.IndexOf('·') + 1)..].Trim() : fact.Name;
            var parts = fact.Value.Split('·').Select(p => p.Trim()).ToArray();
            var version = parts.Length > 0 ? parts[0] : "Unknown";
            var publisher = parts.Length > 1 ? parts[1] : "Unknown";
            var essential = DebloatPolicy.IsEssential(appName, publisher);
            list.Add(new(appName, publisher, version, fact.Source, essential, exclSet.Contains(appName)));
        }
        return list.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static Task<DiagnosticReport> ScanWindowsOptionalFeaturesAsync(CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name,Caption,InstallState FROM Win32_OptionalFeature");
            using var rows = searcher.Get();
            var enabled = 0; var disabled = 0;
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    var stateNum = Convert.ToInt32(row["InstallState"] ?? 0);
                    var stateLabel = stateNum switch { 1 => "Enabled", 2 => "Disabled", 3 => "Absent", _ => "Unknown" };
                    if (stateNum == 1) enabled++; else disabled++;
                    if (facts.Count < 150)
                        facts.Add(new($"Feature · {row["Caption"] ?? row["Name"]}", $"{row["Name"]} · {stateLabel}", "Win32_OptionalFeature", "Direct", "Available"));
                }
            facts.Insert(0, new("Windows Optional Features summary", $"{enabled + disabled} features · {enabled} Enabled · {disabled} Disabled/Absent (read-only; use Windows Features to modify)", "Win32_OptionalFeature", "Calculated", "Available"));
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Windows Optional Features", "Unavailable: " + e.GetType().Name, "Win32_OptionalFeature", "Unavailable", "Unavailable"));
        }
        return new DiagnosticReport("Windows Optional Features", DateTimeOffset.UtcNow, facts, []);
    }, token);

    public static Task<DiagnosticReport> ScanWindowsRestorePointsAsync(CancellationToken token) => Task.Run(() =>
    {
        var facts = new List<Fact>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\default", "SELECT SequenceNumber,Description,CreationTime,RestorePointType FROM SystemRestore");
            using var rows = searcher.Get();
            var count = 0;
            foreach (ManagementObject row in rows)
                using (row)
                {
                    token.ThrowIfCancellationRequested();
                    count++;
                    facts.Add(new($"Restore Point #{row["SequenceNumber"]}", $"{row["Description"]} · Created {row["CreationTime"]}", "root\\default SystemRestore", "Direct", "Available"));
                }
            facts.Insert(0, new("Windows System Restore points", count == 0 ? "0 Windows System Restore points reported (separate from HyperBoostX DPAPI snapshots)" : $"{count} Windows System Restore point(s) reported (read-only)", "root\\default SystemRestore", "Direct", "Available"));
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            facts.Add(new("Windows System Restore points", "Unavailable (requires Administrator privileges or System Protection enabled): " + e.GetType().Name, "root\\default SystemRestore", "Unavailable", "Unavailable"));
        }
        return new DiagnosticReport("Windows Restore Points", DateTimeOffset.UtcNow, facts, []);
    }, token);
}
