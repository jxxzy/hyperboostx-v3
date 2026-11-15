using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class IntegrationProviderTests:IDisposable
{
    private readonly string _root=Path.Combine(Path.GetTempPath(),"HyperBoostX-tests",Guid.NewGuid().ToString("N"));
    private DocumentStore Store=>new(new Journal(_root,new WindowsProtector()),new WindowsProtector());
    private sealed class Handler(Func<HttpRequestMessage,Task<HttpResponseMessage>> respond):HttpMessageHandler
    {public int Calls;protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){Calls++;return respond(request);}}
    private static HttpResponseMessage Response(string text,HttpStatusCode status=HttpStatusCode.OK)=>new(status){Content=new StringContent(text,Encoding.UTF8,"application/json")};
    [Fact]public async Task ModelsComeFromProviderAndCredentialIsOnlyInHeader()
    {
        var handler=new Handler(request=>
        {
            Assert.Equal("https://integrate.api.nvidia.com/v1/models",request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer",request.Headers.Authorization?.Scheme);Assert.Equal("fixture-key",request.Headers.Authorization?.Parameter);
            Assert.Null(request.Content);return Task.FromResult(Response("{\"data\":[{\"id\":\"provider/actual-model\"}]}"));
        });using var client=new HttpClient(handler);var provider=new NvidiaProvider(client);
        Assert.Equal("provider/actual-model",(await provider.ModelsAsync(NvidiaProvider.DefaultEndpoint,"fixture-key",default)).Single());
    }
    [Fact]public async Task AiCannotInjectAnUnregisteredActionAndEchoedSecretIsRedacted()
    {
        var handler=new Handler(async request=>
        {
            var body=await request.Content!.ReadAsStringAsync();Assert.DoesNotContain("fixture-key",body);
            var response=new{choices=new[]{new{message=new{content=Json.Write(new{explanation="fixture-key should never leak",action_ids=new[]{"safe.action","shell.arbitrary"}})}}}};
            return Response(Json.Write(response));
        });using var client=new HttpClient(handler);var provider=new NvidiaProvider(client);
        var advice=await provider.AdviseAsync(NvidiaProvider.DefaultEndpoint,"fixture-key","actual/model","report",[new("safe.action","Safe","Optimize","","User","Low","None","test")],default);
        Assert.Equal("safe.action",advice.ActionIds.Single());Assert.DoesNotContain("fixture-key",advice.Explanation);
    }
    [Theory][InlineData(401)][InlineData(429)][InlineData(500)][InlineData(302)]
    public async Task ProviderErrorsNeverBecomeSuccessOrExposeResponseBody(int code)
    {
        var handler=new Handler(_=>Task.FromResult(Response("secret provider body",(HttpStatusCode)code)));using var client=new HttpClient(handler);
        var error=await Assert.ThrowsAsync<HbxException>(()=>new NvidiaProvider(client).ModelsAsync(NvidiaProvider.DefaultEndpoint,"fixture-key",default));
        Assert.DoesNotContain("secret provider body",error.Message);Assert.Contains(code.ToString(),error.Message);Assert.Equal(1,handler.Calls);
    }
    [Fact]public async Task EmptyChatResponseDoesNotPassConnectionTest()
    {
        using var client=new HttpClient(new Handler(_=>Task.FromResult(Response("{\"choices\":[{\"message\":{\"content\":\"\"}}]}"))));
        await Assert.ThrowsAsync<HbxException>(()=>new NvidiaProvider(client).AdviseAsync(NvidiaProvider.DefaultEndpoint,"fixture-key","model","test",[],default));
    }
    [Theory][InlineData("http://example.com/v1")][InlineData("https://user:password@example.com/v1")][InlineData("https://example.com/v1?key=secret")]
    public void UnsafeProviderEndpointsAreRejected(string endpoint)=>Assert.Throws<HbxException>(()=>NvidiaProvider.ValidateEndpoint(endpoint));
    [Theory][InlineData("https://evil.example/api/webhooks/123/token")][InlineData("http://discord.com/api/webhooks/123/token")][InlineData("https://discord.com.evil.example/api/webhooks/123/token")]
    public void WebhookCannotTargetArbitraryDestinations(string webhook)=>Assert.Throws<HbxException>(()=>Notifications.ValidateWebhook(webhook));
    [Fact]public async Task DisabledNotificationsNeverMakeNetworkRequests()
    {
        var handler=new Handler(_=>throw new Exception("Network must not be called"));using var client=new HttpClient(handler);
        var notifier=new Notifications(Store,client);Assert.Contains("disabled",await notifier.ReportAsync("Test","HBX-TEST",true,default));Assert.Equal(0,handler.Calls);Assert.Single(notifier.History);
    }
    [Fact]public async Task NotificationsSuppressMentionsAndEnforceLocalRateLimit()
    {
        var store=Store;store.Update("integration-secrets",new IntegrationSecrets(),s=>s with{DiscordWebhook="https://discord.com/api/webhooks/123456/fixture_token"});
        var handler=new Handler(async request=>
        {
            var body=await request.Content!.ReadAsStringAsync();Assert.Contains("allowed_mentions",body);Assert.DoesNotContain("fixture_token",body);Assert.DoesNotContain("@everyone",body);
            return Response("",HttpStatusCode.NoContent);
        });using var client=new HttpClient(handler);var notifier=new Notifications(store,client);notifier.SetEnabled(true);
        Assert.Equal("Delivered",await notifier.ReportAsync("@everyone","HBX-TEST",true,default));
        var restartedNotifier=new Notifications(Store,client);
        Assert.Contains("rate limited",await restartedNotifier.ReportAsync("Test","HBX-TEST",true,default));Assert.Equal(1,handler.Calls);
    }
    [Fact]public async Task WebhookConnectionErrorsAreActionableAndNeverEchoSecrets()
    {
        var store=Store;store.Update("integration-secrets",new IntegrationSecrets(),s=>s with{DiscordWebhook="https://discord.com/api/webhooks/123456/fixture_token"});
        var handler=new Handler(_=>throw new HttpRequestException("fixture_token leaked"));using var client=new HttpClient(handler);
        var notifier=new Notifications(store,client);notifier.SetEnabled(true);
        var result=await notifier.ReportAsync("Test","HBX-TEST",true,default);
        Assert.Contains("connection error",result);Assert.Contains(nameof(HttpRequestException),result);
        Assert.DoesNotContain("fixture_token",result);Assert.Equal(result,notifier.History.Single().Delivery);
    }
    [Fact]public async Task ProviderLongRateLimitFallsBackLocallyWithoutRetryStorm()
    {
        var store=Store;store.Update("integration-secrets",new IntegrationSecrets(),s=>s with{DiscordWebhook="https://discord.com/api/webhooks/123456/fixture_token"});
        var handler=new Handler(_=>{var response=Response("",HttpStatusCode.TooManyRequests);response.Headers.RetryAfter=new RetryConditionHeaderValue(TimeSpan.FromSeconds(120));return Task.FromResult(response);});
        using var client=new HttpClient(handler);var notifier=new Notifications(store,client);notifier.SetEnabled(true);
        Assert.Contains("provider rate limited",await notifier.ReportAsync("Test","HBX-TEST",true,default));Assert.Equal(1,handler.Calls);Assert.Single(notifier.History);
    }
    public void Dispose()
    {
        var allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"HyperBoostX-tests"))+Path.DirectorySeparatorChar;
        if(Path.GetFullPath(_root).StartsWith(allowed,StringComparison.OrdinalIgnoreCase)&&Directory.Exists(_root))Directory.Delete(_root,true);
    }
}
