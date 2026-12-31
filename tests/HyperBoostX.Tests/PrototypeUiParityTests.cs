using System.IO;
using System.Windows;
using HyperBoostX.App;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

[Collection("WpfSta")]
public sealed class PrototypeUiParityTests(WpfApplicationFixture wpf)
{
    [Fact]
    public void All73RoutesPopulateCapabilityCardsValidSwitcherAndAlignedSidebarSelection()
    {
        wpf.Invoke(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), "hbx-proto-parity-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var vm = new ShellViewModel(new Runtime(root));
                Assert.False(vm.ShowAllFeatures);
                Assert.Equal(8, vm.SidebarNavigation.Count);
                Assert.Equal(new GridLength(256), vm.SidebarWidth);

                foreach (var page in ShellViewModel.AllNavigation)
                {
                    vm.Navigate(page.Name);
                    var contract = FeatureContractRegistry.For(page.Name);

                    Assert.Equal(contract.Subfeatures.Count, vm.RouteCapabilityCards.Count);
                    Assert.All(vm.RouteCapabilityCards, card =>
                    {
                        Assert.False(string.IsNullOrWhiteSpace(card.Title));
                        Assert.False(string.IsNullOrWhiteSpace(card.Provider));
                        Assert.False(string.IsNullOrWhiteSpace(card.BadgeText));
                    });

                    Assert.NotNull(vm.SelectedWorkspaceSubRoute);
                    Assert.Equal(page.Name, vm.SelectedWorkspaceSubRoute!.Name);
                    Assert.Contains(vm.WorkspaceSubRoutes, r => r.Name == page.Name);

                    Assert.NotNull(vm.SidebarSelectedRoute);
                    var expectedWs = vm.ActiveWorkspace == "Optimize"
                        ? FeatureContractRegistry.WorkspaceFor("One Click Boost")
                        : vm.ActiveWorkspace;
                    Assert.Equal(
                        expectedWs,
                        FeatureContractRegistry.WorkspaceFor(vm.SidebarSelectedRoute!.Name));

                    if (page.Name == "Dashboard")
                    {
                        Assert.True(vm.IsDashboard);
                        Assert.False(vm.IsNotDashboard);
                        Assert.False(vm.ShowRightContextRail);
                        Assert.False(vm.ShowBottomContextRail);
                    }
                    else
                    {
                        Assert.True(vm.IsNotDashboard);
                        Assert.Equal(!vm.IsNarrowLayout, vm.ShowRightContextRail);
                        Assert.Equal(vm.IsNarrowLayout, vm.ShowBottomContextRail);
                    }
                }

                // Search must not falsely pre-select another route in the same workspace
                vm.Navigate("Smart Scan");
                vm.Search = "One Click Boost";
                Assert.Null(vm.SidebarSelectedRoute);
                vm.SidebarSelectedRoute = vm.SidebarNavigation.Single();
                Assert.Equal("One Click Boost", vm.Title);
                vm.Search = "";

                // Invoke capability card safely on a representative diagnostic route & mutation route
                vm.Navigate("Smart Scan");
                Assert.NotEmpty(vm.RouteCapabilityCards);
                Assert.True(vm.InvokeCapabilityCardCommand.CanExecute(vm.RouteCapabilityCards[0]));
                vm.InvokeCapabilityCardCommand.Execute(vm.RouteCapabilityCards[0]);
                Assert.False(string.IsNullOrWhiteSpace(vm.Status));

                // Toggle responsive width switches right rail <-> bottom rail cleanly
                vm.Navigate("Game Boost Engine");
                vm.ApplyResponsiveWidth(780);
                Assert.True(vm.IsNarrowLayout);
                Assert.False(vm.ShowRightContextRail);
                Assert.True(vm.ShowBottomContextRail);
                vm.ApplyResponsiveWidth(1440);
                Assert.False(vm.IsNarrowLayout);
                Assert.True(vm.ShowRightContextRail);
                Assert.False(vm.ShowBottomContextRail);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }, TimeSpan.FromSeconds(60));
    }

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void SetThemePopulatesAllPrototypeBrushResources(string theme)
    {
        wpf.Invoke(() =>
        {
            string[] expectedKeys =
            [
                "BackgroundBrush", "Background2Brush", "SidebarBrush", "SurfaceBrush",
                "PanelBrush", "Surface3Brush", "BorderBrush", "Border2Brush",
                "TextBrush", "SubTextBrush", "MutedBrush", "AccentBrush",
                "AccentForegroundBrush", "AccentSurfaceBrush", "AccentSoftBrush",
                "HeroBorderBrush", "BlueBrush", "CyanBrush", "GoodBrush",
                "WarningBrush", "DangerBrush", "SafetyCardBackgroundBrush", "SafetyCardBorderBrush",
                "HeroBackgroundBrush", "NavActiveBackgroundBrush"
            ];

            global::HyperBoostX.App.App.SetTheme(theme);
            var resources = Application.Current.Resources;
            foreach (var key in expectedKeys)
            {
                Assert.True(resources.Contains(key), $"Missing theme brush resource '{key}' for theme '{theme}'.");
                Assert.NotNull(resources[key]);
            }
            // Restore Dark default
            global::HyperBoostX.App.App.SetTheme("Dark");
        }, TimeSpan.FromSeconds(30));
    }
}
