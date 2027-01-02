using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

[Collection("WpfSta")]
public sealed class UiUxChecklistTests(WpfApplicationFixture wpf)
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "HyperBoostX.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("HyperBoostX.sln not found.");
    }

    private static string NewTempRoot(string prefix)
    {
        var path = Path.Combine(Path.GetTempPath(), $"hbx-uiux-{prefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void CleanupDir(string path)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
    }

    private static double RelativeLuminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static double ContrastRatio(Color a, Color b)
    {
        var l1 = RelativeLuminance(a);
        var l2 = RelativeLuminance(b);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    private static Color BrushColor(ResourceDictionary resources, string key) =>
        Assert.IsType<SolidColorBrush>(resources[key]).Color;

    [Fact]
    public void NavigationStructureCovers14Categories73ModulesAndBackForwardHistory()
    {
        wpf.Invoke(() =>
        {
            var root = NewTempRoot("nav");
            try
            {
                var vm = new ShellViewModel(new Runtime(root));
                var groups = ShellViewModel.AllNavigation.Select(n => n.Group).Distinct(StringComparer.Ordinal).ToArray();
                Assert.Equal(14, groups.Length);
                Assert.Equal(73, ShellViewModel.AllNavigation.Count);
                Assert.Equal(8, vm.SidebarNavigation.Count);
                Assert.All(ShellViewModel.AllNavigation, n =>
                {
                    Assert.False(string.IsNullOrWhiteSpace(n.Name));
                    Assert.False(string.IsNullOrWhiteSpace(n.Icon));
                    Assert.False(string.IsNullOrWhiteSpace(n.FeatureId));
                });

                // Switch to All-73 mode and verify all routes are reachable
                vm.ShowAllFeatures = true;
                Assert.Equal(73, vm.SidebarNavigation.Count);
                vm.ShowAllFeatures = false;
                Assert.Equal(8, vm.SidebarNavigation.Count);

                // Back / Forward navigation stack
                vm.Navigate("Dashboard");
                vm.Navigate("Game Boost Engine");
                vm.Navigate("Network Center");
                Assert.True(vm.CanGoBack);
                Assert.False(vm.CanGoForward);
                Assert.Contains("HYPERBOOSTX", vm.LocalizedBreadcrumb);

                vm.GoBackCommand.Execute(null);
                Assert.Equal("Game Boost Engine", vm.Title);
                Assert.True(vm.CanGoBack);
                Assert.True(vm.CanGoForward);

                vm.GoBackCommand.Execute(null);
                Assert.Equal("Dashboard", vm.Title);
                Assert.False(vm.CanGoBack);
                Assert.True(vm.CanGoForward);

                vm.GoForwardCommand.Execute(null);
                Assert.Equal("Game Boost Engine", vm.Title);

                // New branch clears forward stack
                vm.Navigate("Restore & Rollback");
                Assert.False(vm.CanGoForward);
                Assert.True(vm.CanGoBack);

                // Live locale switch updates Dashboard readiness subtitle and switcher
                vm.Navigate("Dashboard");
                vm.Language = "id-ID";
                Assert.Equal("Belum dinilai", vm.LiveScoreSubtitle);
                vm.Language = "en-US";
                Assert.Equal("Not scored", vm.LiveScoreSubtitle);
                Assert.Contains(vm.WorkspaceSubRoutes, r => r.Name == "Dashboard");
                Assert.Equal("Dashboard", vm.SelectedWorkspaceSubRoute?.Name);

                // Compact topbar responsive threshold (< 980px)
                vm.ApplyResponsiveWidth(780);
                Assert.True(vm.IsCompactTopbar);
                vm.ApplyResponsiveWidth(1360);
                Assert.False(vm.IsCompactTopbar);
            }
            finally { CleanupDir(root); }
        }, TimeSpan.FromSeconds(45));
    }

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void VisualDesignPassesWcagContrastRatiosAndDynamicNavBrush(string theme)
    {
        wpf.Invoke(() =>
        {
            global::HyperBoostX.App.App.SetTheme(theme);
            var r = Application.Current.Resources;
            Assert.True(r.Contains("NavActiveBackgroundBrush"));
            Assert.NotNull(r["NavActiveBackgroundBrush"]);

            var text = BrushColor(r, "TextBrush");
            var bg = BrushColor(r, "BackgroundBrush");
            var surface = BrushColor(r, "SurfaceBrush");
            var panel = BrushColor(r, "PanelBrush");
            var accent = BrushColor(r, "AccentBrush");
            var accentFg = BrushColor(r, "AccentForegroundBrush");

            Assert.True(ContrastRatio(text, bg) >= 4.5, $"{theme} Text/Background contrast too low: {ContrastRatio(text, bg):F2}");
            Assert.True(ContrastRatio(text, surface) >= 4.5, $"{theme} Text/Surface contrast too low: {ContrastRatio(text, surface):F2}");
            Assert.True(ContrastRatio(text, panel) >= 4.5, $"{theme} Text/Panel contrast too low: {ContrastRatio(text, panel):F2}");
            Assert.True(ContrastRatio(accentFg, accent) >= 3.8, $"{theme} AccentForeground/Accent contrast too low: {ContrastRatio(accentFg, accent):F2}");
            global::HyperBoostX.App.App.SetTheme("Dark");
        }, TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void ZeroDirectDataGridColumnHeaderBindingsRemainAcrossAllAppXamlFiles()
    {
        var appDir = Path.Combine(RepoRoot, "src", "HyperBoostX.App");
        var xamlFiles = Directory.GetFiles(appDir, "*.xaml");
        Assert.True(xamlFiles.Length >= 7);
        var offenders = new List<string>();
        foreach (var file in xamlFiles)
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"DataGrid\w+Column[^>]*Header=""\{Binding"))
                offenders.Add($"{Path.GetFileName(file)}: {m.Value}");
        }
        Assert.Empty(offenders);
    }

    [Fact]
    public void WindowBoundsHelperClampsOffScreenAndRejectsInvalidGeometry()
    {
        var screen = new Rect(0, 0, 1920, 1080);

        // Normal inside bounds
        Assert.True(WindowBoundsHelper.TryRestoreBounds(new WindowPosition(100, 80, 1280, 760, false), screen, 340, 520, out var normal, out var max1));
        Assert.Equal(new Rect(100, 80, 1280, 760), normal);
        Assert.False(max1);

        // Maximized preserves restore bounds & flag
        Assert.True(WindowBoundsHelper.TryRestoreBounds(new WindowPosition(120, 90, 1440, 900, true), screen, 340, 520, out var maxRect, out var max2));
        Assert.Equal(new Rect(120, 90, 1440, 900), maxRect);
        Assert.True(max2);

        // Partially off-screen / disconnected monitor gets clamped instead of silently lost
        Assert.True(WindowBoundsHelper.TryRestoreBounds(new WindowPosition(2400, -150, 1400, 900, false), screen, 340, 520, out var clamped, out _));
        Assert.Equal(520, clamped.Left);
        Assert.Equal(0, clamped.Top);
        Assert.Equal(1400, clamped.Width);
        Assert.Equal(900, clamped.Height);

        // Oversized window shrinks to virtual screen
        Assert.True(WindowBoundsHelper.TryRestoreBounds(new WindowPosition(0, 0, 3840, 2160, false), screen, 340, 520, out var shrunk, out _));
        Assert.Equal(new Rect(0, 0, 1920, 1080), shrunk);

        // Non-finite and undersized rects are rejected
        Assert.False(WindowBoundsHelper.TryRestoreBounds(new WindowPosition(double.NaN, 0, 1200, 800, false), screen, 340, 520, out _, out _));
        Assert.False(WindowBoundsHelper.TryRestoreBounds(new WindowPosition(0, double.PositiveInfinity, 1200, 800, false), screen, 340, 520, out _, out _));
        Assert.False(WindowBoundsHelper.TryRestoreBounds(new WindowPosition(0, 0, 200, 200, false), screen, 340, 520, out _, out _));
    }

    [Fact]
    public void UsabilityHidesRawActionIdsInBeginnerModeAndProtectsTechnicalTab()
    {
        wpf.Invoke(() =>
        {
            var root = NewTempRoot("usability");
            try
            {
                var rt = new Runtime(root);
                rt.Journal.Save(new Change
                {
                    ActionId = "application.snapshot.create",
                    Target = "Dashboard Baseline",
                    Status = "Verified",
                    Message = "ok"
                });
                var vm = new ShellViewModel(rt) { Mode = "Beginner" };
                vm.Navigate("One Click Boost");

                Assert.False(vm.Expert);
                Assert.DoesNotContain("application.snapshot.create", vm.CurrentRoutePrimaryActionIdDisplay);
                Assert.DoesNotContain(".", vm.CurrentRoutePrimaryActionIdDisplay);
                Assert.NotEmpty(vm.RecentRouteEvents);
                Assert.DoesNotContain("application.snapshot.create", vm.RecentRouteEvents[0].Title);

                // Technical tab blocked in Beginner mode
                vm.ActiveRouteTab = "Technical";
                Assert.False(vm.IsTechnicalTab);
                Assert.True(vm.IsWorkspaceTab);

                // Expert mode exposes technical ID and Technical tab
                vm.Mode = "Expert";
                Assert.True(vm.Expert);
                Assert.Contains(vm.CurrentRouteActionMeta.PrimaryActionId ?? "diagnostic-only", vm.CurrentRoutePrimaryActionIdDisplay);
                Assert.Contains("application.snapshot.create", vm.RecentRouteEvents[0].Title);
                vm.ActiveRouteTab = "Technical";
                Assert.True(vm.IsTechnicalTab);

                // MainWindow icon buttons have tooltips
                var mainXaml = File.ReadAllText(Path.Combine(RepoRoot, "src", "HyperBoostX.App", "MainWindow.xaml"));
                foreach (var id in new[] { "ToggleSidebarButton", "NavigateBackButton", "NavigateForwardButton", "LanguageSelection", "ThemeSelection", "TopbarSnapshotsButton", "TopbarSettingsButton", "FavoriteRouteButton" })
                {
                    var line = mainXaml.Split('\n').First(l => l.Contains($"AutomationId=\"{id}\""));
                    Assert.Contains("ToolTip=", line);
                }
                // Compact topbar Mode selector must fit "Beginner" on one line (>= 94px)
                Assert.Contains("Grid.Column=\"4\" ItemsSource=\"{Binding Modes}\"", mainXaml);
                var modeIdx = mainXaml.IndexOf("Grid.Column=\"4\" ItemsSource=\"{Binding Modes}\"", StringComparison.Ordinal);
                Assert.Contains("Value=\"94\"", mainXaml.Substring(modeIdx, 520));
                // RestoreHistoryGrid headers must expose localized UIA AutomationProperties.Name
                var restoreGridLine = mainXaml.Split('\n').First(l => l.Contains("AutomationId=\"RestoreHistoryGrid\""));
                Assert.Contains("AutomationProperties.Name\" Value=\"{Binding DataContext.Localization[Action]", restoreGridLine);
                Assert.Contains("AutomationProperties.Name\" Value=\"{Binding DataContext.Localization[Status]", restoreGridLine);
                Assert.Contains("AutomationProperties.Name\" Value=\"{Binding DataContext.Localization[Started]", restoreGridLine);
            }
            finally { CleanupDir(root); }
        }, TimeSpan.FromSeconds(45));
    }

    [Fact]
    public async Task FeedbackResponsivenessTaskbarProgressJournalSearchAnd100Reports()
    {
        var root = NewTempRoot("feedback");
        try
        {
            var rt = new Runtime(root);
            // Seed 100 reports for scalability test
            for (var i = 1; i <= 100; i++)
            {
                rt.Journal.SaveReport(new DiagnosticReport(
                    $"Bench-{i:D3}",
                    DateTimeOffset.UtcNow.AddMinutes(-i),
                    [new Fact("Metric", $"{i} ms", "Test")],
                    []));
            }
            rt.Journal.Save(new Change { ActionId = "dns.flush_cache", Target = "Ethernet", Status = "Verified", Message = "Flushed DNS" });
            rt.Journal.Save(new Change { ActionId = "windows.power.set_plan", Target = "Balanced", Status = "RolledBack", Message = "Restored plan" });

            // Local notification + secret redaction check (zero network)
            var fakeWebhook = "https://discord.com/api/webhooks/123456789012345678/abcdefghijklmnopqrstuvwxyz0123456789TOKEN";
            Assert.DoesNotContain("abcdefghijklmnopqrstuvwxyz0123456789TOKEN", ReportExport.Redact($"err={fakeWebhook}"));
            var status = await rt.Notifications.ReportAsync("Alert", "UIUX-DISK-WARN", false, CancellationToken.None, "Warning", $"leak={fakeWebhook}");
            Assert.Contains("disabled", status, StringComparison.OrdinalIgnoreCase);
            Assert.All(rt.Notifications.RedactedHistory, _ => { });
            Assert.DoesNotContain("abcdefghijklmnopqrstuvwxyz0123456789TOKEN", Json.Write(rt.Notifications.RedactedHistory));

            wpf.Invoke(() =>
            {
                var vm = new ShellViewModel(rt);

                // Taskbar progress & ReducedMotion behavior during Busy
                Assert.Equal(TaskbarItemProgressState.None, vm.TaskbarProgressState);
                Assert.False(vm.LoadingProgressIndeterminate);

                var busyTask = vm.RunAsync(async ct =>
                {
                    Assert.True(vm.Busy);
                    Assert.Equal(TaskbarItemProgressState.Indeterminate, vm.TaskbarProgressState);
                    Assert.True(vm.LoadingProgressIndeterminate);
                    vm.ReducedMotion = true;
                    Assert.False(vm.LoadingProgressIndeterminate);
                    vm.ReducedMotion = false;
                    await Task.Run(() => Thread.Sleep(15), ct);
                });
                var frame = new System.Windows.Threading.DispatcherFrame();
                busyTask.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                busyTask.GetAwaiter().GetResult();

                Assert.False(vm.Busy);
                Assert.Equal(TaskbarItemProgressState.None, vm.TaskbarProgressState);

                // Journal search on Restore & Rollback
                vm.Navigate("Restore & Rollback");
                Assert.Equal(2, vm.History.Count);
                vm.HistorySearch = "Ethernet";
                Assert.Single(vm.HistoryView.Cast<Change>());
                vm.HistorySearch = "";
                Assert.Equal(2, vm.HistoryView.Cast<Change>().Count());

                // 100 stored reports scalability & search
                vm.Navigate("Reports Center");
                Assert.Equal(100, vm.Reports.Count);
                vm.ReportSearch = "Bench-042";
                Assert.Single(vm.Reports);
                Assert.Equal("Bench-042", vm.Reports[0].Center);
                vm.ReportSearch = "";
                Assert.Equal(100, vm.Reports.Count);

                // Notification search
                vm.Navigate("Activity & Notifications");
                vm.NotificationSearch = "UIUX-DISK-WARN";
                Assert.Single(vm.NotificationHistoryView.Cast<NotificationEvent>());
                vm.ClearNotificationFiltersCommand.Execute(null);
            }, TimeSpan.FromSeconds(45));
        }
        finally { CleanupDir(root); }
    }

    [Fact]
    public void PortableModeResolvesIsolatedDataRootAndPersistsSettingsWithoutAppData()
    {
        var portableAppDir = NewTempRoot("portable-app");
        try
        {
            var expectedInstalled = Path.GetFullPath(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "HyperBoostX", "v3"));

            // Without marker -> standard installed LocalAppData path
            Assert.False(Runtime.IsPortableDirectory(portableAppDir));
            Assert.Equal(expectedInstalled, Runtime.ResolveDefaultDataRoot(null, portableAppDir));

            // With marker -> isolated <appDir>\PortableData
            File.WriteAllText(Path.Combine(portableAppDir, "portable.mode"), "portable");
            Assert.True(Runtime.IsPortableDirectory(portableAppDir));
            var resolved = Runtime.ResolveDefaultDataRoot(null, portableAppDir);
            Assert.Equal(Path.GetFullPath(Path.Combine(portableAppDir, "PortableData")), resolved);

            // Explicit --data-dir always overrides both
            var explicitDir = Path.Combine(portableAppDir, "custom-qa");
            Assert.Equal(Path.GetFullPath(explicitDir), Runtime.ResolveDefaultDataRoot(explicitDir, portableAppDir));

            // Settings persist cleanly inside isolated portable root
            var rt = new Runtime(resolved);
            rt.Journal.SetSetting("theme", "Light");
            Assert.True(File.Exists(Path.Combine(resolved, "hyperboostx.db")));
            Assert.Equal("Light", new Runtime(resolved).Journal.GetSetting("theme", "Dark"));
        }
        finally { CleanupDir(portableAppDir); }
    }
    [Fact]
    public void DashboardColumnsRespondToWindowWidthAndIgnoreInvalidSizes()
    {
        wpf.Invoke(() =>
        {
        var root = Path.Combine(Path.GetTempPath(), "hbx-layout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var vm = new ShellViewModel(new Runtime(root));
            vm.ApplyResponsiveWidth(1440);
            Assert.Equal(4, vm.DashboardMetricColumns);
            Assert.Equal(3, vm.DashboardQuickColumns);
            Assert.False(vm.IsCompactDashboard);
            vm.ApplyResponsiveWidth(780);
            Assert.Equal(2, vm.DashboardMetricColumns);
            Assert.Equal(2, vm.DashboardQuickColumns);
            Assert.True(vm.IsCompactDashboard);
            Assert.False(vm.IsMinimalTopbar);
            vm.ApplyResponsiveWidth(400);
            Assert.True(vm.IsMinimalTopbar);
            Assert.Equal(1, vm.DashboardMetricColumns);
            Assert.Equal(1, vm.DashboardQuickColumns);
            vm.ApplyResponsiveWidth(double.NaN);
            vm.ApplyResponsiveWidth(double.PositiveInfinity);
            Assert.Equal(1, vm.DashboardMetricColumns);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(root, true); } catch { }
        }
        }, TimeSpan.FromSeconds(45));
    }

    [Fact]
    public void SearchEmptyStateCommandPaletteLocalizedMatchNumericConvertersAndSyncErrorGuardWork()
    {
        // Safe numeric converters never throw on empty/invalid text and return Binding.DoNothing
        var intConv = new SafeIntConverter();
        var longConv = new SafeLongConverter();
        var dblConv = new SafeDoubleConverter();
        Assert.Equal(85, intConv.ConvertBack("85", typeof(int), null!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(System.Windows.Data.Binding.DoNothing, intConv.ConvertBack("abc", typeof(int), null!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(System.Windows.Data.Binding.DoNothing, intConv.ConvertBack("", typeof(int), null!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(120L, longConv.ConvertBack("120", typeof(long), null!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(System.Windows.Data.Binding.DoNothing, longConv.ConvertBack("xyz", typeof(long), null!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(22.5, dblConv.ConvertBack("22,5", typeof(double), null!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(System.Windows.Data.Binding.DoNothing, dblConv.ConvertBack("NaN", typeof(double), null!, System.Globalization.CultureInfo.InvariantCulture));

        wpf.Invoke(() =>
        {
            var root = NewTempRoot("ux-deep-fixes");
            try
            {
                var vm = new ShellViewModel(new Runtime(root)) { Language = "id-ID", Mode = "Beginner" };

                // Search empty state ("gaggag") and ClearSearchCommand recovery
                vm.Search = "gaggag";
                Assert.True(vm.HasSearchQuery);
                Assert.True(vm.HasNoSearchResults);
                Assert.Empty(vm.SidebarNavigation);
                Assert.False(vm.SelectFirstSearchResultCommand.CanExecute(null));

                vm.ClearSearchCommand.Execute(null);
                Assert.False(vm.HasSearchQuery);
                Assert.False(vm.HasNoSearchResults);
                Assert.Equal(8, vm.SidebarNavigation.Count);

                // Enter on search selects first matching route and clears search
                vm.Search = "Jaringan";
                Assert.False(vm.HasNoSearchResults);
                Assert.True(vm.SelectFirstSearchResultCommand.CanExecute(null));
                vm.SelectFirstSearchResultCommand.Execute(null);
                Assert.False(vm.HasSearchQuery);

                // Command Palette matches localized Indonesian titles and flags empty results
                vm.OpenCommandPaletteCommand.Execute(null);
                vm.CommandPaletteQuery = "Jaringan";
                Assert.False(vm.HasNoCommandPaletteResults);
                Assert.NotEmpty(vm.CommandPaletteResults);
                vm.CommandPaletteQuery = "gaggag";
                Assert.True(vm.HasNoCommandPaletteResults);
                Assert.Empty(vm.CommandPaletteResults);
                Assert.False(vm.ExecuteCommandPaletteSelectionCommand.CanExecute(null));
                vm.CloseCommandPaletteCommand.Execute(null);

                // Beginner mode hides raw dotted ActionId in initial workflow status & kebab ProviderId
                vm.Navigate("Dashboard");
                Assert.DoesNotContain("application.snapshot.create", vm.RouteWorkflowStatus);
                vm.Navigate("Windows Services");
                Assert.DoesNotContain("windowsserviceaction-systemmanagementproviders", vm.CurrentRouteProviderDisplay);
                Assert.Contains("UAC", vm.PrerequisiteSummary);

                // Synchronous Command exception guard prevents unhandled UI crash popup
                var throwingCmd = new Command(() => throw new InvalidOperationException("Simulated sync failure C:\\Users\\PrivateUser\\secret.txt"));
                throwingCmd.Execute(null);
                Assert.Contains("Simulated sync failure", vm.Status);
                Assert.DoesNotContain("PrivateUser", vm.Status);

                // Systemic dark/light theme styles & controls exist in App.xaml and MainWindow.xaml
                var appXaml = File.ReadAllText(Path.Combine(RepoRoot, "src", "HyperBoostX.App", "App.xaml"));
                foreach (var target in new[] { "TargetType=\"ListBox\"", "TargetType=\"ListBoxItem\"", "TargetType=\"PasswordBox\"", "TargetType=\"DataGridRow\"", "TargetType=\"DataGridCell\"", "TargetType=\"ToolTip\"", "TargetType=\"ContextMenu\"", "TargetType=\"MenuItem\"", "TargetType=\"Slider\"", "AvatarBackgroundBrush", "ModalBackdropBrush" })
                    Assert.Contains(target, appXaml);

                var mainXaml = File.ReadAllText(Path.Combine(RepoRoot, "src", "HyperBoostX.App", "MainWindow.xaml"));
                foreach (var marker in new[] { "ClearSearchButton", "SidebarEmptySearchState", "CloseCommandPaletteButton", "CommandPaletteEmptyText", "MainContentScrollViewer", "TargetType=\"Expander\"" })
                    Assert.Contains(marker, mainXaml);
            }
            finally { CleanupDir(root); }
        }, TimeSpan.FromSeconds(45));
    }
}
