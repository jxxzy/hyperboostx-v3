using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class SecurityHardeningTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "hbx-sec-tests-" + Guid.NewGuid().ToString("N")[..8]);

    public SecurityHardeningTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
    }

    [Fact]
    public async Task ElevatedWorkerClientRefusesRogueUnsignedOrUserWritableWorkerBeforeRunas()
    {
        // Place a fake/rogue HyperBoostX.Worker.exe inside a user-writable temp directory
        var rogueWorker = Path.Combine(_tempDir, "HyperBoostX.Worker.exe");
        File.WriteAllText(rogueWorker, "rogue unsigned payload");

        var validation = PrivilegedWorkerClient.ValidateWorkerBinary(rogueWorker, WorkerTrustPolicy.ForElevation());
        Assert.False(validation.Trusted);
        Assert.False(validation.ProtectedLocation);
        Assert.Contains(validation.Code, new[] { "HBX-WORKER-UNSAFE-LOCATION", "HBX-WORKER-VERSION-MISMATCH", "HBX-WORKER-UNTRUSTED-SIGNATURE" });

        // StartAsync with requestElevation=true MUST throw before invoking runas
        var ex = await Assert.ThrowsAsync<HbxException>(() =>
            PrivilegedWorkerClient.StartAsync(rogueWorker, requestElevation: true, CancellationToken.None));
        Assert.StartsWith("HBX-WORKER-", ex.Message, StringComparison.Ordinal);

        // Hash mismatch MUST also fail closed even under relaxed same-elevation policy
        var wrongHash = new string('0', 64);
        var hashFail = PrivilegedWorkerClient.ValidateWorkerBinary(rogueWorker, WorkerTrustPolicy.SameElevation(expectedSha256: wrongHash));
        Assert.False(hashFail.Trusted);
        Assert.Equal("HBX-WORKER-HASH-MISMATCH", hashFail.Code);
    }

    [Fact]
    public async Task PrivilegedWorkerEngineAndDispatcherEnforceLeastPrivilegeAndRejectNonElevatedAndTamperedRequests()
    {
        var rt = new Runtime(_tempDir);
        var elevatedEngine = rt.CreateElevatedOnlyEngine();

        // Elevated engine MUST ONLY contain actions with RequiresElevation == true
        Assert.NotEmpty(elevatedEngine.Actions);
        Assert.All(elevatedEngine.Actions, a => Assert.True(a.RequiresElevation, $"Non-elevated action '{a.Id}' leaked into elevated worker engine."));
        Assert.DoesNotContain(elevatedEngine.Actions, a => a.Id == "windows.visual.transparency.disable");
        Assert.Contains(elevatedEngine.Actions, a => a.Id == "network.dns.set_profile");
        Assert.Contains(elevatedEngine.Actions, a => a.Id == "windows.service.start");
        Assert.Contains(elevatedEngine.Actions, a => a.Id == "windows.task.enable");

        // Defense-in-depth: even if given full 37-action engine, enforceElevationOnly=true MUST reject HKCU non-elevated action
        var dispatcher = new PrivilegedActionDispatcher(rt.Engine, rt.Journal, enforceElevationOnly: true);
        var nonElevReq = MakeEnvelope("action.preview", JsonSerializer.Serialize(new WorkerPreviewRequest("windows.visual.transparency.disable", "")));
        var nonElevRes = await dispatcher.DispatchAsync(nonElevReq, CancellationToken.None);
        Assert.False(nonElevRes.Success);
        Assert.Equal("HBX-IPC-LEAST-PRIVILEGE", nonElevRes.Code);

        // Unknown ActionId rejected
        var unknownReq = MakeEnvelope("action.preview", JsonSerializer.Serialize(new WorkerPreviewRequest("shell.exec.arbitrary", "cmd.exe")));
        var unknownRes = await dispatcher.DispatchAsync(unknownReq, CancellationToken.None);
        Assert.False(unknownRes.Success);
        Assert.Equal("HBX-IPC-DENIED", unknownRes.Code);

        // Path traversal in target rejected
        var traversalReq = MakeEnvelope("action.preview", JsonSerializer.Serialize(new WorkerPreviewRequest("windows.service.start", @"..\..\evil")));
        var traversalRes = await dispatcher.DispatchAsync(traversalReq, CancellationToken.None);
        Assert.False(traversalRes.Success);
        Assert.Equal("HBX-IPC-TARGET-INVALID", traversalRes.Code);

        // Replay nonce & mismatched session/SID rejected by PrivilegedRequestValidator
        var key = RandomNumberGenerator.GetBytes(32);
        var validator = new PrivilegedRequestValidator(key, new Dictionary<string, Func<string, string, bool>>(PrivilegedActionDispatcher.PayloadValidators));
        var validEnv = MakeEnvelope("action.preview", JsonSerializer.Serialize(new WorkerPreviewRequest("network.dns.set_profile", "1|cloudflare")), sessionId: 1, userSid: "S-1-5-21-1000");
        validEnv = validEnv with { AuthenticationTag = PrivilegedRequestValidator.Sign(validEnv, key) };

        var now = DateTimeOffset.UtcNow;
        Assert.True(validator.Validate(validEnv, expectedUserSid: "S-1-5-21-1000", expectedSessionId: 1, now: now).Accepted);
        // Exact replay must fail
        var replay = validator.Validate(validEnv, expectedUserSid: "S-1-5-21-1000", expectedSessionId: 1, now: now);
        Assert.False(replay.Accepted);
        // Wrong session must fail
        var freshEnv = MakeEnvelope("action.preview", JsonSerializer.Serialize(new WorkerPreviewRequest("network.dns.set_profile", "1|cloudflare")), sessionId: 2, userSid: "S-1-5-21-1000");
        freshEnv = freshEnv with { AuthenticationTag = PrivilegedRequestValidator.Sign(freshEnv, key) };
        Assert.False(validator.Validate(freshEnv, expectedUserSid: "S-1-5-21-1000", expectedSessionId: 1, now: now).Accepted);
    }

    [Fact]
    public async Task PresentMonCaptureRefusesArbitraryPathAndUnsignedBinariesAndRequiresConsent()
    {
        // Put an unsigned fake presentmon.exe in a temp folder and temporarily prepend to PATH
        var fakePm = Path.Combine(_tempDir, "presentmon.exe");
        File.WriteAllText(fakePm, "unsigned fake presentmon");

        var trust = PresentMonCapture.InspectExecutableTrust(fakePm);
        Assert.False(trust.Trusted);
        Assert.Equal(64, trust.Sha256.Length);
        Assert.Contains("Untrusted", trust.SignatureStatus, StringComparison.OrdinalIgnoreCase);

        using var self = Process.GetCurrentProcess();
        var target = new PresentMonCapture.CaptureProcess(self.Id, self.StartTime.ToUniversalTime().Ticks, self.ProcessName, fakePm);

        // Must refuse when userConsented=false
        var consentEx = await Assert.ThrowsAsync<HbxException>(() =>
            PresentMonCapture.CaptureSession.StartAsync(target, _tempDir, fakePm, userConsented: false, requireTrustedSignature: true, CancellationToken.None));
        Assert.StartsWith("HBX-PRESENTMON-CONSENT", consentEx.Message, StringComparison.Ordinal);

        // Must refuse unsigned executable when requireTrustedSignature=true (production default)
        var trustEx = await Assert.ThrowsAsync<HbxException>(() =>
            PresentMonCapture.CaptureSession.StartAsync(target, _tempDir, fakePm, CancellationToken.None));
        Assert.StartsWith("HBX-PRESENTMON-UNTRUSTED", trustEx.Message, StringComparison.Ordinal);

        // LocateExecutable must NEVER pick up an arbitrary binary placed on PATH
        var origPath = Environment.GetEnvironmentVariable("PATH");
        try
        {
            Environment.SetEnvironmentVariable("PATH", _tempDir + Path.PathSeparator + origPath);
            var located = PresentMonCapture.LocateExecutable();
            Assert.NotEqual(Path.GetFullPath(fakePm), located, StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", origPath);
        }
    }

    [Fact]
    public void RequireSignedVerificationRejectsUnsignedAndTamperedBinaries()
    {
        var unsignedBin = Path.Combine(_tempDir, "HyperBoostX.exe");
        File.WriteAllBytes(unsignedBin, [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00]);
        var trust = ReleasePackageInspection.VerifyAuthenticode(unsignedBin);
        Assert.False(trust.Trusted);

        File.AppendAllBytes(unsignedBin, [0xDE, 0xAD, 0xBE, 0xEF]);
        var tamperedTrust = ReleasePackageInspection.VerifyAuthenticode(unsignedBin);
        Assert.False(tamperedTrust.Trusted);
    }

    [Fact]
    public void InstallerTargetsProtectedProgramFilesPerMachine()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "HyperBoostX.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var nsi = File.ReadAllText(Path.Combine(dir!.FullName, "packaging", "installer.nsi"));
        Assert.Contains("RequestExecutionLevel admin", nsi, StringComparison.Ordinal);
        Assert.Contains("InstallDir \"$PROGRAMFILES64\\HyperBoostX-v3\"", nsi, StringComparison.Ordinal);
        Assert.Contains("SetShellVarContext all", nsi, StringComparison.Ordinal);
        Assert.Contains("HKLM \"Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\HyperBoostX-v3\"", nsi, StringComparison.Ordinal);
        Assert.DoesNotContain("$LOCALAPPDATA\\Programs\\HyperBoostX-v3", nsi, StringComparison.Ordinal);
    }

    [Fact]
    public void VmQualificationRunnerEnforcesTwoPhaseRebootAndNoManualStatus()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "HyperBoostX.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var script = File.ReadAllText(Path.Combine(dir!.FullName, "scripts", "run-vm-qualification.ps1"));
        Assert.DoesNotContain("MANUAL_VERIFICATION_REQUIRED", script, StringComparison.Ordinal);
        Assert.Contains("'PreReboot'", script, StringComparison.Ordinal);
        Assert.Contains("'PostReboot'", script, StringComparison.Ordinal);
        Assert.Contains("LastBootUpTime", script, StringComparison.Ordinal);
        Assert.Contains("rebootVerified = $true", script, StringComparison.Ordinal);
        Assert.Contains("script.task.disable", script, StringComparison.Ordinal);
        Assert.Contains("script.task.enable", script, StringComparison.Ordinal);
    }

    private static PrivilegedRequestEnvelope MakeEnvelope(string actionId, string body, int sessionId = 1, string userSid = "S-1-5-21-1000") =>
        new(PrivilegedRequestValidator.ProtocolVersion, Guid.NewGuid().ToString("D"), actionId, "", body, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), DateTimeOffset.UtcNow.ToUnixTimeSeconds(), sessionId, userSid, "");
}
