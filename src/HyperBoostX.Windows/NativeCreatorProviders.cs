using System.Security;
using Microsoft.Win32;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Native read-only creator/audio providers: ASIO driver registry enumeration (HKLM\SOFTWARE\ASIO)
/// and read-only OBS Studio profile parser (%APPDATA%\obs-studio\basic\profiles\*\basic.ini).
/// Never launches, injects into, or modifies OBS or DAW software.
/// </summary>
public static class NativeCreatorProviders
{
    public static IReadOnlyList<Fact> ReadAsioDrivers()
    {
        var facts = new List<Fact>();
        if (!OperatingSystem.IsWindows())
        {
            facts.Add(new("ASIO audio drivers", "Unavailable on non-Windows OS", @"HKLM\SOFTWARE\ASIO", "Unavailable", "Unavailable"));
            return facts;
        }

        var drivers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var asio = baseKey.OpenSubKey(@"SOFTWARE\ASIO");
                if (asio is null) continue;
                foreach (var name in asio.GetSubKeyNames().Take(100))
                {
                    using var sub = asio.OpenSubKey(name);
                    var desc = sub?.GetValue("Description")?.ToString();
                    drivers.Add(string.IsNullOrWhiteSpace(desc) ? name : desc);
                }
            }
            catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException) { }
        }

        if (drivers.Count == 0)
            facts.Add(new("ASIO audio drivers", "0 ASIO drivers registered in HKLM\\SOFTWARE\\ASIO (WASAPI endpoints remain available)", @"HKLM\SOFTWARE\ASIO", "Direct", "Available"));
        else
            facts.Add(new("ASIO audio drivers", $"{drivers.Count} registered: " + string.Join(", ", drivers.OrderBy(d => d, StringComparer.OrdinalIgnoreCase).Take(16)), @"HKLM\SOFTWARE\ASIO", "Direct", "Available"));
        return facts;
    }

    public static IReadOnlyList<Fact> ReadObsProfilesReadOnly(string? obsRootOverride = null)
    {
        var facts = new List<Fact>();
        var obsRoot = obsRootOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio");
        var profilesDir = Path.Combine(obsRoot, "basic", "profiles");
        if (!Directory.Exists(profilesDir))
        {
            facts.Add(new("OBS profile config", "No OBS Studio profile directory detected (read-only)", @"%APPDATA%\obs-studio\basic\profiles", "Direct", "Available"));
            return facts;
        }

        var found = 0;
        try
        {
            foreach (var profileDir in Directory.EnumerateDirectories(profilesDir).Take(10))
            {
                var ini = Path.Combine(profileDir, "basic.ini");
                if (!File.Exists(ini)) continue;
                var info = new FileInfo(ini);
                if (info.Length > 512 * 1024) continue;
                found++;
                var lines = File.ReadAllLines(ini);
                string? FindKey(string key) => lines
                    .FirstOrDefault(l => l.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                    ?.Split('=', 2)[1].Trim();

                var baseCx = FindKey("BaseCX");
                var baseCy = FindKey("BaseCY");
                var outCx = FindKey("OutputCX");
                var outCy = FindKey("OutputCY");
                var fps = FindKey("FPSCommon") ?? FindKey("FPSInt");
                var enc = FindKey("StreamEncoder") ?? FindKey("Encoder") ?? FindKey("RecEncoder");

                var resText = !string.IsNullOrWhiteSpace(outCx) && !string.IsNullOrWhiteSpace(outCy)
                    ? $"{outCx}x{outCy}"
                    : (!string.IsNullOrWhiteSpace(baseCx) && !string.IsNullOrWhiteSpace(baseCy) ? $"{baseCx}x{baseCy}" : "Default");
                var profileName = Path.GetFileName(profileDir);
                facts.Add(new($"OBS profile · {profileName}", $"Output: {resText} · FPS: {fps ?? "Default"} · Encoder: {enc ?? "Default"} (read-only)", ReportExport.Redact(ini), "Direct", "Available"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            facts.Add(new("OBS profile config", "Unavailable: " + ex.GetType().Name, @"%APPDATA%\obs-studio", "Unavailable", "Unavailable"));
            return facts;
        }

        if (found == 0)
            facts.Add(new("OBS profile config", "OBS profiles folder present, no readable basic.ini found", @"%APPDATA%\obs-studio\basic\profiles", "Direct", "Available"));
        return facts;
    }
}
