using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// 1. Dashboard baseline snapshot creation action (reversible: rollback removes created snapshot).
/// </summary>
public sealed class ApplicationSnapshotCreateAction(ConfigurationSnapshots snapshots) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "application.snapshot.create",
        "Capture configuration baseline snapshot",
        "Dashboard",
        "Capture a DPAPI-encrypted baseline snapshot of managed HKCU preferences, active power plan, and startup count. Rollback removes the created snapshot.",
        "Current user · local DPAPI",
        "Low · reversible snapshot",
        "Immediate",
        "ConfigurationSnapshots + PowerAction",
        Reversible: true,
        RequiresElevation: false);

    private static string NormalizeName(string target)
    {
        var name = string.IsNullOrWhiteSpace(target) ? "Dashboard Baseline" : target.Trim();
        if (name.Length > 100 || name.Any(char.IsControl))
            throw new HbxException("HBX-SNAP-ACT-0001: Snapshot name must be 1–100 non-control characters.");
        return name;
    }

    public void Validate(string target) => _ = NormalizeName(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var name = NormalizeName(target);
        var count = snapshots.List().Count(s => string.Equals(s.Name, name, StringComparison.Ordinal));
        return Task.FromResult(new State(true, "SnapshotCount", count.ToString(CultureInfo.InvariantCulture)));
    }

    public State Desired(string target, State before)
    {
        var count = int.TryParse(before.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c : 0;
        return new State(true, "SnapshotCount", (count + 1).ToString(CultureInfo.InvariantCulture));
    }

    public async Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var name = NormalizeName(target);
        if (!int.TryParse(state.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var desiredCount) || desiredCount < 0)
            throw new HbxException("HBX-SNAP-ACT-0002: Invalid target snapshot count.");

        var matching = snapshots.List().Where(s => string.Equals(s.Name, name, StringComparison.Ordinal)).ToList();
        if (desiredCount < matching.Count)
        {
            foreach (var item in matching.Take(matching.Count - desiredCount))
                snapshots.Remove(item.Id);
            return;
        }
        while (matching.Count < desiredCount)
        {
            var states = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var act in RegistryAction.CreateAll().Where(a => a.Info.Id.EndsWith(".disable", StringComparison.Ordinal)))
            {
                token.ThrowIfCancellationRequested();
                try { states[act.Info.Name] = (await act.ReadAsync("", token).ConfigureAwait(false)).ToString(); }
                catch (Exception ex) when (ex is not OperationCanceledException) { states[act.Info.Name] = "Unavailable"; }
            }
            try { states["Active Power Plan"] = PowerAction.Current(); }
            catch (Exception ex) when (ex is not OperationCanceledException) { states["Active Power Plan"] = "Unavailable"; }
            var saved = snapshots.Save(name, states, "Created via ApplicationSnapshotCreateAction");
            matching.Add(saved);
        }
    }
}

/// <summary>
/// 2. Restores safe reversible managed HKCU preferences from a saved ConfigurationSnapshot with full rollback.
/// </summary>
public sealed class BackupSnapshotRestoreAction(Journal journal, ConfigurationSnapshots snapshots) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "backup.snapshot.restore",
        "Restore safe HKCU preferences from snapshot",
        "Restore",
        "Restore safe reversible HKCU preference toggles captured inside a DPAPI configuration snapshot, backing up prior live states for rollback.",
        "Current user · HKCU preferences",
        "Low · reversible restore",
        "Immediate",
        "ConfigurationSnapshots + RegistryAction",
        Reversible: true,
        RequiresElevation: false);

    private string BackupDir => SafePaths.Under(journal.Root, "SnapshotActionBackups");

    public void Validate(string target)
    {
        if (string.IsNullOrWhiteSpace(target) || !snapshots.List().Any(s => string.Equals(s.Id, target.Trim(), StringComparison.Ordinal)))
            throw new HbxException("HBX-SNAP-REST-0001: Select a valid saved snapshot ID.");
    }

    public async Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        var map = await CaptureManagedHkcuAsync(token).ConfigureAwait(false);
        return SaveMapState(map);
    }

    public State Desired(string target, State before)
    {
        var snap = snapshots.List().First(s => string.Equals(s.Id, target.Trim(), StringComparison.Ordinal));
        var desiredMap = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var act in DisableActions())
        {
            var cur = ReadStateValueSafe(act);
            if (snap.CapturedStates.TryGetValue(act.Info.Name, out var snapVal) && !string.IsNullOrWhiteSpace(snapVal) && !string.Equals(snapVal, "Unavailable", StringComparison.OrdinalIgnoreCase))
                desiredMap[act.Info.Id] = ParseCapturedExists(snapVal) ? "1" : "0";
            else
                desiredMap[act.Info.Id] = cur;
        }
        return SaveMapState(desiredMap);
    }

    public async Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        var path = SafePaths.Under(BackupDir, $"{state.Value}.json");
        if (!File.Exists(path))
            throw new HbxException($"HBX-SNAP-REST-0002: Snapshot action payload '{state.Value}' is missing.");
        var desired = Json.Read<Dictionary<string, string>>(File.ReadAllText(path));
        foreach (var act in DisableActions())
        {
            token.ThrowIfCancellationRequested();
            if (!desired.TryGetValue(act.Info.Id, out var val) || string.Equals(val, "Unavailable", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var cur = await act.ReadAsync("", token).ConfigureAwait(false);
                var targetState = val == "1" ? new State(true, cur.Kind, "1") : new State(true, cur.Kind, "0");
                if (!Equals(cur, targetState))
                    await act.WriteAsync("", targetState, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Skip preferences not exposed on this OS build
            }
        }
    }

    private State SaveMapState(SortedDictionary<string, string> map)
    {
        var json = Json.Write(map);
        var sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        Directory.CreateDirectory(BackupDir);
        File.WriteAllText(SafePaths.Under(BackupDir, $"{sha}.json"), json, new UTF8Encoding(false));
        return new State(true, "ManagedHkcuSha256", sha);
    }

    private static IReadOnlyList<RegistryAction> DisableActions() =>
        RegistryAction.CreateAll().Where(a => a.Info.Id.EndsWith(".disable", StringComparison.Ordinal)).ToArray();

    private static string ReadStateValueSafe(RegistryAction act)
    {
        try
        {
            var st = act.ReadAsync("", CancellationToken.None).GetAwaiter().GetResult();
            return st.Exists && string.Equals(st.Value, "1", StringComparison.Ordinal) ? "1" : "0";
        }
        catch { return "Unavailable"; }
    }

    private static async Task<SortedDictionary<string, string>> CaptureManagedHkcuAsync(CancellationToken token)
    {
        var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var act in DisableActions())
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var st = await act.ReadAsync("", token).ConfigureAwait(false);
                map[act.Info.Id] = st.Exists && string.Equals(st.Value, "1", StringComparison.Ordinal) ? "1" : "0";
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                map[act.Info.Id] = "Unavailable";
            }
        }
        return map;
    }

    private static bool ParseCapturedExists(string capturedText) =>
        capturedText.StartsWith("1 ", StringComparison.Ordinal) ||
        string.Equals(capturedText, "1", StringComparison.Ordinal) ||
        capturedText.Contains("Value: 1", StringComparison.OrdinalIgnoreCase) ||
        capturedText.Contains("= 1", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// 3. Validates & repairs persisted SQLite application configuration settings safely with full rollback.
/// </summary>
public sealed class ApplicationConfigRepairAction(Journal journal) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "application.config.repair",
        "Repair & normalize application preferences",
        "Application Health",
        "Inspect local theme, goal, mode, language, and Memory Guard settings in SQLite and repair any corrupt or out-of-range values with full rollback.",
        "Current user · SQLite Settings",
        "Low · reversible repair",
        "Immediate",
        "HyperBoostX Journal (Settings)",
        Reversible: true,
        RequiresElevation: false);

    private static readonly HashSet<string> ValidThemes = new(["Dark", "Light"], StringComparer.Ordinal);
    private static readonly HashSet<string> ValidGoals = new(["Everyday", "Gaming", "Streaming", "Music Production", "Video Editing", "Battery Life", "Troubleshooting"], StringComparer.Ordinal);
    private static readonly HashSet<string> ValidModes = new(["Beginner", "Advanced", "Expert"], StringComparer.Ordinal);
    private static readonly HashSet<string> ValidLangs = new(["id-ID", "en-US", "es-ES", "pt-BR", "ja-JP", "zh-CN"], StringComparer.OrdinalIgnoreCase);

    public void Validate(string target)
    {
        if (!string.IsNullOrEmpty(target) && target != "normalize")
            throw new HbxException("HBX-CFG-REPAIR-0001: Unsupported repair target.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var theme = journal.GetSetting("theme", "Dark");
        var goal = journal.GetSetting("goal", "Everyday");
        var mode = journal.GetSetting("mode", "Beginner");
        var lang = journal.GetSetting("language", "id-ID");
        var thresh = journal.GetSetting("memory-guard-threshold", "90");
        var cd = journal.GetSetting("memory-guard-cooldown", "5");
        return Task.FromResult(new State(true, "ConfigTuple", $"{theme}|{goal}|{mode}|{lang}|{thresh}|{cd}"));
    }

    public State Desired(string target, State before)
    {
        var parts = before.Value.Split('|');
        string Pick(int idx, string def, Func<string, bool> valid) =>
            idx < parts.Length && valid(parts[idx]) ? parts[idx] : def;

        var theme = Pick(0, "Dark", v => ValidThemes.Contains(v));
        var goal = Pick(1, "Everyday", v => ValidGoals.Contains(v));
        var mode = Pick(2, "Beginner", v => ValidModes.Contains(v));
        var lang = Pick(3, "id-ID", v => ValidLangs.Contains(v));
        var thresh = int.TryParse(parts.ElementAtOrDefault(4), out var t) ? Math.Clamp(t, 60, 98).ToString(CultureInfo.InvariantCulture) : "90";
        var cd = int.TryParse(parts.ElementAtOrDefault(5), out var c) ? Math.Clamp(c, 1, 60).ToString(CultureInfo.InvariantCulture) : "5";
        return new State(true, "ConfigTuple", $"{theme}|{goal}|{mode}|{lang}|{thresh}|{cd}");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var parts = state.Value.Split('|');
        if (parts.Length != 6) throw new HbxException("HBX-CFG-REPAIR-0002: Invalid config state tuple.");
        journal.SetSettings(new Dictionary<string, string>
        {
            ["theme"] = parts[0],
            ["goal"] = parts[1],
            ["mode"] = parts[2],
            ["language"] = parts[3],
            ["memory-guard-threshold"] = parts[4],
            ["memory-guard-cooldown"] = parts[5]
        });
        return Task.CompletedTask;
    }
}

/// <summary>
/// 4. Reversible DPAPI DebloatPolicy exclusion toggle.
/// </summary>
public sealed class DebloatExclusionToggleAction(DebloatPolicy policy) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "debloat.exclusion.toggle",
        "Toggle protected application exclusion (DPAPI)",
        "Apps",
        "Add or remove an application exclusion entry in local DPAPI DebloatPolicy with read-back verification and rollback.",
        "Current user · DPAPI DocumentStore",
        "Low · reversible preference",
        "Immediate",
        "DebloatPolicy (DPAPI)",
        Reversible: true,
        RequiresElevation: false);

    public void Validate(string target)
    {
        var clean = (target ?? "").Trim();
        if (clean.Length is < 1 or > 200 || clean.Any(char.IsControl))
            throw new HbxException("HBX-DEBLOAT-ACT-0001: Enter a valid non-control application name (1–200 chars).");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var exists = policy.Exclusions().Any(x => string.Equals(x, target.Trim(), StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(new State(true, "Excluded", exists.ToString()));
    }

    public State Desired(string target, State before)
    {
        var cur = bool.TryParse(before.Value, out var b) && b;
        return new State(true, "Excluded", (!cur).ToString());
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var desired = bool.Parse(state.Value);
        if (desired) policy.AddExclusion(target.Trim());
        else policy.RemoveExclusion(target.Trim());
        return Task.CompletedTask;
    }
}

/// <summary>
/// 5. Reversible Smart Memory Guard policy updater (enabled|threshold|cooldown).
/// </summary>
public sealed class MemoryGuardPolicyAction(Journal journal) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "memory.guard.policy.apply",
        "Apply Smart Memory Guard policy & thresholds",
        "Optimize",
        "Update Smart Memory Guard monitoring toggle, alert threshold (60–98%), and cooldown (1–60 min) in SQLite with rollback to prior values.",
        "Current user · SQLite Settings",
        "Low · reversible policy",
        "Immediate",
        "HyperBoostX Journal (Memory Guard)",
        Reversible: true,
        RequiresElevation: false);

    private static (bool Enabled, int Threshold, int Cooldown) ParseTarget(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return (true, 85, 5);
        var p = target.Split('|', StringSplitOptions.TrimEntries);
        if (p.Length != 3 || !bool.TryParse(p[0], out var en) || !int.TryParse(p[1], out var th) || !int.TryParse(p[2], out var cd))
            throw new HbxException("HBX-MEMPOL-0001: Target must be '<True|False>|<60..98>|<1..60>'.");
        if (th is < 60 or > 98 || cd is < 1 or > 60)
            throw new HbxException("HBX-MEMPOL-0002: Threshold must be 60–98% and cooldown 1–60 min.");
        return (en, th, cd);
    }

    public void Validate(string target) => _ = ParseTarget(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var en = bool.TryParse(journal.GetSetting("memory-guard", "False"), out var b) && b;
        var th = int.TryParse(journal.GetSetting("memory-guard-threshold", "90"), out var t) ? Math.Clamp(t, 60, 98) : 90;
        var cd = int.TryParse(journal.GetSetting("memory-guard-cooldown", "5"), out var c) ? Math.Clamp(c, 1, 60) : 5;
        return Task.FromResult(new State(true, "MemoryGuardPolicy", $"{en}|{th}|{cd}"));
    }

    public State Desired(string target, State before)
    {
        var (en, th, cd) = ParseTarget(target);
        return new State(true, "MemoryGuardPolicy", $"{en}|{th}|{cd}");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var (en, th, cd) = ParseTarget(state.Value);
        journal.SetSettings(new Dictionary<string, string>
        {
            ["memory-guard"] = en.ToString(),
            ["memory-guard-threshold"] = th.ToString(CultureInfo.InvariantCulture),
            ["memory-guard-cooldown"] = cd.ToString(CultureInfo.InvariantCulture)
        });
        return Task.CompletedTask;
    }
}

/// <summary>
/// 6. Reversible User Settings preference updater (theme|goal|mode|language|sidebarCollapsed).
/// </summary>
public sealed class SettingsPreferencesAction(Journal journal) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "settings.preferences.apply",
        "Apply validated HyperBoostX UI preferences",
        "Settings",
        "Update theme, goal, detail mode, language, and sidebar state atomically in SQLite with full prior-preference rollback.",
        "Current user · SQLite Settings",
        "Low · reversible preference",
        "Immediate",
        "HyperBoostX Journal (Settings)",
        Reversible: true,
        RequiresElevation: false);

    private static readonly string[] ValidThemes = ["Dark", "Light"];
    private static readonly string[] ValidGoals = ["Everyday", "Gaming", "Streaming", "Music Production", "Video Editing", "Battery Life", "Troubleshooting"];
    private static readonly string[] ValidModes = ["Beginner", "Advanced", "Expert"];
    private static readonly string[] ValidLangs = ["id-ID", "en-US", "es-ES", "pt-BR", "ja-JP", "zh-CN"];

    private static string[] Parse(string target)
    {
        var p = (target ?? "").Split('|', StringSplitOptions.TrimEntries);
        if (p.Length != 5 || !ValidThemes.Contains(p[0], StringComparer.Ordinal) ||
            !ValidGoals.Contains(p[1], StringComparer.Ordinal) || !ValidModes.Contains(p[2], StringComparer.Ordinal) ||
            !ValidLangs.Contains(p[3], StringComparer.OrdinalIgnoreCase) || !bool.TryParse(p[4], out var col))
            throw new HbxException("HBX-SETACT-0001: Target must be '<Theme>|<Goal>|<Mode>|<Language>|<SidebarCollapsed>'.");
        var canonLang = ValidLangs.First(l => string.Equals(l, p[3], StringComparison.OrdinalIgnoreCase));
        return [p[0], p[1], p[2], canonLang, col.ToString()];
    }

    public void Validate(string target) => _ = Parse(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var cur = string.Join('|',
            journal.GetSetting("theme", "Dark"),
            journal.GetSetting("goal", "Everyday"),
            journal.GetSetting("mode", "Beginner"),
            journal.GetSetting("language", "id-ID"),
            journal.GetSetting("sidebar-collapsed", "False"));
        return Task.FromResult(new State(true, "SettingsTuple", cur));
    }

    public State Desired(string target, State before) => new(true, "SettingsTuple", string.Join('|', Parse(target)));

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var p = (state.Value ?? "").Split('|');
        if (p.Length != 5 || p.Any(x => x.Length > 64 || x.Any(char.IsControl)))
            throw new HbxException("HBX-SETACT-0002: Invalid settings state tuple.");
        journal.SetSettings(new Dictionary<string, string>
        {
            ["theme"] = p[0],
            ["goal"] = p[1],
            ["mode"] = p[2],
            ["language"] = p[3],
            ["sidebar-collapsed"] = p[4]
        });
        return Task.CompletedTask;
    }
}

/// <summary>
/// 7. Reversible Notification read/unread toggle in DPAPI Notifications store.
/// </summary>
public sealed class NotificationMarkReadAction(Notifications notifications) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "notifications.state.mark_read",
        "Mark persisted notification read/unread (DPAPI)",
        "Notifications",
        "Update read status of a persisted DPAPI notification event with read-back verification and rollback to prior unread/read state.",
        "Current user · DPAPI Notifications",
        "Low · reversible state",
        "Immediate",
        "Notifications (DPAPI DocumentStore)",
        Reversible: true,
        RequiresElevation: false);

    private static (string Id, bool DesiredRead) Parse(string target)
    {
        var p = (target ?? "").Split('|', StringSplitOptions.TrimEntries);
        if (p.Length is < 1 or > 2 || !Guid.TryParseExact(p[0], "N", out _))
            throw new HbxException("HBX-NACT-0001: Target must be '<32hexId>' or '<32hexId>|<True|False>'.");
        var read = p.Length == 1 || (bool.TryParse(p[1], out var b) ? b : throw new HbxException("HBX-NACT-0002: Second segment must be True or False."));
        return (p[0], read);
    }

    public void Validate(string target)
    {
        var (id, _) = Parse(target);
        if (!notifications.History.Any(n => string.Equals(n.Id, id, StringComparison.Ordinal)))
            throw new HbxException($"HBX-NACT-0003: Notification '{id}' was not found.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var (id, _) = Parse(target);
        var item = notifications.History.First(n => string.Equals(n.Id, id, StringComparison.Ordinal));
        return Task.FromResult(new State(true, "NotificationIsRead", item.IsRead.ToString()));
    }

    public State Desired(string target, State before)
    {
        var (_, desiredRead) = Parse(target);
        return new State(true, "NotificationIsRead", desiredRead.ToString());
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var (id, _) = Parse(target);
        notifications.SetRead(id, bool.Parse(state.Value));
        return Task.CompletedTask;
    }
}

/// <summary>
/// 8. Trust Center SQLite backup & manifest integrity repair verification action.
/// </summary>
public sealed class TrustIntegrityAuditRepairAction(Journal journal, SecureScriptRunner? scriptRunner = null) : ISystemAction
{
    private long _auditSeq;
    public ActionInfo Info { get; } = new(
        "trust.integrity.audit_repair",
        "Verify manifests & refresh trusted SQLite backup",
        "License Center",
        "Verify script backend SHA-256 manifest, run SQLite quick_check, and refresh the local SQLite integrity backup safely.",
        "Current user · Trust Center",
        "Low · safe trust remediation",
        "Immediate",
        "Trust Center + SecureScriptRunner + SQLite",
        Reversible: true,
        RequiresElevation: false);

    public void Validate(string target)
    {
        if (!string.IsNullOrEmpty(target))
            throw new HbxException("HBX-TRUST-ACT-0001: Trust integrity repair does not accept a custom target.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        return Task.FromResult(new State(true, "TrustAuditSequence", _auditSeq.ToString(CultureInfo.InvariantCulture)));
    }

    public State Desired(string target, State before) =>
        new(true, "TrustAuditSequence", (_auditSeq + 1).ToString(CultureInfo.InvariantCulture));

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        if (long.TryParse(state.Value, out var requested) && requested <= _auditSeq)
        {
            Interlocked.Exchange(ref _auditSeq, requested);
            return Task.CompletedTask;
        }
        // Separate read-only connection backup (avoids reentrant Journal.Acquire lock inside ActionEngine.WriteAsync)
        var dbPath = SafePaths.Under(journal.Root, "hyperboostx.db");
        var backupPath = SafePaths.Under(journal.Root, "hyperboostx.backup.db");
        using (var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 5 }.ToString()))
        using (var dest = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backupPath, Pooling = false, DefaultTimeout = 5 }.ToString()))
        {
            source.Open();
            dest.Open();
            source.BackupDatabase(dest);
        }
        if (!string.Equals(journal.IntegrityCheck(), "ok", StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-TRUST-ACT-0002: SQLite quick_check failed.");
        if (scriptRunner is not null && !scriptRunner.ValidateManifestIntegrity(out var issues))
            throw new HbxException("HBX-TRUST-ACT-0003: Script backend manifest check failed: " + string.Join("; ", issues.Take(3)));
        Interlocked.Increment(ref _auditSeq);
        return Task.CompletedTask;
    }
}

/// <summary>
/// 9. Reversible Notification Alert Rule persistence action in DPAPI Notifications store.
/// </summary>
public sealed class NotificationRuleApplyAction(Notifications notifications) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "notifications.rule.apply",
        "Configure persisted notification alert rule (DPAPI)",
        "Notifications",
        "Create or update a local threshold alert rule (CPU|RAM|GPU|Temp|Disk, 50–99%, 1–60 min cooldown) in DPAPI storage with full prior-rule rollback.",
        "Current user · DPAPI Notifications",
        "Low · reversible rule",
        "Immediate",
        "Notifications (DPAPI DocumentStore)",
        Reversible: true,
        RequiresElevation: false);

    private static (string Metric, int Threshold, int Cooldown, bool Enabled) Parse(string target)
    {
        var p = (target ?? "").Split('|', StringSplitOptions.TrimEntries);
        if (p.Length != 4)
            throw new HbxException("HBX-NRULE-0001: Target must be '<CPU|RAM|GPU|Temp|Disk>|<50..99>|<1..60>|<True|False>'.");
        var metric = Notifications.ValidRuleMetrics.FirstOrDefault(m => string.Equals(m, p[0], StringComparison.OrdinalIgnoreCase))
            ?? throw new HbxException("HBX-NRULE-0002: Metric must be CPU, RAM, GPU, Temp, or Disk.");
        if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var th) || th is < 50 or > 99)
            throw new HbxException("HBX-NRULE-0003: Threshold must be between 50 and 99.");
        if (!int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var cd) || cd is < 1 or > 60)
            throw new HbxException("HBX-NRULE-0004: Cooldown must be between 1 and 60 minutes.");
        if (!bool.TryParse(p[3], out var en))
            throw new HbxException("HBX-NRULE-0005: Enabled must be True or False.");
        return (metric, th, cd, en);
    }

    public void Validate(string target) => _ = Parse(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        var (metric, _, _, _) = Parse(target);
        token.ThrowIfCancellationRequested();
        var existing = notifications.Rules.FirstOrDefault(r => string.Equals(r.Metric, metric, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(existing is null
            ? new State(false, "NotificationRule", "")
            : new State(true, "NotificationRule", $"{existing.Metric}|{existing.ThresholdPercent}|{existing.CooldownMinutes}|{existing.Enabled}"));
    }

    public State Desired(string target, State before)
    {
        var (metric, th, cd, en) = Parse(target);
        return new State(true, "NotificationRule", $"{metric}|{th}|{cd}|{en}");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        var (metric, _, _, _) = Parse(target);
        token.ThrowIfCancellationRequested();
        if (!state.Exists || string.IsNullOrWhiteSpace(state.Value))
        {
            notifications.RemoveRule(metric);
            return Task.CompletedTask;
        }
        var (m, th, cd, en) = Parse(state.Value);
        notifications.UpsertRule(m, th, cd, en);
        return Task.CompletedTask;
    }
}
