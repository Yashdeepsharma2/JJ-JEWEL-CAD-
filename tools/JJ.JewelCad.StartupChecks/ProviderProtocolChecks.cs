using System.Net;
using System.Text.Json;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Http;

internal static class ProviderProtocolChecks
{
    public static async Task RunAsync()
    {
        var open = new AiProviderEndpointOptions { Endpoint = "https://api.openai.com/v1/chat/completions", Model = "fixture" };
        using (var request = AiProviderWireProtocol.Create(open, "test-only-not-a-key", "rules", "brief"))
        {
            if (request.Headers.Authorization?.Scheme != "Bearer" || request.RequestUri!.Query != "") throw new Exception("Wrong authentication placement.");
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            if (json.RootElement.GetProperty("messages").GetArrayLength() != 2) throw new Exception("Missing messages.");
        }
        foreach (var endpoint in new[] { "http://api.openai.com/v1", "https://user:secret@api.openai.com/v1", "https://api.openai.com/v1?key=secret", "https://api.openai.com/v1#fragment", "https://localhost/v1" })
        {
            var bad = new AiProviderEndpointOptions { Endpoint = endpoint, Model = "fixture" };
            try { AiProviderWireProtocol.ValidateEndpoint(bad); throw new Exception("Unsafe endpoint accepted."); }
            catch (ArgumentException) { }
        }
        var gemini = new AiProviderEndpointOptions { WireProtocol = AiProviderWireProtocol.Gemini, Endpoint = "https://generativelanguage.googleapis.com/v1beta/models/fixture:generateContent", Model = "fixture" };
        using (var request = AiProviderWireProtocol.Create(gemini, "test-only-not-a-key", "rules", "brief"))
        {
            if (request.Headers.Authorization is not null || !request.Headers.Contains("x-goog-api-key")) throw new Exception("Wrong Gemini auth.");
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            if (body.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString() != "brief") throw new Exception("Wrong Gemini text path.");
        }
        await Response(open, "{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"content\":\"{}\"}}]}", true);
        await Response(open, "{\"choices\":[{\"finish_reason\":\"length\",\"message\":{\"content\":\"{}\"}}]}", false);
        await Response(gemini, "{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"text\":\"{}\"}]}}]}", true);
        await Response(gemini, "{\"promptFeedback\":{\"blockReason\":\"SAFETY\"}}", false);
        await Response(gemini, "{\"candidates\":[{\"finishReason\":\"MAX_TOKENS\"}]}", false);
        await Response(gemini, "{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"functionCall\":{}}]}}]}", false);
        await Response(open, "not-json", false);
        await Response(open, new string('x', 6 * 1024 * 1024 + 1), false);
        await Response(open, "{\"choices\":[{\"message\":{\"content\":\"{}\"}}]}", false);
        var unknown = new JJ.JewelCad.Domain.AiModelDescriptor("fixture", "provider", "fixture", null, false);
        if (unknown.MaximumInputTokens is not null || unknown.SupportsStructuredOutput)
            throw new Exception("Unknown capability metadata was invented.");
        var rate = new Handler(HttpStatusCode.TooManyRequests, "secret-provider-body");
        using (var client = new HttpJsonClient(new HttpClient(rate)))
        using (var request = AiProviderWireProtocol.Create(open, "fixture", "rules", "brief"))
        {
            try { await AiProviderWireProtocol.SendTextAsync(client, request, open, 100, CancellationToken.None); throw new Exception("Rate limit accepted."); }
            catch (HttpApiException error) { if (error.StatusCode != 429 || error.Message.Contains("secret-provider-body") || rate.Count != 1) throw; }
        }
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        using (var client = new HttpJsonClient(new HttpClient(new Handler(HttpStatusCode.OK, "{}"))))
        using (var request = AiProviderWireProtocol.Create(open, "fixture", "rules", "brief"))
        {
            try { await AiProviderWireProtocol.SendTextAsync(client, request, open, 100, canceled.Token); throw new Exception("Canceled request ran."); }
            catch (OperationCanceledException) { }
        }
        Console.WriteLine("PASS: OpenAI/Gemini production wire adapters, endpoint/auth guards, malformed/blocked/truncated/tool responses, 429 no-retry and cancellation. Mock HTTP only.");
    }
    private static async Task Response(AiProviderEndpointOptions provider, string body, bool accepted)
    {
        using var client = new HttpJsonClient(new HttpClient(new Handler(HttpStatusCode.OK, body)));
        using var request = AiProviderWireProtocol.Create(provider, "fixture", "rules", "brief");
        try
        {
            var text = await AiProviderWireProtocol.SendTextAsync(client, request, provider, 100, CancellationToken.None);
            if (!accepted || text != "{}") throw new Exception("Unexpected provider content accepted.");
        }
        catch (InvalidDataException) when (!accepted) { }
    }
    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Count { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Count++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
