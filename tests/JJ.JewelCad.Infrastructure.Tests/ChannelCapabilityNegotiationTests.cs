using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Contracts;
using Xunit;
namespace JJ.JewelCad.Infrastructure.Tests;
public sealed class ChannelCapabilityNegotiationTests
{
    private static IpcHelloRequest Hello(IReadOnlyList<string>? features=null)=>new("hello","correlation","client-nonce",new IpcProtocolVersionRange(1,1,0,16),features);
    private static IpcHelloResponse Negotiate(IpcHelloRequest request,IReadOnlyList<string>? supported=null)=>IpcProtocolNegotiator.Negotiate(request,1,16,"session","server-nonce",supported);
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    [Fact]public void NewHostNewClientAgree(){var h=Negotiate(Hello(new[]{IpcFeatureCapabilities.ExplicitChannelCount}),new[]{IpcFeatureCapabilities.ExplicitChannelCount});Assert.True(IpcFeatureCapabilities.SupportsExplicitChannelCount(h));}
    [Fact]public void LegacyResponseHasNoFeature(){var h=Negotiate(Hello(new[]{IpcFeatureCapabilities.ExplicitChannelCount}));Assert.False(IpcFeatureCapabilities.SupportsExplicitChannelCount(h));}
    [Fact]public void OldClientReceivesNoExtraField(){var h=Negotiate(Hello(),new[]{IpcFeatureCapabilities.ExplicitChannelCount});Assert.Null(h.Capabilities);Assert.DoesNotContain("capabilities",JsonSerializer.Serialize(h,Json));}
    [Fact]public void NonChannelHelloRetainsLegacyShape()=>Assert.DoesNotContain("requestedCapabilities",JsonSerializer.Serialize(Hello(),Json));
    [Fact]public void UnknownFeatureNotAdvertised(){var h=Negotiate(Hello(new[]{"unknown.v1"}),new[]{IpcFeatureCapabilities.ExplicitChannelCount});Assert.Empty(h.Capabilities!);}
    [Fact]public void CapabilitiesCannotLeakFromAnotherConnection(){var enabled=Negotiate(Hello(new[]{IpcFeatureCapabilities.ExplicitChannelCount}),new[]{IpcFeatureCapabilities.ExplicitChannelCount});Assert.True(IpcFeatureCapabilities.SupportsExplicitChannelCount(enabled));Assert.False(IpcFeatureCapabilities.SupportsExplicitChannelCount(Negotiate(Hello())));}
    [Fact]public void DuplicateRequestsRefused()=>Assert.Throws<ArgumentException>(()=>Hello(new[]{"x","x"}));
    [Fact]public void OversizedCapabilityRefused()=>Assert.Throws<ArgumentException>(()=>Hello(new[]{new string('a',101)}));
    [Fact]public void ControlCharactersRefused()=>Assert.Throws<ArgumentException>(()=>Hello(new[]{"bad\nfeature"}));
    [Fact]public void BoundedFeatureCount()=>Assert.Throws<ArgumentException>(()=>Hello(Enumerable.Range(0,17).Select(i=>"feature"+i).ToArray()));
    [Fact]public void ListsAreCopied(){var f=new[]{IpcFeatureCapabilities.ExplicitChannelCount};var hello=Hello(f);f[0]="changed";Assert.Equal(IpcFeatureCapabilities.ExplicitChannelCount,Assert.Single(hello.RequestedCapabilities!));}
    [Fact]public void RequestResponseStrictJsonRoundTrip(){var request=JsonSerializer.Deserialize<IpcHelloRequest>(JsonSerializer.Serialize(Hello(new[]{IpcFeatureCapabilities.ExplicitChannelCount}),Json),Json)!;Assert.Null(request.Validate());var response=Negotiate(request,new[]{IpcFeatureCapabilities.ExplicitChannelCount});var read=JsonSerializer.Deserialize<IpcHelloResponse>(JsonSerializer.Serialize(response,Json),Json)!;Assert.True(IpcFeatureCapabilities.SupportsExplicitChannelCount(read));}
    [Fact]public void FailedHelloCannotAdvertiseCapability(){var response=new IpcHelloResponse("hello","correlation",false,null,0,0,null,new ServiceError("failure","rejected"),new[]{IpcFeatureCapabilities.ExplicitChannelCount});Assert.NotNull(response.Validate());Assert.False(IpcFeatureCapabilities.SupportsExplicitChannelCount(response));}
    [Fact]public void DocumentQueriesDoNotRequireChannelFeature()=>Assert.False(IpcFeatureCapabilities.RequiresExplicitChannelCount(RhinoIpcOperations.DocumentSnapshotGet,RhinoToolRequest.ForDocumentSnapshot()));
    [Fact]public void PreSettingProtocolCannotClaimChannelSemantics(){var h=new IpcHelloResponse("hello","correlation",true,"session",1,0,"nonce",capabilities:new[]{IpcFeatureCapabilities.ExplicitChannelCount});Assert.False(IpcFeatureCapabilities.SupportsExplicitChannelCount(h));}
}
