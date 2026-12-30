using System.IO;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class ExternalToolsTests
{
    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "HyperBoostX-exttools-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void CleanupDir(string dir)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    [Fact]
    public void RegistryCoversAll21ToolsAndSevenMenuGroupsWithoutBundling()
    {
        Assert.Equal(21, ExternalToolRegistry.Definitions.Count);
        Assert.Equal(21, ExternalToolRegistry.Definitions.Select(d => d.ToolId).Distinct(StringComparer.Ordinal).Count());
        Assert.All(ExternalToolRegistry.Definitions, d =>
        {
            Assert.False(d.MayBundle);
            Assert.False(ExternalToolPolicy.ValidateBundlingAllowed(d.ToolId));
            Assert.StartsWith("https://", d.OfficialUrl, StringComparison.OrdinalIgnoreCase);
            Assert.NotEmpty(d.MenuGroups);
            Assert.NotEmpty(d.PrivacyNotice);
            Assert.NotEmpty(d.FallbackNativeFeature);
        });

        Assert.Contains(ExternalToolRegistry.ForMenuGroup("FPS"), d => d.ToolId == "presentmon");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("FPS"), d => d.ToolId == "capframex");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("FPS"), d => d.ToolId == "ocat");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("FPS"), d => d.ToolId == "frameview");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("FPS"), d => d.ToolId == "msi-afterburner");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Hardware"), d => d.ToolId == "hwinfo-sdk");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Hardware"), d => d.ToolId == "cpu-z");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Hardware"), d => d.ToolId == "gpu-z");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Hardware"), d => d.ToolId == "crystaldiskinfo");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Hardware"), d => d.ToolId == "fancontrol");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Startup"), d => d.ToolId == "autoruns");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Process"), d => d.ToolId == "process-explorer");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Process"), d => d.ToolId == "windows-task-manager");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Repair"), d => d.ToolId == "wpr");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Repair"), d => d.ToolId == "wpa");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Repair"), d => d.ToolId == "latencymon");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Storage"), d => d.ToolId == "wiztree");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Storage"), d => d.ToolId == "treesize");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Storage"), d => d.ToolId == "everything");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Memory"), d => d.ToolId == "memtest86");
        Assert.Contains(ExternalToolRegistry.ForMenuGroup("Memory"), d => d.ToolId == "occt");
    }

    [Fact]
    public void AdaptersParsePresentMonCapFrameXOcatFrameViewHWiNFOWprAutorunsProcessExplorerAndCompat()
    {
        var dir = TempDir();
        try
        {
            // PresentMon CSV with display latency
            var pmCsv = Path.Combine(dir, "pm.csv");
            File.WriteAllText(pmCsv,
                "Application,ProcessID,MsBetweenPresents,MsUntilDisplayed,MsInPresentAPI\n" +
                string.Join('\n', Enumerable.Range(0, 12).Select(i => $"game.exe,100,{16.0 + (i % 3) * 0.5},{20.0 + i * 0.2},0.4")));
            var pm = ExternalEvidenceImporter.Import("presentmon", pmCsv);
            Assert.Contains(pm.Report.Facts, f => f.Name == "Average FPS");
            Assert.Contains(pm.Report.Facts, f => f.Name == "Display latency");
            Assert.Contains(pm.Report.Facts, f => f.Name == "Captured application" && f.Value == "game.exe");

            // CapFrameX JSON
            var cfxJson = Path.Combine(dir, "cfx.json");
            var msValues = Enumerable.Repeat(10.0, 12).ToArray();
            File.WriteAllText(cfxJson, JsonSerializer.Serialize(new
            {
                Info = new { GameName = "SampleGame", GPU = "RTX 3090 Ti" },
                Runs = new[] { new { CaptureData = new { MsBetweenPresents = msValues } } }
            }));
            var cfx = ExternalEvidenceImporter.Import("capframex", cfxJson);
            Assert.Contains(cfx.Report.Facts, f => f.Name == "CapFrameX · GameName" && f.Value == "SampleGame");
            Assert.Contains(cfx.Report.Facts, f => f.Name == "Average FPS" && f.Value.StartsWith("100.00"));

            // AMD OCAT CSV
            var ocatCsv = Path.Combine(dir, "ocat.csv");
            File.WriteAllText(ocatCsv, "Runtime,MsBetweenPresents\n" + string.Join('\n', Enumerable.Repeat("Vulkan,20.0", 12)));
            var ocat = ExternalEvidenceImporter.Import("ocat", ocatCsv);
            Assert.Contains(ocat.Report.Facts, f => f.Name == "Graphics runtime" && f.Value == "Vulkan");
            Assert.Contains(ocat.Report.Facts, f => f.Name == "Average FPS" && f.Value.StartsWith("50.00"));

            // NVIDIA FrameView CSV with power & FPS/W
            var fvCsv = Path.Combine(dir, "fv.csv");
            File.WriteAllText(fvCsv, "MsBetweenPresents,NV Pwr(W),MsPCLatency\n" + string.Join('\n', Enumerable.Repeat("10.0,200.0,15.5", 12)));
            var fv = ExternalEvidenceImporter.Import("frameview", fvCsv);
            Assert.Contains(fv.Report.Facts, f => f.Name == "Average power (W)" && f.Value == "200.00");
            Assert.Contains(fv.Report.Facts, f => f.Name == "Performance per watt (FPS/W)" && f.Value == "0.500");

            // Cross-provider comparison leaves originals untouched and outputs deltas + hashes
            var compared = EvidenceComparisonService.Compare(pm.Report, fv.Report);
            Assert.Equal("External Evidence Comparison", compared.Center);
            Assert.Contains(compared.Facts, f => f.Name == "Provider A SHA-256" && f.Value == pm.Sha256);
            Assert.Contains(compared.Facts, f => f.Name == "Provider B SHA-256" && f.Value == fv.Sha256);
            Assert.Contains(compared.Facts, f => f.Name == "Difference · Average FPS" && f.Value.Contains("Δ"));

            // HWiNFO CSV enforces License Required disclosure
            var hwCsv = Path.Combine(dir, "hwinfo.csv");
            File.WriteAllText(hwCsv, "Date,Time,CPU Temp,GPU Power\n29.12.2026,12:00:00,62.5,180.0\n29.12.2026,12:00:01,64.5,190.0\n");
            var hw = ExternalEvidenceImporter.Import("hwinfo-sdk", hwCsv);
            Assert.Contains(hw.Report.Facts, f => f.Name == "HWiNFO SDK license" && f.Value.Contains("License Required"));
            Assert.Contains(hw.Report.Facts, f => f.Name == "Sensor · CPU Temp" && f.Value.Contains("63.50"));

            // WPR ETL metadata
            var etl = Path.Combine(dir, "trace.etl");
            File.WriteAllBytes(etl, [0x45, 0x54, 0x4C, 0x01, 0x00, 0x02]);
            var wpr = ExternalEvidenceImporter.Import("wpr", etl);
            Assert.Equal("ETL metadata", wpr.Format);
            Assert.Contains(wpr.Report.Facts, f => f.Name == "ETL header prefix");

            // Autoruns CSV + cross-check
            var arCsv = Path.Combine(dir, "autoruns.csv");
            File.WriteAllText(arCsv, "Entry,Enabled,Signer,Image Path\nAppA,enabled,(Not Verified),File not found: C:\\x.exe\nAppB,disabled,Microsoft,C:\\Windows\\b.exe\n");
            var ar = ExternalEvidenceImporter.Import("autoruns", arCsv);
            Assert.Contains(ar.Report.Facts, f => f.Name == "Unverified / Unsigned entries" && f.Value == "1");
            Assert.Contains(ar.Report.Facts, f => f.Name == "File-not-found entries" && f.Value == "1");
            var (matched, only) = AutorunsAdapter.CrossCheckStartup(["AppA", "AppB"], ["AppB"]);
            Assert.Equal(["AppB"], matched);
            Assert.Equal(["AppA"], only);

            // Process Explorer TXT
            var peTxt = Path.Combine(dir, "procexp.txt");
            File.WriteAllText(peTxt, "notepad.exe\nkernel32.dll\nntdll.dll\n");
            var pe = ExternalEvidenceImporter.Import("process-explorer", peTxt);
            Assert.Contains(pe.Report.Facts, f => f.Name == "Module references (.dll)" && f.Value == "2");

            // Compatibility tools (XML, HTML, TXT, CSV)
            var wtXml = Path.Combine(dir, "wiztree.xml");
            File.WriteAllText(wtXml, "<root><dir name=\"A\"><file size=\"12\"/></dir></root>");
            Assert.Contains(ExternalEvidenceImporter.Import("wiztree", wtXml).Report.Facts, f => f.Name == "XML root element" && f.Value == "root");

            var mtHtml = Path.Combine(dir, "memtest.html");
            File.WriteAllText(mtHtml, "<html><head><title>MemTest86 Report</title></head><body>PASS</body></html>");
            Assert.Contains(ExternalEvidenceImporter.Import("memtest86", mtHtml).Report.Facts, f => f.Name == "HTML title" && f.Value == "MemTest86 Report");

            var cpuzTxt = Path.Combine(dir, "cpuz.txt");
            File.WriteAllText(cpuzTxt, "Name: Intel Core i9\nSpecification: Test\n");
            Assert.Contains(ExternalEvidenceImporter.Import("cpu-z", cpuzTxt).Report.Facts, f => f.Name == "Name" && f.Value == "Intel Core i9");
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public async Task SecurityPolicyRedactionTimeoutAndMalformedFileHandlingAreStrict()
    {
        var dir = TempDir();
        try
        {
            // Disallow executable/script import
            var exe = Path.Combine(dir, "bad.exe");
            File.WriteAllBytes(exe, [0x4D, 0x5A]);
            var badExt = Assert.Throws<HbxException>(() => ExternalEvidenceImporter.Import("presentmon", exe));
            Assert.Contains("HBX-TOOL-0004", badExt.Message);

            // Empty CSV rejected
            var emptyCsv = Path.Combine(dir, "empty.csv");
            File.WriteAllText(emptyCsv, "   ");
            Assert.Throws<HbxException>(() => ExternalEvidenceImporter.Import("presentmon", emptyCsv));

            // Launch policy rejects missing consent, non-allowlisted exe, and UNC paths
            var fakePm = Path.Combine(dir, "PresentMon.exe");
            File.WriteAllBytes(fakePm, [0x4D, 0x5A]);
            Assert.Contains("HBX-TOOL-0010", Assert.Throws<HbxException>(() => ExternalToolPolicy.ValidateExecutableLaunch("presentmon", fakePm, userConsented: false)).Message);
            var cmdFake = Path.Combine(dir, "cmd.exe");
            File.WriteAllBytes(cmdFake, [0x4D, 0x5A]);
            Assert.Contains("HBX-TOOL-0013", Assert.Throws<HbxException>(() => ExternalToolPolicy.ValidateExecutableLaunch("presentmon", cmdFake, userConsented: true)).Message);
            Assert.Contains("HBX-PATH-0001", Assert.Throws<HbxException>(() => ExternalToolPolicy.ValidateExecutableLaunch("presentmon", @"\\server\share\PresentMon.exe", userConsented: true)).Message);
            Assert.Equal(Path.GetFullPath(fakePm), ExternalToolPolicy.ValidateExecutableLaunch("presentmon", fakePm, userConsented: true));

            // Official URL validation rejects http://, file://, and spoofed hosts
            Assert.Contains("HBX-TOOL-0006", Assert.Throws<HbxException>(() => ExternalToolPolicy.ValidateOfficialWebsite("presentmon", "http://github.com/GameTechDev/PresentMon")).Message);
            Assert.Contains("HBX-TOOL-0006", Assert.Throws<HbxException>(() => ExternalToolPolicy.ValidateOfficialWebsite("presentmon", "https://evil.example/PresentMon")).Message);
            Assert.Contains("HBX-TOOL-0006", Assert.Throws<HbxException>(() => ExternalToolPolicy.ValidateOfficialWebsite("presentmon", "file:///C:/Windows/cmd.exe")).Message);

            // Redaction of user profile path in imported report
            var userCsv = Path.Combine(dir, "user_path.csv");
            File.WriteAllText(userCsv, "MsBetweenPresents\n" + string.Join('\n', Enumerable.Repeat("16.6", 12)));
            var imported = ExternalEvidenceImporter.Import("presentmon", userCsv);
            var sourceFact = imported.Report.Facts.Single(f => f.Name == "Evidence source");
            Assert.DoesNotContain(@"C:\Users\", sourceFact.Value, StringComparison.OrdinalIgnoreCase);

            // Cancellation respected immediately
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ExternalToolDetection.DetectAsync(cts.Token));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void ExternalToolsViewModelBindingsPersistenceAndMenuGroupsWork()
    {
        Exception? error = null;
        var root = TempDir();
        var thread = new Thread(() =>
        {
            try
            {
                var rt = new Runtime(root);
                // Persist removal across restart
                rt.ExternalTools.RemoveIntegration("cpu-z");
                var reopened = new ShellViewModel(new Runtime(root));
                reopened.Navigate("Trust Center");
                Assert.True(reopened.IsExternalToolsSurface);
                Assert.True(reopened.DetectExternalToolsCommand.CanExecute(null));

                // Verify contextual menu groups across all 7 required menus
                reopened.Navigate("FPS & Frame Time");
                Assert.True(reopened.HasRouteExternalTools);
                Assert.Equal("FPS", reopened.ActiveExternalToolGroup);
                Assert.Contains(reopened.RouteExternalTools, o => o.ToolId == "presentmon");

                reopened.Navigate("Hardware Inventory");
                Assert.Equal("Hardware", reopened.ActiveExternalToolGroup);
                Assert.DoesNotContain(reopened.RouteExternalTools, o => o.ToolId == "cpu-z"); // removed persisted!
                Assert.Contains(reopened.RouteExternalTools, o => o.ToolId == "hwinfo-sdk");

                reopened.Navigate("Startup Manager");
                Assert.Equal("Startup", reopened.ActiveExternalToolGroup);
                Assert.Contains(reopened.RouteExternalTools, o => o.ToolId == "autoruns");

                reopened.Navigate("Process & Task Manager");
                Assert.Equal("Process", reopened.ActiveExternalToolGroup);
                Assert.Contains(reopened.RouteExternalTools, o => o.ToolId == "process-explorer");

                reopened.Navigate("Repair & Troubleshooting");
                Assert.Equal("Repair", reopened.ActiveExternalToolGroup);
                Assert.Contains(reopened.RouteExternalTools, o => o.ToolId == "wpr");

                reopened.Navigate("Storage Center");
                Assert.Equal("Storage", reopened.ActiveExternalToolGroup);
                Assert.Contains(reopened.RouteExternalTools, o => o.ToolId == "wiztree");

                reopened.Navigate("Smart Memory Guard");
                Assert.Equal("Memory", reopened.ActiveExternalToolGroup);
                Assert.Contains(reopened.RouteExternalTools, o => o.ToolId == "memtest86");

                // Restore brings cpu-z back
                reopened.Runtime.ExternalTools.RestoreAll();
                reopened.Navigate("Hardware Inventory");
                Assert.Contains(reopened.RouteExternalTools, o => o.ToolId == "cpu-z");
            }
            catch (Exception ex) { error = ex; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        CleanupDir(root);
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
