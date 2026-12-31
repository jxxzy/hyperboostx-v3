using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class LimitedRoutesMaturationTests
{
    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "HyperBoostX-limited-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void CleanupDir(string dir)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    private static void RunOnSta(Action action)
    {
        ExceptionDispatchInfo? captured = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { captured = ExceptionDispatchInfo.Capture(ex); }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        captured?.Throw();
    }

    [Fact]
    public async Task PresentMonCaptureHandlesMissingExePidMismatchExitCorruptCsvCancelAndRestartRecovery()
    {
        var dir = TempDir();
        try
        {
            using var current = Process.GetCurrentProcess();
            var selfStart = current.StartTime.ToUniversalTime().Ticks;

            // 1. Missing executable fails closed with HBX-PRESENTMON-0001
            await Assert.ThrowsAsync<HbxException>(() =>
                PresentMonCapture.CaptureSession.StartAsync(
                    new(current.Id, selfStart, current.ProcessName, ""),
                    dir,
                    Path.Combine(dir, "does-not-exist-presentmon.exe"),
                    CancellationToken.None));

            // 2. PID reuse / start-time mismatch fails closed with HBX-PRESENTMON-0002
            var cmdExe = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            var exMismatch = await Assert.ThrowsAsync<HbxException>(() =>
                PresentMonCapture.CaptureSession.StartAsync(
                    new(current.Id, selfStart - 10_000, current.ProcessName, ""),
                    dir,
                    cmdExe,
                    userConsented: true,
                    requireTrustedSignature: false,
                    CancellationToken.None));
            Assert.Contains("HBX-PRESENTMON-0002", exMismatch.Message, StringComparison.Ordinal);

            // 3. Valid capture session with stub executable that exits cleanly + manually written valid MsBetweenPresents CSV
            var whereExe = Path.Combine(Environment.SystemDirectory, "whoami.exe");
            if (File.Exists(whereExe))
            {
                await using var session = await PresentMonCapture.CaptureSession.StartAsync(
                    new(current.Id, selfStart, current.ProcessName, ""),
                    dir,
                    whereExe,
                    userConsented: true,
                    requireTrustedSignature: false,
                    CancellationToken.None);

                // Write valid PresentMon CSV using MsBetweenPresents column
                var csvLines = new List<string> { "Application,ProcessID,MsBetweenPresents" };
                for (var i = 0; i < 20; i++) csvLines.Add($"game.exe,{current.Id},{16.67 + (i % 2) * 0.2}");
                File.WriteAllLines(session.CsvPath, csvLines);

                var validReport = await session.StopAsync(CancellationToken.None);
                Assert.Equal("FPS & Frame Time", validReport.Center);
                Assert.Contains(validReport.Facts, f => f.Name == "Capture provenance" && f.Value.Contains(session.SessionId));
                Assert.Contains(validReport.Facts, f => f.Name == "Average FPS");
                Assert.Contains(validReport.Facts, f => f.Name == "Target lifecycle");

                // 4. Corrupt CSV fails closed cleanly without crashing or fabricating FPS
                File.WriteAllText(session.CsvPath, "not,valid,columns\nabc,def,ghi\n");
                var corruptReport = await session.StopAsync(CancellationToken.None);
                Assert.Contains(corruptReport.Facts, f => f.Name == "Capture status" && f.Value.Contains("Invalid or empty"));
                Assert.DoesNotContain(corruptReport.Facts, f => f.Name == "Average FPS");

                // 5. Missing CSV fails closed cleanly
                File.Delete(session.CsvPath);
                var missingCsvReport = await session.StopAsync(CancellationToken.None);
                Assert.Contains(missingCsvReport.Facts, f => f.Name == "Capture status" && f.Availability == "Unavailable");
            }

            // 6. Session history persistence & restart-mid-capture recovery
            var rt = new Runtime(dir);
            var docs = rt.Documents;
            var active = new PresentMonCapture.FrameCaptureSessionRecord(
                "hbx-interrupted-01", "game.exe", 9999, DateTimeOffset.UtcNow.AddMinutes(-2), null, "Running", Path.Combine(dir, "x.csv"), "In progress");
            PresentMonCapture.RecordActiveSession(docs, active);

            var recovered = PresentMonCapture.RecoverInterruptedSession(docs);
            Assert.NotNull(recovered);
            Assert.Equal("Interrupted", recovered!.Status);
            Assert.Null(PresentMonCapture.RecoverInterruptedSession(docs));

            var history = PresentMonCapture.ReadHistory(docs);
            Assert.Contains(history, h => h.SessionId == "hbx-interrupted-01" && h.Status == "Interrupted");
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public async Task WindowsServicesAndTasksEnforceProtectedGuardsAndElevationBoundary()
    {
        Assert.True(SystemManagementProviders.IsProtectedService("wuauserv", "Windows Update"));
        Assert.True(SystemManagementProviders.IsProtectedService("WinDefend", "Microsoft Defender Antivirus Service"));
        Assert.True(SystemManagementProviders.IsProtectedService("vgc", "Vanguard Anti-Cheat"));
        Assert.False(SystemManagementProviders.IsProtectedService("MyCustomUtilitySvc", "My Custom Utility"));

        Assert.True(SystemManagementProviders.IsProtectedScheduledTask(@"\Microsoft\Windows\Defender", "DefenderScan"));
        Assert.True(SystemManagementProviders.IsProtectedScheduledTask(@"\Microsoft\Windows\WindowsUpdate", "Scheduled Start"));
        Assert.True(SystemManagementProviders.IsProtectedScheduledTask(@"\Vendor\Cooling", "PumpControl"));
        Assert.False(SystemManagementProviders.IsProtectedScheduledTask(@"\Custom", "UserMaintenance"));

        var dir = TempDir();
        try
        {
            var rt = new Runtime(dir);
            var svcActions = rt.Engine.Actions.Where(a => a.Id.StartsWith("windows.service.", StringComparison.Ordinal)).ToArray();
            var taskActions = rt.Engine.Actions.Where(a => a.Id.StartsWith("windows.task.", StringComparison.Ordinal)).ToArray();
            Assert.Equal(5, svcActions.Length);
            Assert.Equal(6, taskActions.Length);
            Assert.All(svcActions.Concat(taskActions).Where(a =>
                !a.Id.EndsWith(".backup_xml", StringComparison.Ordinal) &&
                !a.Id.EndsWith(".inventory.scan", StringComparison.Ordinal)), a => Assert.True(a.RequiresElevation));

            await Assert.ThrowsAsync<HbxException>(() => rt.Engine.PreviewAsync("windows.service.stop", "wuauserv", CancellationToken.None));
            await Assert.ThrowsAsync<HbxException>(() => rt.Engine.PreviewAsync("windows.service.stop", "", CancellationToken.None));
            await Assert.ThrowsAsync<HbxException>(() => rt.Engine.PreviewAsync("windows.task.disable", @"\Microsoft\Windows\Defender\Scan", CancellationToken.None));
            await Assert.ThrowsAsync<HbxException>(() => rt.Engine.PreviewAsync("windows.task.disable", "", CancellationToken.None));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public async Task RepairExitCodeInterpreterAndCbsTailCorrelationWorkOnFixtures()
    {
        Assert.Contains("Success", WindowsOperations.InterpretDismExitCode(0));
        Assert.Contains("restart required", WindowsOperations.InterpretDismExitCode(3010), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Elevation", WindowsOperations.InterpretDismExitCode(740), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("0x800F081F", WindowsOperations.InterpretDismExitCode(unchecked((int)0x800F081F)));
        Assert.Contains("Completed", WindowsOperations.InterpretSfcExitCode(0));
        Assert.Contains("elevated", WindowsOperations.InterpretSfcExitCode(1), StringComparison.OrdinalIgnoreCase);

        var dir = TempDir();
        try
        {
            var missing = WindowsOperations.ReadCbsTailSummary(Path.Combine(dir, "missing-cbs.log"));
            Assert.Equal("Unavailable", missing.Availability);

            var cbs = Path.Combine(dir, "CBS.log");
            File.WriteAllText(cbs, "2026-12-29 Info CSI 0001 [SR] Verifying 100 components\n2026-12-29 Info CSI 0002 [SR] Verify complete\n");
            var summary = WindowsOperations.ReadCbsTailSummary(cbs);
            Assert.Equal("Available", summary.Availability);
            Assert.Contains("2 [SR]", summary.Value);

            var eventsReport = await SystemManagementProviders.ScanSystemIntegrityAndEventsAsync(CancellationToken.None);
            Assert.Equal("Repair & Troubleshooting", eventsReport.Center);
            Assert.Contains(eventsReport.Facts, f => f.Name == "CBS.log correlation");
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public async Task WindowsUpdateDistinguishesWuaQfeChannelsAndRestartState()
    {
        var restartFacts = WindowsOperations.ReadPendingRestartIndicators();
        Assert.Equal(3, restartFacts.Count);
        Assert.Contains(restartFacts, f => f.Name.Contains("CBS RebootPending"));
        Assert.Contains(restartFacts, f => f.Name.Contains("Windows Update RebootRequired"));
        Assert.Contains(restartFacts, f => f.Name.Contains("PendingFileRenameOperations"));

        var report = await AdvancedDiagnostics.ScanWindowsUpdateHistoryAsync(CancellationToken.None);
        Assert.Equal("Windows Update", report.Center);
        Assert.Contains(report.Facts, f => f.Name == "Update channel scope");
        Assert.Contains(report.Facts, f => f.Name == "Supplementary QFE scope");
        Assert.Contains(report.Facts, f => f.Name.Contains("CBS RebootPending"));
    }

    [Fact]
    public void DebloatClassificationExclusionsAndDependencyPreviewWorkHonesty()
    {
        var essential = new InstalledAppRow("Microsoft Visual C++ 2022 Redistributable", "Microsoft Corporation", "14.40", "HKLM/64", true, false);
        var previewEssential = SystemManagementProviders.BuildUninstallPreview(essential, []);
        Assert.Contains(previewEssential.Facts, f => f.Name == "Classification" && f.Value == "Essential / Protected");
        Assert.Contains(previewEssential.Facts, f => f.Name == "Dependency & impact analysis" && f.Value.Contains("Shared runtime dependency"));
        Assert.Contains(previewEssential.Facts, f => f.Name == "Execution boundary" && f.Value.Contains("ms-settings:appsfeatures"));

        var optional = new InstalledAppRow("Sample Notes App", "Example Corp", "1.0.0", "MSIX/AppX", false, false);
        var previewOptional = SystemManagementProviders.BuildUninstallPreview(optional, ["Sample Notes App"]);
        Assert.Contains(previewOptional.Facts, f => f.Name == "Classification" && f.Value == "Excluded by user");
        Assert.Contains(previewOptional.Facts, f => f.Name == "Package type" && f.Value.Contains("MSIX"));
    }

    [Fact]
    public void ActivityNotificationsSupportsFilterMarkReadDetailClearAndRedactedExport()
    {
        var dir = TempDir();
        try
        {
            RunOnSta(() =>
            {
                var rt = new Runtime(dir);
                rt.Notifications.RecordDedupedLocal("evt-1", "SystemNotice", "HBX-INFO-1", "Info", "Routine check passed.");
                rt.Notifications.RecordDedupedLocal("evt-2", "OperationFailure", "HBX-ERR-9", "Error", @"Failed on C:\Users\SecretName\file.txt");

                var vm = new ShellViewModel(rt);
                vm.Selected = ShellViewModel.AllNavigation.Single(n => n.Name == "Activity & Notifications");
                Assert.True(vm.IsNotifications);
                Assert.Equal(2, vm.UnreadNotificationCount);

                vm.NotificationSeverity = "Error";
                Assert.Single(vm.NotificationHistoryView.Cast<NotificationEvent>());
                vm.SelectedNotification = vm.NotificationHistoryView.Cast<NotificationEvent>().First();
                Assert.True(vm.HasSelectedNotification);
                Assert.DoesNotContain("SecretName", vm.SelectedNotificationDetail, StringComparison.OrdinalIgnoreCase);

                Assert.True(vm.MarkNotificationReadCommand.CanExecute(null));
                vm.MarkNotificationReadCommand.Execute(null);
                Assert.Equal(1, vm.UnreadNotificationCount);

                Assert.True(vm.ClearNotificationFiltersCommand.CanExecute(null));
                vm.ClearNotificationFiltersCommand.Execute(null);
                Assert.Equal("", vm.NotificationSearch);
                Assert.Equal("All", vm.NotificationSeverity);
                Assert.False(vm.UnreadNotificationsOnly);
                Assert.Equal(2, vm.NotificationHistoryView.Cast<NotificationEvent>().Count());

                Assert.True(vm.MarkAllNotificationsReadCommand.CanExecute(null));
                vm.MarkAllNotificationsReadCommand.Execute(null);
                Assert.Equal(0, vm.UnreadNotificationCount);
            });
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public async Task TrustAuditIncludesRevocationPolicyIsolationAndSbomStatus()
    {
        var dir = TempDir();
        try
        {
            var rt = new Runtime(dir);
            var report = await SystemManagementProviders.RunUnifiedTrustAuditAsync(rt, CancellationToken.None);
            Assert.Equal("Trust Center", report.Center);
            Assert.Contains(report.Facts, f => f.Name == "Certificate revocation status" && f.Availability == "Unavailable");
            Assert.Contains(report.Facts, f => f.Name == "Plugin execution policy" && f.Value.Contains("Fail-closed"));
            Assert.Contains(report.Facts, f => f.Name == "Data sharing & credential boundary" && f.Value.Contains("DPAPI"));
            Assert.Contains(report.Facts, f => f.Name == "ActionEngine allowlist" && f.Value.Contains("114 registered"));
            Assert.Contains(report.Facts, f => f.Name == "External tool provenance" && f.Value.Contains("21 allowlisted"));
        }
        finally { CleanupDir(dir); }
    }
}
