using System.Net;
using System.Text;
using System.Text.Json;
using JJ.JewelCad.AI;
using JJ.JewelCad.AI.RhinoBridge;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Http;
using Microsoft.Extensions.Options;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

/// <summary>In-memory HTTP transport ONLY; never contacts an actual provider or Rhino.</summary>
public sealed class NativeAiProviderTests
{
    private static readonly Guid Design = Guid.Parse("e6f7528c-702d-4dbe-b9dc-40f98e45c221");
    [Fact] public async Task ConsentIsRequiredBeforeReadingSecretOrSending()
    {
        var secrets = new MemorySecrets(); var handler = new FakeHandler((_, _) => Task.FromResult(Response("{}")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(secrets, handler).ProposeAsync("test", "model", "brief", Design, false, default));
        Assert.Equal(0, secrets.Reads); Assert.Equal(0, handler.Calls);
    }
    [Fact] public async Task ModelMismatchDoesNotSend()
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(Response("{}")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(new MemorySecrets(), handler).ProposeAsync("test", "wrong", "brief", Design, true, default));
        Assert.Equal(0, handler.Calls);
    }
    [Fact] public async Task FakeAuthorizedResponseUsesBearerAndStrictSpecification()
    {
        var secrets = new MemorySecrets();
        var handler = new FakeHandler((request, _) => {
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("fake-test-key", request.Headers.Authorization?.Parameter);
            return Task.FromResult(Response(Chat(JewellerySpecificationJson.Serialize(Spec()))));
        });
        var spec = await Service(secrets, handler).ProposeAsync("test", "model", "brief", Design, true, default);
        Assert.Equal(Design, spec.DesignId); Assert.Equal(1, handler.Calls);
        Assert.NotNull(secrets.LastRead); Assert.All(secrets.LastRead!, b => Assert.Equal((byte)0, b));
    }
    [Theory] [InlineData(401)] [InlineData(403)] [InlineData(429)]
    public async Task FakeAuthenticationOrThrottleIsStructuredAndNotRetried(int status)
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent("not logged") }));
        var error = await Assert.ThrowsAsync<HttpApiException>(() => Service(new MemorySecrets(), handler).ProposeAsync("test", "model", "brief", Design, true, default));
        Assert.Equal(status, error.StatusCode); Assert.Equal(1, handler.Calls);
    }
    [Fact] public async Task FakeUnsafeOrMissingSchemaResponseRejects()
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(Response(Chat("{\"script\":\"arbitrary code\"}"))));
        await Assert.ThrowsAsync<JsonException>(() => Service(new MemorySecrets(), handler).ProposeAsync("test", "model", "brief", Design, true, default));
    }
    [Fact] public async Task CallerCancellationReachesFakeTransport()
    {
        var handler = new FakeHandler(async (_, token) => { await Task.Delay(Timeout.Infinite, token); return Response("{}"); });
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Service(new MemorySecrets(), handler).ProposeAsync("test", "model", "brief", Design, true, cancellation.Token));
    }
    [Fact] public async Task SingleServiceRejectsConcurrentPaidRequests()
    {
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new FakeHandler(async (_, token) => { entered.TrySetResult(true); await release.Task.WaitAsync(token); return Response(Chat(JewellerySpecificationJson.Serialize(Spec()))); });
        var service = Service(new MemorySecrets(), handler);
        var first = service.ProposeAsync("test", "model", "brief", Design, true, default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        try { await Assert.ThrowsAsync<InvalidOperationException>(() => service.ProposeAsync("test", "model", "second", Design, true, default)); }
        finally { release.TrySetResult(true); }
        Assert.Equal(Design, (await first).DesignId);
    }
    [Fact] public async Task OversizedFakeResponseIsRejectedBeforeSchemaRead()
    {
        using var transport = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[256_001]) }));
        using var bounded = new BoundedProviderResponseHandler { InnerHandler = transport };
        using var client = new HttpClient(bounded);
        await Assert.ThrowsAsync<InvalidDataException>(() => client.GetAsync("https://example.invalid/test"));
    }
    [Fact] public async Task FakeHttpTimeoutPropagatesWithoutSuccess()
    {
        var handler = new FakeHandler(async (_, token) => { await Task.Delay(Timeout.Infinite, token); return Response("{}"); });
        var secrets = new MemorySecrets();
        var service = new JewelleryProposalService(Options.Create(new AiProviderOptions { Providers = new List<AiProviderEndpointOptions> { new() {
            Id = "test", Model = "model", Enabled = true, Endpoint = "https://example.invalid/chat", SecretReference = "fake" } } }),
            secrets, new HttpJsonClientFactory(new TimeoutClientFactory(handler)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ProposeAsync("test", "model", "brief", Design, true, default));
    }
    private sealed class TimeoutClientFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        internal TimeoutClientFactory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient(string name) => new(_handler, false) { Timeout = TimeSpan.FromMilliseconds(50) };
    }
    private static JewelleryProposalService Service(ISecretStore secrets, HttpMessageHandler handler) => new(
        Options.Create(new AiProviderOptions { Providers = new List<AiProviderEndpointOptions> { new() {
            Id = "test", Model = "model", Enabled = true, Endpoint = "https://example.invalid/chat/completions", SecretReference = "fake" } } }),
        secrets, new HttpJsonClientFactory(new FakeClientFactory(handler)));
    private static HttpResponseMessage Response(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    private static string Chat(string content) => JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } });
    private static JewelleryDesignSpecification Spec() => new(1, Design, JewelleryDesignCategory.Ring, "Test oval ring", DesignMetal.YellowGold,
        0.75, 18, JewelleryProfileKind.Flat, 2, 1.8, 0, 8, 6, 4.2, 0, 0, 0, 12, 6, 0.8, 1.1, 2.4, 0.45, 0.25, 0.6, 0.3, 0.05,
        Array.Empty<string>(), Array.Empty<string>(), 0.8);
    private sealed class FakeClientFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        internal FakeClientFactory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient(string name) => new(_handler, false) { Timeout = TimeSpan.FromSeconds(5) };
    }
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;
        public int Calls { get; private set; }
        internal FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) => _send = send;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) { Calls++; return _send(request, cancellationToken); }
    }
    private sealed class MemorySecrets : ISecretStore
    {
        public int Reads { get; private set; }
        public byte[]? LastRead { get; private set; }
        public Task<byte[]?> ReadAsync(string key, CancellationToken cancellationToken) { Reads++; LastRead = Encoding.UTF8.GetBytes("fake-test-key"); return Task.FromResult<byte[]?>(LastRead); }
        public Task SaveAsync(string key, ReadOnlyMemory<byte> secret, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task DeleteAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
