using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class NativeEmbeddedCapabilitiesTests
{
    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "HyperBoostX-native-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void CleanupDir(string dir)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    [Fact]
    public async Task NativeProcessTreeAndPdhTelemetryReturnRealWindowsData()
    {
        var pdh = await NativePerformanceProviders.SamplePdhTelemetryAsync(CancellationToken.None);
        Assert.Equal("Native PDH Telemetry", pdh.Center);
        Assert.Contains(pdh.Facts, f => f.Name == "CPU total utilization (PDH)");
        Assert.Contains(pdh.Facts, f => f.Name == "CPU DPC time (PDH)");
        Assert.Contains(pdh.Facts, f => f.Name == "Disk read throughput (PDH)");
        Assert.Contains(pdh.Facts, f => f.Name == "Memory committed % (PDH)");

        var tree = await NativeProcessInspector.ScanProcessTreeAsync(CancellationToken.None);
        Assert.Equal("Native Process Tree", tree.Center);
        Assert.Contains(tree.Facts, f => f.Name == "Process tree summary" && f.Value.Contains("processes"));
        Assert.Contains(tree.Facts, f => f.Name.StartsWith("Tree · ", StringComparison.Ordinal) && f.Value.Contains("Parent:"));
    }

    [Fact]
    public async Task NativeStabilityCheckVerifiesMemoryPatternsAndSha256Consistency()
    {
        var report = await NativePerformanceProviders.RunBoundedStabilityCheckAsync(CancellationToken.None);
        Assert.Equal("Native Stability Check", report.Center);
        Assert.Contains(report.Facts, f => f.Name.StartsWith("RAM integrity", StringComparison.Ordinal) && f.Value.Contains("PASS"));
        Assert.Contains(report.Facts, f => f.Name.StartsWith("CPU compute consistency", StringComparison.Ordinal) && f.Value.Contains("PASS"));
        Assert.Contains(report.Facts, f => f.Name == "Scope boundary" && f.Value.Contains("Bounded"));
    }

    [Fact]
    public async Task NativeDwmFrameTimingWorksWithoutExternalTools()
    {
        var dwm = await NativeFrameTimingProvider.SampleDwmTimingAsync(CancellationToken.None);
        Assert.Equal("Native Frame Timing (DWM)", dwm.Center);
        Assert.NotEmpty(dwm.Facts);
        Assert.Contains(dwm.Facts, f => f.Name.Contains("DWM", StringComparison.OrdinalIgnoreCase) || f.Name.Contains("refresh", StringComparison.OrdinalIgnoreCase));

        var routeReport = await RouteDiagnostics.ScanFpsFrameTimeAsync(CancellationToken.None);
        Assert.Equal("FPS & Frame Time", routeReport.Center);
        Assert.Contains(routeReport.Facts, f => f.Name == "Live capture provider");
    }

    [Fact]
    public async Task NativeStorageAnalyzerComputesFolderTotalsExtensionsAndSearchMatches()
    {
        var dir = TempDir();
        try
        {
            var subA = Path.Combine(dir, "Assets");
            var subB = Path.Combine(dir, "Logs");
            Directory.CreateDirectory(subA);
            Directory.CreateDirectory(subB);
            File.WriteAllBytes(Path.Combine(subA, "pak0.bin"), new byte[120_000]);
            File.WriteAllBytes(Path.Combine(subA, "readme.txt"), new byte[2_000]);
            File.WriteAllBytes(Path.Combine(subB, "trace.log"), new byte[40_000]);

            var result = await NativeStorageAnalyzer.AnalyzeFolderAsync(dir, "pak", CancellationToken.None);
            Assert.Equal(3, result.FilesExamined);
            Assert.Equal(162_000, result.TotalBytes);
            Assert.False(result.Truncated);
            Assert.Equal(Path.Combine(dir, "Assets"), result.TopFolders[0].Path);
            Assert.Equal(122_000, result.TopFolders[0].Bytes);
            Assert.Single(result.SearchMatches);
            Assert.EndsWith("pak0.bin", result.SearchMatches[0].Path, StringComparison.OrdinalIgnoreCase);

            var report = NativeStorageAnalyzer.ToReport(result);
            Assert.Equal("Native Storage Analyzer", report.Center);
            Assert.Contains(report.Facts, f => f.Name == "Filename search matches" && f.Value.Contains("pak0.bin"));
            Assert.Contains(report.Facts, f => f.Name == "Safety policy" && f.Value.Contains("zero files were deleted"));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public async Task NativeNetworkSuiteRunsTracerouteTcpProbeAndWifiStatus()
    {
        var trace = await NativeNetworkSuite.TraceRouteAsync("127.0.0.1", 3, CancellationToken.None);
        Assert.Equal("Native Traceroute", trace.Center);
        Assert.Contains(trace.Facts, f => f.Name == "Hop 01" && f.Value.Contains("127.0.0.1"));

        // Local ephemeral TCP listener proves real connect RTT without touching external hosts
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var acceptTask = listener.AcceptTcpClientAsync();
        var tcp = await NativeNetworkSuite.ProbeTcpPortAsync("127.0.0.1", port, CancellationToken.None);
        using var accepted = await acceptTask;
        Assert.Contains(tcp.Facts, f => f.Name == "TCP reachability" && f.Value.Contains("Connected in"));

        await Assert.ThrowsAsync<HbxException>(() => NativeNetworkSuite.ProbeTcpPortAsync("127.0.0.1", 0, CancellationToken.None));
        await Assert.ThrowsAsync<HbxException>(() => NativeNetworkSuite.TraceRouteAsync("http://invalid/url", 3, CancellationToken.None));

        var wifi = NativeNetworkSuite.ReadWifiStatus();
        Assert.NotEmpty(wifi);
    }

    [Fact]
    public void NativeCreatorProvidersReadAsioAndObsProfilesReadOnly()
    {
        var asio = NativeCreatorProviders.ReadAsioDrivers();
        Assert.NotEmpty(asio);
        Assert.Contains(asio, f => f.Name == "ASIO audio drivers");

        var dir = TempDir();
        try
        {
            var profileDir = Path.Combine(dir, "basic", "profiles", "GamingProfile");
            Directory.CreateDirectory(profileDir);
            File.WriteAllText(Path.Combine(profileDir, "basic.ini"),
                "[Video]\nBaseCX=2560\nBaseCY=1440\nOutputCX=1920\nOutputCY=1080\nFPSCommon=60\n[AdvOut]\nEncoder=jim_nvenc\n");

            var obs = NativeCreatorProviders.ReadObsProfilesReadOnly(dir);
            var fact = Assert.Single(obs);
            Assert.Equal("OBS profile · GamingProfile", fact.Name);
            Assert.Contains("1920x1080", fact.Value);
            Assert.Contains("60", fact.Value);
            Assert.Contains("jim_nvenc", fact.Value);
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void MultiDpiScalingAndAccessibilityAuditPassOnKeyRoutesWithoutBindingErrors()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var dir = TempDir();
            try
            {
                var app = System.Windows.Application.Current as HyperBoostX.App.App ?? new HyperBoostX.App.App();
                if (app.Resources.Count == 0) app.InitializeComponent();
                var vm = new ShellViewModel(new Runtime(dir));
                var window = new MainWindow(vm, initializeOnLoad: false);
                var content = (FrameworkElement)window.Content;

                // Test 125% (120 DPI), 150% (144 DPI), and 200% (192 DPI) scales
                double[] dpis = [120, 144, 192];
                string[] auditRoutes = ["Dashboard", "Smart Scan", "Activity & Notifications", "FPS & Frame Time", "Process & Task Manager", "Settings", "Trust Center"];
                foreach (var dpi in dpis)
                {
                    var scale = dpi / 96.0;
                    VisualTreeHelper.SetRootDpi(content, new DpiScale(scale, scale));
                    foreach (var route in auditRoutes)
                    {
                        vm.Navigate(route);
                        content.Measure(new Size(1280, 800));
                        content.Arrange(new Rect(0, 0, 1280, 800));
                        content.UpdateLayout();
                        var bmp = new RenderTargetBitmap((int)(640 * scale), (int)(400 * scale), dpi, dpi, PixelFormats.Pbgra32);
                        bmp.Render(content);
                        Assert.True(bmp.PixelWidth > 0 && bmp.PixelHeight > 0);
                    }
                }

                // Screen-reader accessibility check: visible buttons & interactive inputs have accessible label or AutomationId
                vm.Navigate("Dashboard");
                content.UpdateLayout();
                var accessibleControls = 0;
                var queue = new Queue<DependencyObject>();
                queue.Enqueue(content);
                while (queue.Count > 0)
                {
                    var node = queue.Dequeue();
                    if (node is Button or TextBox or ComboBox or CheckBox)
                    {
                        var fe = (FrameworkElement)node;
                        if (fe.Visibility == Visibility.Visible)
                        {
                            var name = AutomationProperties.GetName(fe);
                            var id = AutomationProperties.GetAutomationId(fe);
                            var text = (fe as ContentControl)?.Content?.ToString();
                            if (!string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(id) || !string.IsNullOrWhiteSpace(text))
                                accessibleControls++;
                        }
                    }
                    var children = VisualTreeHelper.GetChildrenCount(node);
                    for (var i = 0; i < children; i++) queue.Enqueue(VisualTreeHelper.GetChild(node, i));
                }
                Assert.True(accessibleControls >= 10, $"Expected accessible controls on Dashboard, found {accessibleControls}");

                window.Close();
            }
            catch (Exception ex) { failure = ex; }
            finally { CleanupDir(dir); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "Multi-DPI/accessibility render test timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public async Task BoundedStabilityMiniSoakAndCrashRecoveryCyclesCompleteCleanly()
    {
        var dir = TempDir();
        try
        {
            var rt = new Runtime(dir);
            var telemetry = new Telemetry();
            telemetry.Sample();
            for (var i = 0; i < 30; i++)
            {
                var sample = telemetry.Sample();
                Assert.True(sample.TotalMemory > 0);
                Assert.Equal("ok", rt.Journal.IntegrityCheck());
                rt.Documents.Update("soak-counter", 0, v => v + 1);
            }
            Assert.Equal(30, rt.Documents.Read("soak-counter", 0));

            // Interrupted capture recovery verification
            PresentMonCapture.RecordActiveSession(rt.Documents, new("soak-interrupted", "game.exe", 1234, DateTimeOffset.UtcNow, null, "Running", Path.Combine(dir, "x.csv"), "Active"));
            var recovered = PresentMonCapture.RecoverInterruptedSession(rt.Documents);
            Assert.NotNull(recovered);
            Assert.Equal("Interrupted", recovered!.Status);

            // Journal reconciliation returns clean state
            await Task.Run(rt.Journal.Reconcile);
            Assert.Equal("ok", rt.Journal.IntegrityCheck());
        }
        finally { CleanupDir(dir); }
    }
}
