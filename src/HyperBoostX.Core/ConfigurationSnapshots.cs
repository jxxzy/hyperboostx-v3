namespace HyperBoostX.Core;

public sealed record ConfigSnapshot(
    string Id,
    string Name,
    DateTimeOffset CreatedAt,
    Dictionary<string, string> CapturedStates,
    string Notes = "")
{
    public override string ToString() => $"{Name} · {CapturedStates.Count} setting(s) · {CreatedAt.ToLocalTime():g}";
}

public sealed class ConfigurationSnapshots(DocumentStore store)
{
    public IReadOnlyList<ConfigSnapshot> List() =>
        store.Read("config-snapshots", new List<ConfigSnapshot>()).OrderByDescending(s => s.CreatedAt).ToArray();

    public ConfigSnapshot Save(string name, Dictionary<string, string> states, string notes = "")
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100 || name.Any(char.IsControl))
            throw new HbxException("HBX-SNAP-0001: Snapshot name must be 1–100 non-control characters.");
        if (states is null || states.Count == 0)
            throw new HbxException("HBX-SNAP-0002: Snapshot must contain at least one captured state.");
        if (notes.Length > 500)
            throw new HbxException("HBX-SNAP-0003: Snapshot notes exceed 500 characters.");
        var snapshot = new ConfigSnapshot(Guid.NewGuid().ToString("N")[..12], name.Trim(), DateTimeOffset.UtcNow, new Dictionary<string, string>(states, StringComparer.Ordinal), notes.Trim());
        store.Update("config-snapshots", new List<ConfigSnapshot>(), items =>
        {
            items.Add(snapshot);
            return items.TakeLast(50).ToList();
        });
        return snapshot;
    }

    public void Remove(string id) =>
        store.Update("config-snapshots", new List<ConfigSnapshot>(), items => items.Where(s => s.Id != id).ToList());

    public static DiagnosticReport Diff(ConfigSnapshot snapshot, Dictionary<string, string> liveStates)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(liveStates);
        var facts = new List<Fact>
        {
            new("Snapshot", snapshot.Name, $"Captured {snapshot.CreatedAt.ToLocalTime():G}", "Direct", "Available")
        };
        var changed = 0;
        var unchanged = 0;
        foreach (var key in snapshot.CapturedStates.Keys.Union(liveStates.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal))
        {
            snapshot.CapturedStates.TryGetValue(key, out var before);
            liveStates.TryGetValue(key, out var current);
            if (string.Equals(before, current, StringComparison.Ordinal))
            {
                unchanged++;
                facts.Add(new($"Unchanged · {key}", current ?? "Unavailable", "Snapshot vs live state", "Direct", "Available"));
            }
            else
            {
                changed++;
                facts.Add(new($"Changed · {key}", $"{before ?? "Unavailable"} → {current ?? "Unavailable"}", "Snapshot vs live state", "Measured", "Available"));
            }
        }
        facts.Insert(1, new("Comparison summary", $"{changed} changed · {unchanged} unchanged", "Snapshot integrity check", "Calculated", "Available"));
        return new("Backup Snapshot Diff", DateTimeOffset.UtcNow, facts, []);
    }
}
