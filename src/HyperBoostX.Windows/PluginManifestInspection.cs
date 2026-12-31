using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record PluginManifest(int SchemaVersion,string Id,string Version,string MinimumAppVersion,string Publisher,string EntryAssembly,string Sha256,string[] Permissions);

public static class PluginManifestInspection
{
    private static readonly HashSet<string> AllowedPermissions=new(["Diagnostics.Read","Reports.Write","Notifications.Local"],StringComparer.Ordinal);
    private static readonly JsonSerializerOptions StrictJson=new(){PropertyNameCaseInsensitive=false,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    public static Task<DiagnosticReport> ScanAsync(string root,Version appVersion,CancellationToken token)=>Task.Run(()=>
    {
        Directory.CreateDirectory(root);var facts=new List<Fact>();var findings=new List<Finding>();var directories=Directory.EnumerateDirectories(root).Take(101).ToArray();
        if(directories.Length>100)facts.Add(new("Plugin inventory coverage","Truncated at 100 plugin directories",root,"Unavailable","Unavailable"));
        foreach(var directory in directories.Take(100))
        {
            token.ThrowIfCancellationRequested();var manifestPath=Path.Combine(directory,"plugin.json");if(!File.Exists(manifestPath)){facts.Add(new(Path.GetFileName(directory),"Rejected: plugin.json missing",directory,"Unavailable","Unavailable"));continue;}
            try
            {
                var manifestInfo=new FileInfo(manifestPath);if(manifestInfo.Length>64*1024)throw new HbxException("Manifest exceeds 64 KiB.");
                var manifest=JsonSerializer.Deserialize<PluginManifest>(File.ReadAllText(manifestPath),StrictJson)??throw new HbxException("Manifest is empty.");Validate(manifest);
                var assemblyPath=SafeAssemblyPath(directory,manifest.EntryAssembly);var actualHash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assemblyPath)));var hashMatches=string.Equals(actualHash,manifest.Sha256,StringComparison.OrdinalIgnoreCase);
                var compatible=Version.TryParse(manifest.MinimumAppVersion,out var minimum)&&appVersion>=minimum;var trust=ReleasePackageInspection.VerifyAuthenticode(assemblyPath);var permissionsValid=manifest.Permissions.All(AllowedPermissions.Contains);
                var status=hashMatches&&compatible&&trust.Trusted&&permissionsValid?"Trusted manifest (review only)":"Rejected";
                facts.Add(new(manifest.Id,$"{status} · version {manifest.Version} · publisher {manifest.Publisher} · compatible {compatible} · hash {hashMatches} · Authenticode {trust.Trusted} · permissions {(manifest.Permissions.Length==0?"none":string.Join(", ",manifest.Permissions))}",manifestPath,hashMatches&&compatible&&trust.Trusted&&permissionsValid?"Verified":"Unavailable",hashMatches&&compatible&&trust.Trusted&&permissionsValid?"Available":"Unavailable"));
                facts.Add(new(manifest.Id+" activity","Never executed by HyperBoostX; manifest review only",assemblyPath,"Direct","Available"));
                if(status=="Rejected")findings.Add(new($"Plugin rejected: {manifest.Id}",$"compatible={compatible}, hash={hashMatches}, Authenticode={trust.Detail}, permissions={permissionsValid}","Do not load this plugin. Obtain a compatible signed package whose manifest hash and allowlisted permissions validate.","Fail-closed manifest inspection"));
            }
            catch(Exception exception) when(exception is IOException or UnauthorizedAccessException or JsonException or HbxException or CryptographicException)
            {facts.Add(new(Path.GetFileName(directory),$"Rejected: {ReportExport.Redact(exception.Message)}",manifestPath,"Unavailable","Unavailable"));}
        }
        if(!directories.Any())facts.Add(new("Plugin inventory","No plugin packages found",root,"Direct","Available"));
        facts.Insert(0,new("Plugin execution policy","Disabled. This build reviews manifests, compatibility, permissions, hashes and Authenticode trust but never loads plugin code.","Fail-closed plugin policy","Guidance","Available"));
        return new DiagnosticReport("Plugin Manager",DateTimeOffset.UtcNow,facts,findings);
    },token);
    private static void Validate(PluginManifest manifest)
    {
        if(manifest.SchemaVersion!=1)throw new HbxException("Unsupported plugin manifest schema.");
        foreach(var (value,name,max) in new[]{(manifest.Id,"id",100),(manifest.Version,"version",40),(manifest.MinimumAppVersion,"minimum version",40),(manifest.Publisher,"publisher",160),(manifest.EntryAssembly,"entry assembly",160),(manifest.Sha256,"SHA-256",64)})
            if(string.IsNullOrWhiteSpace(value)||value.Length>max||value.Any(char.IsControl))throw new HbxException($"Invalid plugin {name}.");
        if(!Version.TryParse(manifest.Version,out _)||!Version.TryParse(manifest.MinimumAppVersion,out _))throw new HbxException("Plugin versions are invalid.");
        if(manifest.Sha256.Length!=64||!manifest.Sha256.All(Uri.IsHexDigit))throw new HbxException("Plugin SHA-256 is invalid.");
        if(manifest.Permissions.Length>16||manifest.Permissions.Any(permission=>!AllowedPermissions.Contains(permission)))throw new HbxException("Plugin requests a permission outside the allowlist.");
    }
    private static string SafeAssemblyPath(string directory,string relative)
    {
        if(Path.IsPathFullyQualified(relative)||Path.GetExtension(relative).Equals(".dll",StringComparison.OrdinalIgnoreCase)==false)throw new HbxException("Plugin entry assembly must be a relative DLL path.");
        var root=Path.GetFullPath(directory)+Path.DirectorySeparatorChar;var full=Path.GetFullPath(Path.Combine(directory,relative));if(!full.StartsWith(root,StringComparison.OrdinalIgnoreCase)||!File.Exists(full))throw new HbxException("Plugin entry assembly is missing or outside its package.");
        if((File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)throw new HbxException("Plugin entry assembly cannot be a reparse point.");if(new FileInfo(full).Length>256L*1024*1024)throw new HbxException("Plugin assembly exceeds 256 MiB.");return full;
    }

    internal static (PluginManifest Manifest, string AssemblyPath, string ActualSha256) ValidatePackageStrict(string packageDir, Version appVersion)
    {
        var manifestPath = Path.Combine(packageDir, "plugin.json");
        if (!File.Exists(manifestPath)) throw new HbxException("HBX-PLUGIN-MANIFEST: plugin.json is missing.");
        var manifestInfo = new FileInfo(manifestPath);
        if (manifestInfo.Length > 64 * 1024) throw new HbxException("HBX-PLUGIN-MANIFEST: Manifest exceeds 64 KiB.");
        var manifest = JsonSerializer.Deserialize<PluginManifest>(File.ReadAllText(manifestPath), StrictJson)
            ?? throw new HbxException("HBX-PLUGIN-MANIFEST: Manifest is empty.");
        Validate(manifest);
        var assemblyPath = SafeAssemblyPath(packageDir, manifest.EntryAssembly);
        var actualHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assemblyPath)));
        if (!string.Equals(actualHash, manifest.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-PLUGIN-HASH: Entry assembly SHA-256 does not match plugin.json.");
        if (!Version.TryParse(manifest.MinimumAppVersion, out var minVer) || appVersion < minVer)
            throw new HbxException($"HBX-PLUGIN-VERSION: Plugin requires HyperBoostX {manifest.MinimumAppVersion} or newer.");
        if (!manifest.Permissions.All(AllowedPermissions.Contains))
            throw new HbxException("HBX-PLUGIN-PERM: Plugin requests permissions outside the allowlist.");
        var trust = ReleasePackageInspection.VerifyAuthenticode(assemblyPath);
        if (!trust.Trusted)
            throw new HbxException($"HBX-PLUGIN-UNSIGNED: Refused unsigned or untrusted plugin assembly ({trust.Detail}).");
        return (manifest, assemblyPath, actualHash);
    }
}

public sealed record PluginLifecycleRecord(
    string PluginId,
    string Version,
    string Action,
    string BackupPath,
    string Sha256,
    bool Disabled,
    DateTimeOffset RecordedUtc);

/// <summary>
/// Fail-closed signed plugin lifecycle manager (install/update/disable/remove/rollback).
/// Strictly never invokes Assembly.Load and refuses unsigned/untrusted DLLs outright.
/// </summary>
public static class PluginLifecycleManager
{
    public const string LifecycleStoreKey = "plugin-lifecycle";
    public const string DisabledStoreKey = "plugin-disabled";

    public static PluginLifecycleRecord InstallOrUpdateSignedPlugin(
        string candidatePackageDir,
        string pluginsRoot,
        string backupRoot,
        DocumentStore documents,
        Version appVersion)
    {
        var (manifest, _, sha) = PluginManifestInspection.ValidatePackageStrict(candidatePackageDir, appVersion);
        Directory.CreateDirectory(pluginsRoot);
        Directory.CreateDirectory(backupRoot);

        var destDir = SafePaths.Under(pluginsRoot, SanitizePluginId(manifest.Id));
        var backupPath = "";
        var action = "Installed";
        if (Directory.Exists(destDir))
        {
            action = "Updated";
            backupPath = SafePaths.Under(backupRoot, $"{SanitizePluginId(manifest.Id)}-{DateTime.UtcNow:yyyyMMddHHmmssfff}");
            Directory.Move(destDir, backupPath);
        }
        CopyDirectory(candidatePackageDir, destDir);

        var rec = new PluginLifecycleRecord(manifest.Id, manifest.Version, action, backupPath, sha, false, DateTimeOffset.UtcNow);
        documents.Update(LifecycleStoreKey, new List<PluginLifecycleRecord>(), list => [rec, .. list.Take(49)]);
        return rec;
    }

    public static PluginLifecycleRecord SetPluginDisabled(string pluginId, bool disabled, DocumentStore documents)
    {
        var id = SanitizePluginId(pluginId);
        documents.Update(DisabledStoreKey, new List<string>(), list =>
        {
            var next = list.Where(x => !string.Equals(x, id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (disabled) next.Add(id);
            return next;
        });
        var rec = new PluginLifecycleRecord(id, "", disabled ? "Disabled" : "Enabled", "", "", disabled, DateTimeOffset.UtcNow);
        documents.Update(LifecycleStoreKey, new List<PluginLifecycleRecord>(), list => [rec, .. list.Take(49)]);
        return rec;
    }

    public static bool IsDisabled(string pluginId, DocumentStore documents)
    {
        var id = SanitizePluginId(pluginId);
        return documents.Read(DisabledStoreKey, new List<string>()).Contains(id, StringComparer.OrdinalIgnoreCase);
    }

    public static PluginLifecycleRecord RemovePlugin(string pluginId, string pluginsRoot, string backupRoot, DocumentStore documents)
    {
        var id = SanitizePluginId(pluginId);
        var srcDir = SafePaths.Under(pluginsRoot, id);
        if (!Directory.Exists(srcDir))
            throw new HbxException($"HBX-PLUGIN-MISSING: Plugin '{id}' is not installed.");
        Directory.CreateDirectory(backupRoot);
        var backupPath = SafePaths.Under(backupRoot, $"{id}-removed-{DateTime.UtcNow:yyyyMMddHHmmssfff}");
        Directory.Move(srcDir, backupPath);
        var rec = new PluginLifecycleRecord(id, "", "Removed", backupPath, "", true, DateTimeOffset.UtcNow);
        documents.Update(LifecycleStoreKey, new List<PluginLifecycleRecord>(), list => [rec, .. list.Take(49)]);
        return rec;
    }

    public static string RollbackLastChange(string pluginsRoot, DocumentStore documents)
    {
        var history = documents.Read(LifecycleStoreKey, new List<PluginLifecycleRecord>());
        if (history.Count == 0)
            throw new HbxException("HBX-PLUGIN-ROLLBACK: No plugin lifecycle change available to roll back.");
        var last = history[0];
        var destDir = SafePaths.Under(pluginsRoot, SanitizePluginId(last.PluginId));
        string result;
        if (last.Action is "Removed" or "Updated" && !string.IsNullOrWhiteSpace(last.BackupPath) && Directory.Exists(last.BackupPath))
        {
            if (Directory.Exists(destDir)) Directory.Delete(destDir, true);
            Directory.Move(last.BackupPath, destDir);
            result = $"Restored plugin '{last.PluginId}' from backup.";
        }
        else if (last.Action == "Installed" && Directory.Exists(destDir))
        {
            Directory.Delete(destDir, true);
            result = $"Removed newly installed plugin '{last.PluginId}'.";
        }
        else if (last.Action is "Disabled" or "Enabled")
        {
            var revertTo = last.Action == "Enabled";
            documents.Update(DisabledStoreKey, new List<string>(), list =>
            {
                var next = list.Where(x => !string.Equals(x, last.PluginId, StringComparison.OrdinalIgnoreCase)).ToList();
                if (revertTo) next.Add(last.PluginId);
                return next;
            });
            result = $"Reverted plugin '{last.PluginId}' disabled={revertTo}.";
        }
        else
        {
            throw new HbxException("HBX-PLUGIN-ROLLBACK: Backup path for last plugin action is no longer available.");
        }
        documents.Update(LifecycleStoreKey, new List<PluginLifecycleRecord>(), list => list.Skip(1).ToList());
        return result;
    }

    private static string SanitizePluginId(string id)
    {
        var trimmed = (id ?? "").Trim();
        if (trimmed.Length is < 1 or > 80 || trimmed.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
            throw new HbxException("HBX-PLUGIN-ID: Invalid plugin identifier.");
        if (trimmed.Contains("..", StringComparison.Ordinal))
            throw new HbxException("HBX-PLUGIN-ID: Traversal rejected.");
        return trimmed;
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.TopDirectoryOnly))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }
    }
}
