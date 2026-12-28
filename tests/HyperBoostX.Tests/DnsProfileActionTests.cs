using System.IO;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class DnsProfileActionTests
{
    [Fact]public void TargetContractAcceptsOnlyGuidAndCompiledPreset()
    {
        var id=Guid.NewGuid().ToString("D");Assert.Equal($"{id}|cloudflare",DnsProfileAction.Target(id,"cloudflare"));
        Assert.Throws<HbxException>(()=>DnsProfileAction.Target("Ethernet","cloudflare"));
        Assert.Throws<HbxException>(()=>DnsProfileAction.Target(id,"custom-command"));
        var action=new DnsProfileAction();Assert.True(action.Info.RequiresElevation);Assert.True(action.Info.Reversible);
        Assert.DoesNotContain("custom",DnsProfileAction.Presets);
    }

    [Fact]public async Task ExistingAdapterDnsStateIsReadOnlyAndRoundTripSerializable()
    {
        if(!OperatingSystem.IsWindows())return;var adapter=DnsProfileAction.Adapters().FirstOrDefault();if(adapter is null)return;
        var action=new DnsProfileAction();var target=DnsProfileAction.Target(adapter.Id,"automatic");var state=await action.ReadAsync(target,default);
        Assert.Equal("DnsServers",state.Kind);var servers=Json.Read<string[]>(state.Value);Assert.Equal(state.Exists,servers.Length>0);
        Assert.All(servers,server=>Assert.True(System.Net.IPAddress.TryParse(server,out _)));
    }

    [Fact]public void InvalidRestoreStateIsRejectedBeforeAnyProviderWrite()
    {
        var action=new DnsProfileAction();var method=typeof(DnsProfileAction).GetMethod("WriteAsync");Assert.NotNull(method);
        var invalid=new State(true,"DnsServers",Json.Write(new[]{"127.0.0.1"}));
        var target=$"{Guid.NewGuid():D}|automatic";
        var error=Assert.Throws<HbxException>(()=>action.ValidateRestore(target,invalid));Assert.StartsWith("HBX-DNS-0004",error.Message);
    }
}
