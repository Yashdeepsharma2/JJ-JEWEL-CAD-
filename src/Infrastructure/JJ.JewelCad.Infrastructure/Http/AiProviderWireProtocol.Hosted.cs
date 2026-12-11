using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using JJ.JewelCad.Infrastructure.Configuration;

namespace JJ.JewelCad.Infrastructure.Http;

public static partial class AiProviderWireProtocol
{
    public const string HuggingFace = "HuggingFaceChat";
    public const string Claude = "AnthropicMessages";
    public const string DeepSeek = "DeepSeekChat";
    public const string Grok = "XaiChat";
    public const string OpenRouter = "OpenRouterChat";
    public const string Cloudflare = "CloudflareWorkersAi";
    private static readonly string[] SupportedProtocols = { OpenAiChat, Gemini, Claude, DeepSeek, Grok, OpenRouter, Cloudflare, HuggingFace };

    private static bool IsChatCompatible(string protocol) => protocol is OpenAiChat or DeepSeek or Grok or OpenRouter or HuggingFace;

    private static void ValidateHostedEndpoint(AiProviderEndpointOptions provider, Uri endpoint)
    {
        if (provider.StreamTextResponses && provider.WireProtocol != OpenAiChat)
            throw new ArgumentException("Streaming is qualified only for explicitly selected generic OpenAI chat endpoints; no protocol fallback.");
        if (provider.MaximumOutputTokens is < 1 or > 65536)
            throw new ArgumentException("Output token request budget must be in [1,65536]; model-specific support must be reviewed separately.");
        if (!provider.AuthenticationRequired && !(provider.WireProtocol == OpenAiChat && endpoint.IsLoopback && provider.AllowLoopbackHttp))
            throw new ArgumentException("Credential-free inference is allowed only for explicitly opted-in loopback chat endpoints.");
        ValidateHeaderReferences(provider);
        var host = endpoint.Host;
        var path = endpoint.AbsolutePath;
        var valid = provider.WireProtocol switch
        {
            HuggingFace => (host == "router.huggingface.co" || host.EndsWith(".endpoints.huggingface.cloud", StringComparison.Ordinal)) && path == "/v1/chat/completions",
            Claude => host == "api.anthropic.com" && path == "/v1/messages",
            DeepSeek => host == "api.deepseek.com" && path is "/chat/completions" or "/v1/chat/completions",
            Grok => host == "api.x.ai" && path == "/v1/chat/completions",
            OpenRouter => host == "openrouter.ai" && path == "/api/v1/chat/completions",
            Cloudflare => host == "api.cloudflare.com" && IsCloudflarePath(provider, path),
            _ => true
        };
        if (!valid || (provider.WireProtocol is Claude or DeepSeek or Grok or OpenRouter or Cloudflare or HuggingFace && !endpoint.IsDefaultPort))
            throw new ArgumentException("Hosted protocol requires its official HTTPS host and exact supported API path.");
        if (provider.WireProtocol == HuggingFace && host == "router.huggingface.co" &&
            (string.IsNullOrWhiteSpace(provider.PinnedProvider) || provider.PinnedProvider.Length > 120 || provider.PinnedProvider.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') || provider.Model.Contains(':')))
            throw new ArgumentException("Hugging Face router requires an explicit upstream provider slug and an unsuffixed model ID; dedicated endpoints use their own deployment identity.");
        if (provider.WireProtocol == OpenRouter &&
            (string.IsNullOrWhiteSpace(provider.PinnedProvider) || provider.PinnedProvider.Length > 120 ||
             provider.PinnedProvider.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))))
            throw new ArgumentException("OpenRouter requires an explicit reviewed upstream provider slug; silent upstream fallback is forbidden.");
    }

    private static bool IsCloudflarePath(AiProviderEndpointOptions provider, string path)
    {
        if (string.IsNullOrEmpty(provider.AccountId) || provider.AccountId.Length != 32 || provider.AccountId.Any(c => !Uri.IsHexDigit(c))) return false;
        var parts = provider.Model.Split('/');
        if (parts.Length < 2 || parts.Any(part => part is "" or "." or ".." ||
            part.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '@' and not '-' and not '_' and not '.'))) return false;
        var modelPath = string.Join("/", parts.Select(part => Uri.EscapeDataString(part).Replace("%40", "@", StringComparison.Ordinal)));
        return path == "/client/v4/accounts/" + provider.AccountId + "/ai/run/" + modelPath;
    }

    private static object ChatPayload(AiProviderEndpointOptions provider, string system, object userContent)
    {
        if (provider.WireProtocol == DeepSeek && userContent is not string)
            throw new ArgumentException("DeepSeek adapter is qualified for text proposal inputs only; image support is not inferred.");
        var body = new Dictionary<string, object> {
            ["model"] = provider.Model,
            ["max_tokens"] = provider.MaximumOutputTokens,
            ["messages"] = new object[] { new { role = "system", content = (object)system }, new { role = "user", content = userContent } }
        };
        if (provider.StreamTextResponses) body["stream"] = true;
        if (provider.WireProtocol == HuggingFace && new Uri(provider.Endpoint).Host == "router.huggingface.co")
            body["model"] = provider.Model + ":" + provider.PinnedProvider;
        if (provider.WireProtocol == OpenRouter)
        {
            body["provider"] = new { order = new[] { provider.PinnedProvider }, allow_fallbacks = false,
                require_parameters = true, data_collection = "deny", zdr = true };
        }
        return body;
    }

    private static void ConfigureNativeRequest(HttpRequestMessage request, AiProviderEndpointOptions provider,
        string key, string system, object userContent)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (provider.WireProtocol == Claude)
        {
            // Version and bearer placement reviewed in pinned official SDK; no beta/tool headers enabled.
            request.Headers.Add("anthropic-version", "2026-10-21");
            request.Content = JsonContent.Create(new { model = provider.Model, max_tokens = provider.MaximumOutputTokens,
                system, messages = new[] { new { role = "user", content = ClaudeParts(userContent) } } });
        }
        else if (provider.WireProtocol == Cloudflare)
        {
            if (userContent is not string text)
                throw new ArgumentException("Workers AI adapter supports reviewed text-generating run models only, not arbitrary multimodal tasks.");
            request.Content = JsonContent.Create(new { max_tokens = provider.MaximumOutputTokens,
                messages = new[] { new { role = "system", content = system }, new { role = "user", content = text } } });
        }
        else throw new ArgumentException("Unsupported native protocol.");
    }

    private static object[] ClaudeParts(object content)
    {
        if (content is string text) return new object[] { new { type = "text", text } };
        var source = JsonSerializer.SerializeToElement(content);
        if (source.ValueKind != JsonValueKind.Array || source.GetArrayLength() > 10)
            throw new ArgumentException("Unsupported Claude content.");
        var parts = new List<object>();
        foreach (var part in source.EnumerateArray())
        {
            var type = part.GetProperty("type").GetString();
            if (type == "text") parts.Add(new { type = "text", text = part.GetProperty("text").GetString() });
            else if (type == "image_url")
            {
                var url = part.GetProperty("image_url").GetProperty("url").GetString() ?? "";
                const string prefix = "data:image/png;base64,";
                if (!url.StartsWith(prefix, StringComparison.Ordinal) || url.Length > 6_000_000)
                    throw new ArgumentException("Claude only accepts locally validated inline PNG references here.");
                parts.Add(new { type = "image", source = new { type = "base64", media_type = "image/png", data = url[prefix.Length..] } });
            }
            else throw new ArgumentException("Unsupported Claude input part.");
        }
        return parts.ToArray();
    }

    private static string? ReadNativeText(AiProviderEndpointOptions provider, JsonElement response)
    {
        if (provider.WireProtocol == Claude)
        {
            if (response.GetProperty("stop_reason").GetString() != "end_turn")
                throw new InvalidDataException("Claude returned incomplete/refused/tool-use output; no proposal adopted.");
            var text = new List<string>();
            foreach (var block in response.GetProperty("content").EnumerateArray())
            {
                if (block.GetProperty("type").GetString() != "text")
                    throw new InvalidDataException("Claude non-text/tool/thinking blocks are unsupported in the proposal path.");
                text.Add(block.GetProperty("text").GetString() ?? "");
            }
            return string.Concat(text);
        }
        if (provider.WireProtocol == Cloudflare)
        {
            if (!response.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True ||
                (response.TryGetProperty("errors", out var errors) && errors.GetArrayLength() != 0))
                throw new InvalidDataException("Workers AI reported failure; no proposal adopted.");
            var result = response.GetProperty("result");
            if (result.TryGetProperty("tool_calls", out var calls) && calls.ValueKind != JsonValueKind.Null && calls.GetArrayLength() != 0)
                throw new InvalidDataException("Workers AI requested unsupported tool calls.");
            return result.GetProperty("response").GetString();
        }
        throw new InvalidDataException("Unsupported provider response protocol.");
    }
}
