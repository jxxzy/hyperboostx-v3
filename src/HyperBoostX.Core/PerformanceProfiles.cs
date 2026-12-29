namespace HyperBoostX.Core;

public sealed record PerformanceProfileSpec(
    string Id,
    string Name,
    string Category,
    string Description,
    IReadOnlyList<string> ActionIds,
    bool BuiltIn = true)
{
    public override string ToString() => $"{Name} ({ActionIds.Count} actions)";
}

public sealed record ProfilePreviewSummary(
    PerformanceProfileSpec Profile,
    IReadOnlyList<Preview> Previews,
    IReadOnlyList<string> SkippedReasons,
    IReadOnlyList<string> Conflicts)
{
    public bool CanApply => Conflicts.Count == 0 && Previews.Count > 0;
}

public sealed class PerformanceProfiles(DocumentStore store)
{
    private static readonly (string First, string Second)[] Contradictions =
    [
        ("windows.visual.transparency.disable", "windows.visual.transparency.enable"),
        ("gaming.capture.disable", "gaming.capture.enable"),
        ("windows.gamemode.disable", "windows.gamemode.enable"),
        ("windows.visual.taskbar_animations.disable", "windows.visual.taskbar_animations.enable"),
        ("windows.privacy.advertising_id.disable", "windows.privacy.advertising_id.enable"),
        ("windows.privacy.tailored_experiences.disable", "windows.privacy.tailored_experiences.enable"),
        ("windows.privacy.app_launch_tracking.disable", "windows.privacy.app_launch_tracking.enable"),
        ("windows.privacy.online_speech.disable", "windows.privacy.online_speech.enable"),
        ("windows.notifications.tips.disable", "windows.notifications.tips.enable"),
        ("windows.gaming.gamebar_tips.disable", "windows.gaming.gamebar_tips.enable"),
        ("windows.storage.storage_sense.disable", "windows.storage.storage_sense.enable"),
        ("windows.visual.selection_shadow.disable", "windows.visual.selection_shadow.enable"),
        ("windows.explorer.sync_notifications.disable", "windows.explorer.sync_notifications.enable")
    ];

    public static IReadOnlyList<PerformanceProfileSpec> BuiltIn { get; } =
    [
        new("safe-boost", "Safe Boost", "One Click Boost", "Disables Windows transparency and enables Windows Game Mode using reversible current-user preferences.",
            ["windows.visual.transparency.disable", "windows.gamemode.enable"]),
        new("balanced", "Balanced", "Performance Profile", "Restores Windows transparency while keeping Game Mode enabled for everyday responsiveness.",
            ["windows.visual.transparency.enable", "windows.gamemode.enable"]),
        new("max-safe", "Maximum Safe Performance", "Performance Profile", "Disables transparency, taskbar animations, and background game capture while enabling Game Mode.",
            ["windows.visual.transparency.disable", "windows.visual.taskbar_animations.disable", "gaming.capture.disable", "windows.gamemode.enable"]),
        new("gaming", "Gaming", "Performance Profile", "Enables Game Mode and disables Windows game capture and transparency for gaming sessions.",
            ["windows.gamemode.enable", "gaming.capture.disable", "windows.visual.transparency.disable"]),
        new("competitive-gaming", "Competitive Gaming", "Performance Profile", "Minimizes reversible desktop visual overhead and background capture preferences while enabling Game Mode.",
            ["windows.gamemode.enable", "gaming.capture.disable", "windows.visual.transparency.disable", "windows.visual.taskbar_animations.disable"]),
        new("streaming", "Streaming", "Performance Profile", "Enables Game Mode and disables transparency while keeping Windows capture preferences untouched for streaming workflows.",
            ["windows.gamemode.enable", "windows.visual.transparency.disable"]),
        new("content-creation", "Content Creation", "Performance Profile", "Reduces desktop visual overhead without altering game capture or creator devices.",
            ["windows.visual.transparency.disable", "windows.visual.taskbar_animations.disable"]),
        new("office", "Office", "Performance Profile", "Disables taskbar animations and advertising ID preference for clean productivity use.",
            ["windows.visual.taskbar_animations.disable", "windows.privacy.advertising_id.disable"]),
        new("low-end", "Low Specification PC", "Performance Profile", "Reduces desktop visual effects and background capture overhead on resource-constrained PCs.",
            ["windows.visual.transparency.disable", "windows.visual.taskbar_animations.disable", "gaming.capture.disable"]),
        new("laptop-battery", "Laptop Battery", "Performance Profile", "Reduces desktop compositing animations to lower UI overhead; pair with a Balanced or Power Saver plan.",
            ["windows.visual.transparency.disable", "windows.visual.taskbar_animations.disable"]),
        new("quiet", "Quiet Mode", "Performance Profile", "Disables desktop transparency with minimal system changes.",
            ["windows.visual.transparency.disable"]),
        new("windows-default", "Windows Default Restore", "Performance Profile", "Re-enables standard Windows transparency, taskbar animations, and game capture preferences.",
            ["windows.visual.transparency.enable", "windows.visual.taskbar_animations.enable", "gaming.capture.enable"])
    ];

    public IReadOnlyList<PerformanceProfileSpec> All() => BuiltIn.Concat(Custom()).ToArray();
    public IReadOnlyList<PerformanceProfileSpec> Custom() => store.Read("custom-profiles", new List<PerformanceProfileSpec>());

    public static IReadOnlyList<string> DetectConflicts(IReadOnlyList<string> actionIds)
    {
        var conflicts = new List<string>();
        var set = new HashSet<string>(actionIds, StringComparer.Ordinal);
        foreach (var (first, second) in Contradictions)
            if (set.Contains(first) && set.Contains(second))
                conflicts.Add($"Conflicting actions in profile: '{first}' and '{second}'.");
        return conflicts;
    }

    public PerformanceProfileSpec SaveCustom(string name, string description, IReadOnlyList<string> actionIds, IReadOnlyList<ActionInfo> registered)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Any(char.IsControl))
            throw new HbxException("HBX-PROF-0001: Profile name must be 1–80 non-control characters.");
        if (description is null || description.Length > 400)
            throw new HbxException("HBX-PROF-0002: Profile description exceeds 400 characters.");
        if (actionIds is null || actionIds.Count == 0 || actionIds.Count > 16)
            throw new HbxException("HBX-PROF-0003: Custom profile must contain 1–16 registered actions.");
        var allowed = registered.Where(a => !a.RequiresElevation && a.Id is not ("windows.power.set_plan" or "startup.current_user.disable" or "storage.temp.quarantine" or "process.priority.set"))
            .Select(a => a.Id).ToHashSet(StringComparer.Ordinal);
        var distinct = actionIds.Distinct(StringComparer.Ordinal).ToArray();
        if (distinct.Any(id => !allowed.Contains(id)))
            throw new HbxException("HBX-PROF-0004: Custom profile contains an unregistered or target-specific action.");
        var conflicts = DetectConflicts(distinct);
        if (conflicts.Count > 0) throw new HbxException("HBX-PROF-0005: " + string.Join(" ", conflicts));
        var spec = new PerformanceProfileSpec("custom-" + Guid.NewGuid().ToString("N")[..12], name.Trim(), "Custom Profile", description.Trim(), distinct, false);
        store.Update("custom-profiles", new List<PerformanceProfileSpec>(), items =>
        {
            if (items.Count >= 50) throw new HbxException("HBX-PROF-0006: Maximum of 50 custom profiles reached.");
            items.Add(spec);
            return items;
        });
        return spec;
    }

    public void RemoveCustom(string id) =>
        store.Update("custom-profiles", new List<PerformanceProfileSpec>(), items => items.Where(item => item.Id != id).ToList());

    public PerformanceProfileSpec Duplicate(string id, IReadOnlyList<ActionInfo> registered)
    {
        var source = All().FirstOrDefault(p => p.Id == id)
            ?? throw new HbxException("HBX-PROF-0007: Selected profile was not found.");
        var copyName = (source.Name + " (Copy)");
        if (copyName.Length > 80) copyName = copyName[..80];
        return SaveCustom(copyName, source.Description, source.ActionIds, registered);
    }

    public string ExportCustomJson(string? id = null)
    {
        var list = id is null ? All().ToArray() : All().Where(p => p.Id == id).ToArray();
        if (list.Length == 0) throw new HbxException("HBX-PROF-0007: Selected profile was not found.");
        return Json.Write(list);
    }

    public int ImportCustomJson(string json, IReadOnlyList<ActionInfo> registered)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 256 * 1024)
            throw new HbxException("HBX-PROF-0008: Profile import JSON is empty or exceeds 256 KiB.");
        var parsed = Json.Read<PerformanceProfileSpec[]>(json);
        if (parsed.Length == 0 || parsed.Length > 25)
            throw new HbxException("HBX-PROF-0009: Profile import must contain 1–25 profiles.");
        var imported = 0;
        foreach (var item in parsed)
        {
            if (item is null) throw new HbxException("HBX-PROF-0010: Profile import contains a null entry.");
            SaveCustom(item.Name, item.Description ?? "", item.ActionIds, registered);
            imported++;
        }
        return imported;
    }

    public static async Task<ProfilePreviewSummary> PreviewAsync(PerformanceProfileSpec profile, ActionEngine engine, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var conflicts = DetectConflicts(profile.ActionIds);
        if (conflicts.Count > 0) return new(profile, [], [], conflicts);
        var previews = new List<Preview>();
        var skipped = new List<string>();
        foreach (var actionId in profile.ActionIds)
        {
            try
            {
                previews.Add(await engine.PreviewAsync(actionId, "", token));
            }
            catch (HbxException exception)
            {
                skipped.Add($"{actionId}: {exception.Message}");
            }
        }
        return new(profile, previews, skipped, conflicts);
    }
}
