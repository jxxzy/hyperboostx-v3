using HyperBoostX.Core;
using HyperBoostX.Windows;
using Microsoft.Win32;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class RegistryActionRollbackTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(-1)]
    public async Task RestoresOriginalDwordOutsideBooleanRange(int original)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19045)) return;
        var path = @"Software\HyperBoostX\Tests\" + Guid.NewGuid().ToString("N");
        using var key = Registry.CurrentUser.CreateSubKey(path, true);
        try
        {
            key.SetValue("Preference", original, RegistryValueKind.DWord);
            var action = new RegistryAction("test.preference", "Test", "Test", path, "Preference", 0, "Test");
            var before = await action.ReadAsync("", CancellationToken.None);
            await action.WriteAsync("", action.Desired("", before), CancellationToken.None);
            Assert.Equal(0, key.GetValue("Preference"));
            await action.WriteAsync("", before, CancellationToken.None);
            Assert.Equal(original, key.GetValue("Preference"));
            Assert.Equal(before, await action.ReadAsync("", CancellationToken.None));
        }
        finally
        {
            key.Close();
            Registry.CurrentUser.DeleteSubKeyTree(path, false);
        }
    }

    [Fact]
    public async Task RejectsMalformedDwordState()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19045)) return;
        var action = new RegistryAction("test.preference", "Test", "Test", @"Software\HyperBoostX\Tests", "Preference", 0, "Test");
        await Assert.ThrowsAsync<HbxException>(() => action.WriteAsync("", new State(true, "DWord", "invalid"), CancellationToken.None));
    }
}
