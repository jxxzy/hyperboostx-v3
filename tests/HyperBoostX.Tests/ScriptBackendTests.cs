using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Input;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

// Real Windows PowerShell processes need an isolated test window to avoid
// competing with the rest of the suite for CPU and process startup resources.
[Collection("PowerShell integration")]
public sealed class ScriptBackendTests
{
    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "HyperBoostX-script-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void CleanupDir(string dir)
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static SecureScriptRunner CreateRepoRunner(
        string evidenceDir,
        ScriptTrustPolicy? policy = null,
        bool? elevationOverride = null) =>
        new(
            scriptsRoot: Path.Combine(RepoRoot, "scripts", "backend"),
            manifestPath: Path.Combine(RepoRoot, "docs", "registry", "script-backend-manifest.json"),
            defaultEvidenceRoot: evidenceDir,
            policy: policy ?? ScriptTrustPolicy.ForIsolatedTests(requireSigned: false, requireHash: true, enforceProtected: false),
            elevationOverrideForTests: elevationOverride);

    private static (string ScriptsRoot, string ManifestPath) CloneScriptsForIsolatedMutation(string root)
    {
        var srcBackend = Path.Combine(RepoRoot, "scripts", "backend");
        var dstBackend = Path.Combine(root, "scripts", "backend");
        Directory.CreateDirectory(dstBackend);
        foreach (var file in Directory.GetFiles(srcBackend, "*.ps1"))
            File.Copy(file, Path.Combine(dstBackend, Path.GetFileName(file)), true);

        var srcManifest = Path.Combine(RepoRoot, "docs", "registry", "script-backend-manifest.json");
        var dstManifest = Path.Combine(root, "script-backend-manifest.json");
        File.Copy(srcManifest, dstManifest, true);
        return (dstBackend, dstManifest);
    }

    [Fact] // Manifest & catalog completeness
    public void ScriptAllowlistAndManifestVerifyAll61ScriptsAndHelperWithSha256()
    {
        Assert.Equal(61, ScriptAllowlistCatalog.All.Count);
        Assert.Equal(61, ScriptAllowlistCatalog.All.Select(s => s.ActionId).Distinct(StringComparer.Ordinal).Count());
        var runner = CreateRepoRunner(Path.GetTempPath());
        var valid = runner.ValidateManifestIntegrity(out var issues);
        Assert.True(valid, "Manifest integrity issues: " + string.Join("; ", issues));
        Assert.Empty(issues);
    }

    [Fact] // 1. Valid input (read-only script backend calls & JSON output + evidence)
    public async Task ValidReadOnlyScriptsReturnJsonSuccessAndWriteTransactionEvidence()
    {
        var dir = TempDir();
        try
        {
            var runner = CreateRepoRunner(dir);

            var hashRes = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.trust.verify_hash",
                Path.Combine(RepoRoot, "scripts", "backend", "_common.ps1"),
                UserConsented: false), CancellationToken.None);
            Assert.True(hashRes.Success, $"{hashRes.Message} | STDERR={hashRes.StderrDiagnostic}");
            Assert.Equal(ScriptExitCode.Success, hashRes.ExitCode);
            Assert.True(hashRes.Verified);
            Assert.Equal(64, hashRes.After.Length);
            Assert.True(File.Exists(hashRes.EvidencePath));

            var aclRes = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.trust.verify_acl",
                Path.Combine(RepoRoot, "scripts", "backend"),
                UserConsented: false), CancellationToken.None);
            Assert.True(aclRes.Success, $"{aclRes.Message} | STDERR={aclRes.StderrDiagnostic}");
            Assert.True(aclRes.Verified);

            var svcListRes = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.service.list",
                "",
                new Dictionary<string, string> { ["FilterState"] = "Running", ["Query"] = "Win" }), CancellationToken.None);
            Assert.True(svcListRes.Success, $"{svcListRes.Message} | STDERR={svcListRes.StderrDiagnostic}");
            Assert.Equal(ScriptExitCode.Success, svcListRes.ExitCode);
        }
        finally { CleanupDir(dir); }
    }

    [Fact] // 2. Invalid input & unlisted parameter rejection (ExitCode 10)
    public async Task InvalidInputAndUnlistedParametersAreRejectedWithExitCode10()
    {
        var dir = TempDir();
        try
        {
            var runner = CreateRepoRunner(dir);
            var unlistedParam = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.service.list",
                "",
                new Dictionary<string, string> { ["ArbitraryCommand"] = "whoami" }), CancellationToken.None);
            Assert.False(unlistedParam.Success);
            Assert.Equal(ScriptExitCode.InvalidInput, unlistedParam.ExitCode);

            var nulTarget = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.service.list",
                "bad\0target"), CancellationToken.None);
            Assert.False(nulTarget.Success);
            Assert.Equal(ScriptExitCode.InvalidInput, nulTarget.ExitCode);

            var badPort = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.network.tcp_probe",
                "localhost",
                new Dictionary<string, string> { ["TargetHost"] = "localhost", ["Port"] = "99999" }), CancellationToken.None);
            Assert.False(badPort.Success);
            Assert.Equal(ScriptExitCode.InvalidInput, badPort.ExitCode);
        }
        finally { CleanupDir(dir); }
    }

    [Fact] // 3. Protected target enforcement (ExitCode 70)
    public async Task ProtectedTargetsAreBlockedWithExitCode70AcrossDomains()
    {
        var dir = TempDir();
        try
        {
            var runner = CreateRepoRunner(dir, elevationOverride: true);

            var defSvc = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.service.stop", "WinDefend", UserConsented: true), CancellationToken.None);
            Assert.False(defSvc.Success);
            Assert.Equal(ScriptExitCode.ProtectedTarget, defSvc.ExitCode);

            var defTask = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.task.disable", @"\Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan", UserConsented: true), CancellationToken.None);
            Assert.False(defTask.Success);
            Assert.Equal(ScriptExitCode.ProtectedTarget, defTask.ExitCode);

            var storeApp = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.debloat.uninstall_allowlisted", "Microsoft.WindowsStore", UserConsented: true), CancellationToken.None);
            Assert.False(storeApp.Success);
            Assert.Equal(ScriptExitCode.ProtectedTarget, storeApp.ExitCode);

            var exeQuarantine = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.storage.quarantine",
                "",
                new Dictionary<string, string>
                {
                    ["FilePath"] = Path.Combine(Environment.SystemDirectory, "notepad.exe"),
                    ["QuarantineRoot"] = Path.Combine(dir, "q")
                },
                UserConsented: true), CancellationToken.None);
            Assert.False(exeQuarantine.Success);
            Assert.Equal(ScriptExitCode.ProtectedTarget, exeQuarantine.ExitCode);
        }
        finally { CleanupDir(dir); }
    }

    [Fact] // 4. Non-elevated check (ExitCode 30)
    public async Task ElevatedScriptsRejectNonElevatedExecutionWithExitCode30()
    {
        var dir = TempDir();
        try
        {
            var runner = CreateRepoRunner(dir, elevationOverride: false);
            var res = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.service.restart", "Spooler", UserConsented: true), CancellationToken.None);
            Assert.False(res.Success);
            Assert.Equal(ScriptExitCode.PermissionRequired, res.ExitCode);
        }
        finally { CleanupDir(dir); }
    }

    [Fact] // 5. Timeout enforcement & process cleanup (ExitCode 40)
    public async Task SlowScriptExceedingTimeoutReturnsExitCode40()
    {
        var dir = TempDir();
        try
        {
            var (scriptsRoot, manifestPath) = CloneScriptsForIsolatedMutation(dir);
            var targetScript = Path.Combine(scriptsRoot, "service.list.ps1");
            File.WriteAllText(targetScript, "param([string]$InputJsonFile)\nStart-Sleep -Seconds 15\n");

            var runner = new SecureScriptRunner(
                scriptsRoot, manifestPath, dir,
                ScriptTrustPolicy.ForIsolatedTests(requireSigned: false, requireHash: false, enforceProtected: false));

            var res = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.service.list", "", TimeoutSeconds: 1), CancellationToken.None);
            Assert.False(res.Success);
            Assert.Equal(ScriptExitCode.Timeout, res.ExitCode);
        }
        finally { CleanupDir(dir); }
    }

    [Fact] // 6. Script SHA-256 mismatch detection (ExitCode 80)
    public async Task TamperedScriptHashIsRejectedBeforeExecutionWithExitCode80()
    {
        var dir = TempDir();
        try
        {
            var (scriptsRoot, manifestPath) = CloneScriptsForIsolatedMutation(dir);
            var victim = Path.Combine(scriptsRoot, "trust.verify-acl.ps1");
            File.AppendAllText(victim, "\n# tampered byte\n");

            var runner = new SecureScriptRunner(
                scriptsRoot, manifestPath, dir,
                ScriptTrustPolicy.ForIsolatedTests(requireSigned: false, requireHash: true, enforceProtected: false));

            var res = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.trust.verify_acl", dir), CancellationToken.None);
            Assert.False(res.Success);
            Assert.Equal(ScriptExitCode.ScriptIntegrityFailed, res.ExitCode);
            Assert.Contains("SHA-256", res.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally { CleanupDir(dir); }
    }

    [Fact] // 7. Production RequireSignedScripts blocks unsigned script (ExitCode 80)
    public async Task ProductionSignaturePolicyRejectsUnsignedScriptWithExitCode80()
    {
        var dir = TempDir();
        try
        {
            var runner = CreateRepoRunner(
                dir,
                policy: ScriptTrustPolicy.ForIsolatedTests(requireSigned: true, requireHash: true, enforceProtected: false));

            var res = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.trust.verify_acl", Path.Combine(RepoRoot, "scripts", "backend")), CancellationToken.None);
            Assert.False(res.Success);
            Assert.Equal(ScriptExitCode.ScriptIntegrityFailed, res.ExitCode);
        }
        finally { CleanupDir(dir); }
    }

    [Fact] // 8 & 9. Process crash / invalid JSON stdout & verification failure (ExitCode 50)
    public async Task InvalidJsonStdoutAndProcessFailureReturnExitCode50()
    {
        var dir = TempDir();
        try
        {
            var (scriptsRoot, manifestPath) = CloneScriptsForIsolatedMutation(dir);
            File.WriteAllText(Path.Combine(scriptsRoot, "service.list.ps1"),
                "param([string]$InputJsonFile)\nWrite-Output 'not-valid-json'\nexit 0\n");
            File.WriteAllText(Path.Combine(scriptsRoot, "task.list.ps1"),
                "param([string]$InputJsonFile)\nWrite-Error 'synthetic crash'\nexit 50\n");

            var runner = new SecureScriptRunner(
                scriptsRoot, manifestPath, dir,
                ScriptTrustPolicy.ForIsolatedTests(requireSigned: false, requireHash: false, enforceProtected: false));

            var badJson = await runner.ExecuteAsync(new ScriptExecutionRequest("script.service.list", ""), CancellationToken.None);
            Assert.False(badJson.Success);
            Assert.Equal(ScriptExitCode.VerificationFailed, badJson.ExitCode);

            var crashed = await runner.ExecuteAsync(new ScriptExecutionRequest("script.task.list", ""), CancellationToken.None);
            Assert.False(crashed.Success);
            Assert.Equal(ScriptExitCode.VerificationFailed, crashed.ExitCode);
        }
        finally { CleanupDir(dir); }
    }

    [Fact] // 10 & 11. Real quarantine & SHA-256 rollback roundtrip + verification failure on tamper
    public async Task StorageQuarantineAndRestorePerformVerifiedRollbackAndAbortOnHashDrift()
    {
        var dir = TempDir();
        try
        {
            var workDir = Path.Combine(dir, "workspace");
            var qDir = Path.Combine(dir, "quarantine");
            Directory.CreateDirectory(workDir);
            var sampleFile = Path.Combine(workDir, "fixture-data.txt");
            var originalText = "HyperBoostX-ScriptBackend-Quarantine-Roundtrip-2026";
            File.WriteAllText(sampleFile, originalText);
            var origSha = SecureScriptRunner.ComputeSha256(sampleFile);

            var runner = CreateRepoRunner(dir);

            var qRes = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.storage.quarantine",
                sampleFile,
                new Dictionary<string, string> { ["FilePath"] = sampleFile, ["QuarantineRoot"] = qDir },
                UserConsented: true), CancellationToken.None);
            Assert.True(qRes.Success, $"{qRes.Message} | STDERR={qRes.StderrDiagnostic}");
            Assert.True(qRes.Verified);
            Assert.True(qRes.RollbackAvailable);
            Assert.False(File.Exists(sampleFile));
            var quarantinedFile = Directory.GetFiles(qDir).Single();
            Assert.True(File.Exists(quarantinedFile));

            var restoreRes = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.storage.restore_quarantine",
                sampleFile,
                new Dictionary<string, string>
                {
                    ["QuarantinedPath"] = quarantinedFile,
                    ["OriginalPath"] = sampleFile,
                    ["ExpectedSha256"] = origSha
                },
                UserConsented: true), CancellationToken.None);
            Assert.True(restoreRes.Success, restoreRes.Message);
            Assert.True(restoreRes.Verified);
            Assert.True(File.Exists(sampleFile));
            Assert.Equal(origSha, SecureScriptRunner.ComputeSha256(sampleFile));

            // Now test RollbackFailed (60) if expected SHA disagrees with quarantined payload
            File.WriteAllText(sampleFile, originalText);
            var qRes2 = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.storage.quarantine",
                sampleFile,
                new Dictionary<string, string> { ["FilePath"] = sampleFile, ["QuarantineRoot"] = qDir },
                UserConsented: true), CancellationToken.None);
            Assert.True(qRes2.Success);

            var quarantinedFile2 = Directory.GetFiles(qDir).Single();
            var badRestore = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.storage.restore_quarantine",
                sampleFile,
                new Dictionary<string, string>
                {
                    ["QuarantinedPath"] = quarantinedFile2,
                    ["OriginalPath"] = sampleFile,
                    ["ExpectedSha256"] = new string('0', 64)
                },
                UserConsented: true), CancellationToken.None);
            Assert.False(badRestore.Success);
            Assert.Equal(ScriptExitCode.RollbackFailed, badRestore.ExitCode);
        }
        finally { CleanupDir(dir); }
    }

    [Fact] // 12, 13, 14, 15. Duplicate TxnId, user-writable elevated location, unauthorized ActionId, unconsented mutation
    public async Task DuplicateTransactionUnsafeLocationUnauthorizedActionAndMissingConsentAreBlocked()
    {
        var dir = TempDir();
        try
        {
            var runner = CreateRepoRunner(dir);

            // Unauthorized arbitrary ActionId (ExitCode 90)
            var unauth = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "shell.arbitrary.cmd", "whoami"), CancellationToken.None);
            Assert.False(unauth.Success);
            Assert.Equal(ScriptExitCode.UnauthorizedAction, unauth.ExitCode);

            // Unconsented mutating script (ExitCode 90)
            var noConsent = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.storage.quarantine", "foo.txt", UserConsented: false), CancellationToken.None);
            Assert.False(noConsent.Success);
            Assert.Equal(ScriptExitCode.UnauthorizedAction, noConsent.ExitCode);

            // Duplicate / replay TransactionId (ExitCode 10)
            var first = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.trust.verify_hash",
                Path.Combine(RepoRoot, "scripts", "backend", "_common.ps1"),
                TransactionId: "txn-fixed-replay-01"), CancellationToken.None);
            Assert.True(first.Success);

            var replay = await runner.ExecuteAsync(new ScriptExecutionRequest(
                "script.trust.verify_hash",
                Path.Combine(RepoRoot, "scripts", "backend", "_common.ps1"),
                TransactionId: "txn-fixed-replay-01"), CancellationToken.None);
            Assert.False(replay.Success);
            Assert.Equal(ScriptExitCode.InvalidInput, replay.ExitCode);

            // User-writable (%TEMP% / %LOCALAPPDATA%) location check for elevated scripts (ExitCode 80)
            var (scriptsRoot, manifestPath) = CloneScriptsForIsolatedMutation(dir);
            var strictRunner = new SecureScriptRunner(
                scriptsRoot, manifestPath, dir,
                ScriptTrustPolicy.ForIsolatedTests(requireSigned: false, requireHash: true, enforceProtected: true),
                elevationOverrideForTests: true);

            var unsafeLoc = await strictRunner.ExecuteAsync(new ScriptExecutionRequest(
                "script.service.restart", "Spooler", UserConsented: true), CancellationToken.None);
            Assert.False(unsafeLoc.Success);
            Assert.Equal(ScriptExitCode.ScriptIntegrityFailed, unsafeLoc.ExitCode);
            Assert.Contains("user-writable", unsafeLoc.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public async Task HardenedScriptRunnerRejectsTamperedHelperDeletedScriptDirectoryJunctionAclAndWrongPublisher()
    {
        var dir = TempDir();
        try
        {
            // 1. Tampered _common.ps1 rejected (HBX-SCRIPT-0086)
            var (tamperedRoot, tamperedManifest) = CloneScriptsForIsolatedMutation(Path.Combine(dir, "tampered"));
            File.AppendAllText(Path.Combine(tamperedRoot, "_common.ps1"), "\n# tampered\n");
            var tamperedRunner = new SecureScriptRunner(tamperedRoot, tamperedManifest, dir,
                ScriptTrustPolicy.ForIsolatedTests(requireSigned: false, requireHash: true, enforceProtected: false));
            var badHelper = await tamperedRunner.ExecuteAsync(new ScriptExecutionRequest("script.service.list", ""), CancellationToken.None);
            Assert.False(badHelper.Success);
            Assert.Equal(ScriptExitCode.ScriptIntegrityFailed, badHelper.ExitCode);
            Assert.Contains("HBX-SCRIPT-0086", badHelper.Message);

            // 2. Deleted / moved script rejected (HBX-SCRIPT-0081)
            var (deletedRoot, deletedManifest) = CloneScriptsForIsolatedMutation(Path.Combine(dir, "deleted"));
            File.Delete(Path.Combine(deletedRoot, "service.list.ps1"));
            var deletedRunner = new SecureScriptRunner(deletedRoot, deletedManifest, dir,
                ScriptTrustPolicy.ForIsolatedTests(requireSigned: false, requireHash: true, enforceProtected: false));
            var missingRes = await deletedRunner.ExecuteAsync(new ScriptExecutionRequest("script.service.list", ""), CancellationToken.None);
            Assert.False(missingRes.Success);
            Assert.Equal(ScriptExitCode.ScriptIntegrityFailed, missingRes.ExitCode);
            Assert.Contains("HBX-SCRIPT-0081", missingRes.Message);

            // 3. Directory junction/reparse point in hierarchy rejected
            var realTarget = Path.Combine(dir, "real-sub");
            Directory.CreateDirectory(realTarget);
            var junctionParent = Path.Combine(dir, "junc-root");
            Directory.CreateDirectory(junctionParent);
            var junctionPath = Path.Combine(junctionParent, "linked");
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junctionPath}\" \"{realTarget}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var p = System.Diagnostics.Process.Start(psi)!)
            {
                p.WaitForExit(5000);
                if (p.ExitCode == 0 && Directory.Exists(junctionPath))
                {
                    try
                    {
                        var probeChild = Path.Combine(junctionPath, "test.ps1");
                        File.WriteAllText(probeChild, "# stub");
                        Assert.True(SecureScriptRunner.HasReparsePointInHierarchy(junctionParent, probeChild));
                    }
                    finally
                    {
                        Directory.Delete(junctionPath, false);
                    }
                }
            }

            // 4. Non-admin-writable ACL detected on temp directory; Program Files remains trusted
            Assert.True(SecureScriptRunner.HasNonAdminWriteAcl(dir));
            Assert.False(SecureScriptRunner.HasNonAdminWriteAcl(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));

            // 5. RequireSignedScripts + ExpectedPublisher rejects unsigned scripts (HBX-SCRIPT-0089)
            var pubRunner = CreateRepoRunner(dir,
                ScriptTrustPolicy.ForIsolatedTests(requireSigned: true, requireHash: true, enforceProtected: false, expectedPublisher: "CN=HyperBoostX Release Signer"));
            var unsignedRes = await pubRunner.ExecuteAsync(new ScriptExecutionRequest("script.service.list", ""), CancellationToken.None);
            Assert.False(unsignedRes.Success);
            Assert.Equal(ScriptExitCode.ScriptIntegrityFailed, unsignedRes.ExitCode);
            Assert.Contains("HBX-SCRIPT-0089", unsignedRes.Message);
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void All61ScriptsHaveCompleteUiCommandButtonTestAndRollbackMappings()
    {
        var scriptsDir = Path.Combine(RepoRoot, "scripts", "backend");
        var ps1Files = Directory.GetFiles(scriptsDir, "*.ps1")
            .Select(Path.GetFileName)
            .Where(name => !string.Equals(name, ScriptAllowlistCatalog.HelperRelativePath, StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Assert.Equal(61, ps1Files.Length);

        var catalog = ScriptFeatureCatalog.All;
        Assert.Equal(61, catalog.Count);
        Assert.Equal(61, catalog.Select(b => b.ActionId).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(ps1Files, catalog.Select(b => b.RelativePath).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray());

        var vmProps = typeof(ShellViewModel)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => typeof(ICommand).IsAssignableFrom(p.PropertyType))
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);

        var appDir = Path.Combine(RepoRoot, "src", "HyperBoostX.App");
        var xamlIds = Directory.GetFiles(appDir, "*.xaml", SearchOption.TopDirectoryOnly)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "AutomationProperties\\.AutomationId=\"([^\"]+)\"")
                .Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

        var routeNames = FeatureRouteCatalog.All.Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        var realTests = typeof(ScriptBackendTests).Assembly.GetTypes()
            .Where(t => t.IsClass && t.Namespace == "HyperBoostX.Tests")
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                .Where(m => m.GetCustomAttributes(typeof(FactAttribute), inherit: true).Length > 0)
                .Select(m => $"{t.Name}.{m.Name}"))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var b in catalog)
        {
            Assert.Contains(b.RouteName, routeNames);
            Assert.True(vmProps.Contains(b.CommandName), $"Script '{b.ActionId}' references missing ICommand '{b.CommandName}' on ShellViewModel.");
            Assert.True(xamlIds.Contains(b.UiButtonId), $"Script '{b.ActionId}' references missing XAML AutomationId '{b.UiButtonId}'.");
            Assert.True(realTests.Contains(b.TestId), $"Script '{b.ActionId}' references missing [Fact] '{b.TestId}'.");
            if (b.SupportsRollback && b.RollbackActionId is not null)
                Assert.NotNull(ScriptAllowlistCatalog.FindByActionId(b.RollbackActionId));
        }

        var matrixPath = Path.Combine(RepoRoot, "docs", "registry", "script-feature-matrix.json");
        var expected = ScriptFeatureCatalog.ExportJson().Replace("\r\n", "\n");
        if (string.Equals(Environment.GetEnvironmentVariable("HBX_SYNC_CONTRACTS"), "1", StringComparison.Ordinal))
            File.WriteAllText(matrixPath, expected, new System.Text.UTF8Encoding(false));
        Assert.True(File.Exists(matrixPath), $"Expected canonical script feature matrix at {matrixPath}");
        Assert.Equal(expected, File.ReadAllText(matrixPath).Replace("\r\n", "\n"));
    }
}

[CollectionDefinition("PowerShell integration", DisableParallelization = true)]
public sealed class PowerShellIntegrationCollection;
