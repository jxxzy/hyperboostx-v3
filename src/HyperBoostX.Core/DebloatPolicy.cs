namespace HyperBoostX.Core;

public sealed class DebloatPolicy(DocumentStore store)
{
    private static readonly string[] EssentialTokens =
    [
        "microsoft visual c++", ".net", "windows desktop runtime", "edge webview2", "windows security",
        "defender", "microsoft store", "app installer", "hevc", "av1", "directx", "vulkan",
        "nvidia", "amd", "radeon", "intel", "realtek", "audio", "bluetooth", "wi-fi", "wifi", "ethernet",
        "chipset", "driver", "vanguard", "battleye", "easyanticheat", "faceit", "icue", "armoury", "msi center", "nzxt", "hyperboostx"
    ];

    public IReadOnlyList<string> Exclusions() =>
        store.Read("debloat-exclusions", new List<string>()).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();

    public void AddExclusion(string appName)
    {
        appName = appName?.Trim() ?? "";
        if (appName.Length is < 1 or > 200 || appName.Any(char.IsControl))
            throw new HbxException("HBX-DEBLOAT-0001: Enter a valid application name to exclude.");
        store.Update("debloat-exclusions", new List<string>(), items =>
        {
            if (items.Count >= 500) throw new HbxException("HBX-DEBLOAT-0002: Exclusion limit of 500 items reached.");
            if (!items.Any(existing => string.Equals(existing, appName, StringComparison.OrdinalIgnoreCase)))
                items.Add(appName);
            return items;
        });
    }

    public void RemoveExclusion(string appName) =>
        store.Update("debloat-exclusions", new List<string>(), items =>
            items.Where(existing => !string.Equals(existing, appName, StringComparison.OrdinalIgnoreCase)).ToList());

    public static bool IsEssential(string appName, string? publisher = null)
    {
        var combined = (appName ?? "") + " " + (publisher ?? "");
        return EssentialTokens.Any(token => combined.Contains(token, StringComparison.OrdinalIgnoreCase));
    }

    public string Classify(string appName, string? publisher = null)
    {
        if (IsEssential(appName, publisher)) return "Protected (essential/system/driver)";
        if (Exclusions().Any(ex => string.Equals(ex, appName, StringComparison.OrdinalIgnoreCase))) return "User Excluded";
        return "Optional (review before uninstalling in Windows Settings)";
    }
}
