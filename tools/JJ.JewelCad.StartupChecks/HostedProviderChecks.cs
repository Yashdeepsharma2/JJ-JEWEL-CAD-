using System.Net;
using System.Text.Json;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Http;

internal static class HostedProviderChecks
{
    public static async Task RunAsync()
    {
        var claude = Provider(AiProviderWireProtocol.Claude, "https://api.anthropic.com/v1/messages");
        using (var request = AiProviderWireProtocol.Create(claude, "test-only", "rules", "brief"))
        {
            if (request.Headers.Authorization?.Scheme != "Bearer" || request.Headers.GetValues("anthropic-version").Single() != "2026-10-21")
                throw new Exception("Incorrect Claude auth/version placement.");
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            if (body.RootElement.GetProperty("system").GetString() != "rules" || body.RootElement.GetProperty("max_tokens").GetInt32() != 4096)
                throw new Exception("Claude native payload is not a messages request.");
        }
        await Response(claude, "{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"text\",\"text\":\"{}\"}]}", true);
        await Response(claude, "{\"stop_reason\":\"max_tokens\",\"content\":[]}", false);
        await Response(claude, "{\"stop_reason\":\"tool_use\",\"content\":[]}", false);
        await Response(claude, "{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"thinking\",\"thinking\":\"not a proposal\"}]}", false);
        var deep = Provider(AiProviderWireProtocol.DeepSeek, "https://api.deepseek.com/v1/chat/completions");
        var grok = Provider(AiProviderWireProtocol.Grok, "https://api.x.ai/v1/chat/completions");
        const string chat = "{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"content\":\"{}\",\"reasoning_content\":\"not geometry\"}}]}";
        await Response(deep, chat, true);
        await Response(grok, chat, true);
        await Response(grok, chat.Replace("\"finish_reason\":\"stop\"", "\"finish_reason\":\"length\",\"finish_reason\":\"stop\""), false);
        await Response(grok, chat.Replace("\"content\":\"{}\"", "\"content\":null,\"content\":\"{}\""), false);
        await Response(deep, "{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"content\":null,\"reasoning_content\":\"{}\"}}]}", false);
        await Response(grok, "{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"content\":\"{}\",\"tool_calls\":[{}]}}]}", false);
        var router = Provider(AiProviderWireProtocol.OpenRouter, "https://openrouter.ai/api/v1/chat/completions");
        Refuse(() => AiProviderWireProtocol.ValidateEndpoint(router));
        router.PinnedProvider = "reviewed-upstream";
        using (var request = AiProviderWireProtocol.Create(router, "test-only", "rules", "brief"))
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            var routing = body.RootElement.GetProperty("provider");
            if (routing.GetProperty("allow_fallbacks").GetBoolean() || routing.GetProperty("order")[0].GetString() != router.PinnedProvider ||
                !routing.GetProperty("zdr").GetBoolean() || routing.GetProperty("data_collection").GetString() != "deny")
                throw new Exception("Silent or unpinned upstream routing allowed.");
        }
        await Response(router, chat, true);
        var cf = Provider(AiProviderWireProtocol.Cloudflare,
            "https://api.cloudflare.com/client/v4/accounts/" + new string('a', 32) + "/ai/run/@cf/fixture/model");
        cf.AccountId = new string('a', 32); cf.Model = "@cf/fixture/model";
        await Response(cf, "{\"success\":true,\"errors\":[],\"result\":{\"response\":\"{}\"}}", true);
        await Response(cf, "{\"success\":false,\"errors\":[{\"message\":\"private upstream detail\"}]}", false);
        await Response(cf, "{\"success\":true,\"result\":{\"response\":\"{}\",\"tool_calls\":[{}]}}", false);
        using (var request = AiProviderWireProtocol.Create(cf, "test-only", "rules", "brief"))
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            if (body.RootElement.TryGetProperty("model", out _) || body.RootElement.GetProperty("messages").GetArrayLength() != 2)
                throw new Exception("Workers AI run must use model URL, not an invented body wrapper.");
        }
        foreach (var provider in new[] { claude, deep, grok, router, cf })
            foreach (var status in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.TooManyRequests, HttpStatusCode.ServiceUnavailable })
                await Response(provider, "private-upstream-error", false, status);
        cf.AccountId = "wrong"; Refuse(() => AiProviderWireProtocol.ValidateEndpoint(cf));
        foreach (var provider in new[] { claude, deep, grok, router })
        {
            provider.Endpoint = "https://unreviewed.example/v1/messages";
            Refuse(() => AiProviderWireProtocol.ValidateEndpoint(provider));
        }
        Console.WriteLine("PASS: Claude/DeepSeek/xAI/OpenRouter/Workers AI production adapters; complete text, refusal/tool/thinking handling, official-host/path guards, pinned/no-fallback routing and account binding. Mock HTTP only.");
    }

    private static AiProviderEndpointOptions Provider(string protocol, string endpoint) => new() { WireProtocol = protocol, Endpoint = endpoint, Model = "fixture" };
    private static void Refuse(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new Exception("Unsafe provider configuration accepted.");
    }
    private static async Task Response(AiProviderEndpointOptions provider, string body, bool accepted, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var http = new HttpJsonClient(new HttpClient(new Handler(body, status)));
        using var request = AiProviderWireProtocol.Create(provider, "test-only", "rules", "brief");
        try
        {
            var text = await AiProviderWireProtocol.SendTextAsync(http, request, provider, 100, CancellationToken.None);
            if (!accepted || text != "{}") throw new Exception("Unexpected hosted-provider response adopted.");
        }
        catch (InvalidDataException) when (!accepted) { }
        catch (HttpApiException error) when (!accepted && error.StatusCode == (int)status)
        {
            if (error.Message.Contains("private-upstream-error", StringComparison.Ordinal)) throw;
        }
    }
    private sealed class Handler(string body, HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
