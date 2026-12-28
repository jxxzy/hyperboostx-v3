using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record DiscoveredGame(string Name, string Launcher, string Executable, string InstallDirectory)
{
    public override string ToString() => $"{Name} [{Launcher}] — {(string.IsNullOrEmpty(Executable) ? InstallDirectory : Executable)}";
}

public static partial class GameDiscovery
{
    private static readonly string[] SkipExeTokens = ["unins", "uninst", "crash", "redist", "vcredist", "dxsetup", "dotnet", "updater", "helper", "launcher", "easyanticheat", "battleye", "report", "setup", "install"];

    public static IReadOnlyList<string> ParseSteamLibraryFolders(string vdfContent)
    {
        var paths = new List<string>();
        if (string.IsNullOrWhiteSpace(vdfContent)) return paths;
        foreach (Match match in SteamPathRegex().Matches(vdfContent))
        {
            var raw = match.Groups[1].Value.Replace("\\\\", "\\").Trim();
            if (!string.IsNullOrWhiteSpace(raw) && !paths.Contains(raw, StringComparer.OrdinalIgnoreCase))
                paths.Add(raw);
        }
        return paths;
    }

    public static (string? Name, string? InstallDir) ParseSteamAppManifest(string acfContent)
    {
        if (string.IsNullOrWhiteSpace(acfContent)) return (null, null);
        var nameMatch = SteamNameRegex().Match(acfContent);
        var dirMatch = SteamInstallDirRegex().Match(acfContent);
        return (nameMatch.Success ? nameMatch.Groups[1].Value.Trim() : null,
                dirMatch.Success ? dirMatch.Groups[1].Value.Trim() : null);
    }

    public static DiscoveredGame? ParseEpicManifest(string jsonContent)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonContent);
            var root = doc.RootElement;
            if (!root.TryGetProperty("DisplayName", out var nameEl) || !root.TryGetProperty("InstallLocation", out var locEl)) return null;
            var name = nameEl.GetString()?.Trim();
            var location = locEl.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(location)) return null;
            var launchExe = root.TryGetProperty("LaunchExecutable", out var exeEl) ? exeEl.GetString()?.Trim() : null;
            var fullExe = !string.IsNullOrWhiteSpace(launchExe) ? Path.Combine(location, launchExe.Replace('/', '\\')) : "";
            return new(name, "Epic Games", fullExe, location);
        }
        catch (JsonException) { return null; }
    }

    public static Task<(IReadOnlyList<DiscoveredGame> Games, DiagnosticReport Report)> DiscoverAsync(CancellationToken token) => Task.Run(() =>
    {
        var discovered = new List<DiscoveredGame>();
        var facts = new List<Fact>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(DiscoveredGame game)
        {
            var key = $"{game.Launcher}|{game.Name}|{game.InstallDirectory}";
            if (seen.Add(key) && discovered.Count < 300) discovered.Add(game);
        }

        // 1. Steam
        try
        {
            using var steamKey = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            var steamPath = steamKey?.GetValue("SteamPath")?.ToString()?.Replace('/', '\\');
            if (!string.IsNullOrWhiteSpace(steamPath) && Directory.Exists(steamPath))
            {
                var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { steamPath };
                var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                    foreach (var lib in ParseSteamLibraryFolders(File.ReadAllText(vdf))) libraries.Add(lib);
                var count = 0;
                foreach (var lib in libraries)
                {
                    token.ThrowIfCancellationRequested();
                    var appsDir = Path.Combine(lib, "steamapps");
                    if (!Directory.Exists(appsDir)) continue;
                    foreach (var acf in Directory.EnumerateFiles(appsDir, "appmanifest_*.acf").Take(300))
                    {
                        token.ThrowIfCancellationRequested();
                        var (name, dir) = ParseSteamAppManifest(File.ReadAllText(acf));
                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dir)) continue;
                        var installPath = Path.Combine(appsDir, "common", dir);
                        var exe = FindMainExecutable(installPath);
                        Add(new(name, "Steam", exe, installPath));
                        count++;
                    }
                }
                facts.Add(new("Steam discovery", $"{count} installed title(s) found", "HKCU SteamPath + appmanifest_*.acf"));
            }
            else facts.Add(new("Steam discovery", "Not installed or SteamPath unavailable", "HKCU\\Software\\Valve\\Steam", "Direct", "Available"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            facts.Add(new("Steam discovery", "Unavailable: " + e.GetType().Name, "Steam manifest inspection", "Unavailable", "Unavailable"));
        }

        // 2. Epic Games
        try
        {
            var epicDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (Directory.Exists(epicDir))
            {
                var count = 0;
                foreach (var item in Directory.EnumerateFiles(epicDir, "*.item").Take(200))
                {
                    token.ThrowIfCancellationRequested();
                    var game = ParseEpicManifest(File.ReadAllText(item));
                    if (game is null) continue;
                    var exe = File.Exists(game.Executable) ? game.Executable : FindMainExecutable(game.InstallDirectory);
                    Add(game with { Executable = exe });
                    count++;
                }
                facts.Add(new("Epic Games discovery", $"{count} installed title(s) found", "EpicGamesLauncher Manifests"));
            }
            else facts.Add(new("Epic Games discovery", "No Epic Games manifest folder found", "ProgramData\\Epic", "Direct", "Available"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            facts.Add(new("Epic Games discovery", "Unavailable: " + e.GetType().Name, "Epic manifest inspection", "Unavailable", "Unavailable"));
        }

        // 3. GOG Galaxy
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
            using var gogKey = baseKey.OpenSubKey(@"SOFTWARE\GOG.com\Games");
            var count = 0;
            if (gogKey is not null)
            {
                foreach (var sub in gogKey.GetSubKeyNames().Take(200))
                {
                    token.ThrowIfCancellationRequested();
                    using var entry = gogKey.OpenSubKey(sub);
                    var name = entry?.GetValue("gameName")?.ToString();
                    var exe = entry?.GetValue("exe")?.ToString() ?? "";
                    var dir = entry?.GetValue("path")?.ToString() ?? "";
                    if (!string.IsNullOrWhiteSpace(name)) { Add(new(name, "GOG", exe, dir)); count++; }
                }
            }
            facts.Add(new("GOG discovery", $"{count} installed title(s) found", "HKLM\\SOFTWARE\\WOW6432Node\\GOG.com\\Games"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            facts.Add(new("GOG discovery", "Unavailable: " + e.GetType().Name, "GOG registry inspection", "Unavailable", "Unavailable"));
        }

        // 4. Rockstar Games
        try
        {
            var count = 0;
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;
                foreach (var sub in uninstall.GetSubKeyNames().Take(800))
                {
                    token.ThrowIfCancellationRequested();
                    using var app = uninstall.OpenSubKey(sub);
                    var publisher = app?.GetValue("Publisher")?.ToString() ?? "";
                    var name = app?.GetValue("DisplayName")?.ToString() ?? "";
                    if (!publisher.Contains("Rockstar", StringComparison.OrdinalIgnoreCase) && !name.Contains("Grand Theft Auto", StringComparison.OrdinalIgnoreCase) && !name.Contains("Red Dead Redemption", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.Contains("Launcher", StringComparison.OrdinalIgnoreCase) || name.Contains("Social Club", StringComparison.OrdinalIgnoreCase)) continue;
                    var dir = app?.GetValue("InstallLocation")?.ToString() ?? "";
                    var exe = FindMainExecutable(dir);
                    Add(new(name, "Rockstar Games", exe, dir));
                    count++;
                }
            }
            facts.Add(new("Rockstar discovery", $"{count} installed title(s) found", "Uninstall registry (Rockstar Games)"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            facts.Add(new("Rockstar discovery", "Unavailable: " + e.GetType().Name, "Rockstar registry inspection", "Unavailable", "Unavailable"));
        }

        // 5. Xbox / Microsoft Store XboxGames folders
        try
        {
            var count = 0;
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
            {
                var xboxRoot = Path.Combine(drive.RootDirectory.FullName, "XboxGames");
                if (!Directory.Exists(xboxRoot)) continue;
                foreach (var gameDir in Directory.EnumerateDirectories(xboxRoot).Take(100))
                {
                    token.ThrowIfCancellationRequested();
                    var contentDir = Path.Combine(gameDir, "Content");
                    var scanDir = Directory.Exists(contentDir) ? contentDir : gameDir;
                    var exe = FindMainExecutable(scanDir);
                    Add(new(Path.GetFileName(gameDir), "Xbox", exe, scanDir));
                    count++;
                }
            }
            facts.Add(new("Xbox discovery", $"{count} installed title(s) found", "Fixed drives \\XboxGames"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            facts.Add(new("Xbox discovery", "Unavailable: " + e.GetType().Name, "XboxGames inspection", "Unavailable", "Unavailable"));
        }

        foreach (var g in discovered)
            facts.Add(new($"{g.Name} [{g.Launcher}]", string.IsNullOrEmpty(g.Executable) ? $"Folder: {g.InstallDirectory} (select .exe manually)" : g.Executable, $"{g.Launcher} read-only discovery"));

        var report = new DiagnosticReport("Game Discovery", DateTimeOffset.UtcNow, facts, []);
        return ((IReadOnlyList<DiscoveredGame>)discovered, report);
    }, token);

    private static string FindMainExecutable(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return "";
        try
        {
            var candidates = Directory.EnumerateFiles(directory, "*.exe", SearchOption.TopDirectoryOnly)
                .Concat(Directory.EnumerateDirectories(directory).Take(8).SelectMany(sub =>
                {
                    try { return Directory.EnumerateFiles(sub, "*.exe", SearchOption.TopDirectoryOnly).Take(12); }
                    catch { return []; }
                }))
                .Where(path => !SkipExeTokens.Any(tok => Path.GetFileNameWithoutExtension(path).Contains(tok, StringComparison.OrdinalIgnoreCase)))
                .Select(path => { try { return (Path: path, Size: new FileInfo(path).Length); } catch { return (Path: path, Size: 0L); } })
                .OrderByDescending(item => item.Size)
                .FirstOrDefault();
            return candidates.Path ?? "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    [GeneratedRegex(@"""path""\s+""([^""]+)""", RegexOptions.IgnoreCase)] private static partial Regex SteamPathRegex();
    [GeneratedRegex(@"""name""\s+""([^""]+)""", RegexOptions.IgnoreCase)] private static partial Regex SteamNameRegex();
    [GeneratedRegex(@"""installdir""\s+""([^""]+)""", RegexOptions.IgnoreCase)] private static partial Regex SteamInstallDirRegex();
}
