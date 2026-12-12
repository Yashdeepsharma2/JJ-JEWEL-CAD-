using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using JJ.JewelCad.Infrastructure.Configuration;

namespace JJ.JewelCad.Infrastructure.Http;

/// <summary>Closed request/response adapters. They produce proposal data, never CAD execution authority.</summary>
public static partial class AiProviderWireProtocol
{
    public const string OpenAiChat = "OpenAIChatCompletions";
    public const string Gemini = "GeminiGenerateContent";

    public static Uri ValidateEndpoint(AiProviderEndpointOptions provider)
    {
        if (!Uri.TryCreate(provider.Endpoint, UriKind.Absolute, out var uri) || !PermittedScheme(provider, uri) || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new ArgumentException("Provider requires HTTPS (or explicitly opted-in exact loopback chat), without URL credentials, query or fragment.");
        if (!SupportedProtocols.Contains(provider.WireProtocol, StringComparer.Ordinal))
            throw new ArgumentException("Unsupported AI wire protocol.");
        if (string.IsNullOrWhiteSpace(provider.Model) || provider.Model.Length > 160 || provider.Model.Any(char.IsControl))
            throw new ArgumentException("A bounded model ID is required.");
        if (provider.WireProtocol == Gemini &&
            (uri.Host != "generativelanguage.googleapis.com" || !uri.IsDefaultPort ||
             (uri.AbsolutePath != "/v1beta/models/" + Uri.EscapeDataString(provider.Model) + ":generateContent" &&
              uri.AbsolutePath != "/v1/models/" + Uri.EscapeDataString(provider.Model) + ":generateContent")))
            throw new ArgumentException("Gemini requires an official generateContent endpoint matching the configured model.");
        ValidateHostedEndpoint(provider, uri);
        return uri;
    }

    public static HttpRequestMessage Create(AiProviderEndpointOptions provider, string key, string system, object userContent)
    {
        var endpoint = ValidateEndpoint(provider);
        if ((provider.AuthenticationRequired && string.IsNullOrWhiteSpace(key)) || key.Length > 4096 || key.Any(char.IsControl))
            throw new ArgumentException("Credential is missing or invalid.");
        var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        try
        {
            if (IsChatCompatible(provider.WireProtocol))
            {
                if (!string.IsNullOrWhiteSpace(key)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                request.Content = JsonContent.Create(ChatPayload(provider, system, userContent));
            }
            else if (provider.WireProtocol == Gemini)
            {
                request.Headers.Add("x-goog-api-key", key); // Never a URL query parameter.
                request.Content = JsonContent.Create(new {
                    systemInstruction = new { parts = new[] { new { text = system } } },
                    contents = new[] { new { role = "user", parts = GeminiParts(userContent) } },
                    generationConfig = new { responseMimeType = "application/json", candidateCount = 1 }
                });
            }
            else ConfigureNativeRequest(request, provider, key, system, userContent);
            return request;
        }
        catch { request.Dispose(); throw; }
    }

    private static bool PermittedScheme(AiProviderEndpointOptions provider, Uri uri)
    {
        if (uri.IsLoopback)
            return provider.WireProtocol == OpenAiChat && provider.AllowLoopbackHttp &&
                (uri.Scheme == "https" || uri.Scheme == "http") &&
                (uri.Host == "localhost" || uri.Host == "127.0.0.1" || uri.Host is "[::1]" or "::1");
        if (System.Net.IPAddress.TryParse(uri.Host.Trim('[', ']'), out var address))
        {
            var bytes = address.IsIPv4MappedToIPv6 ? address.MapToIPv4().GetAddressBytes() : address.GetAddressBytes();
            if (bytes.Length == 4 && (bytes[0] is 0 or 10 or 127 || bytes[0] >= 224 ||
                bytes[0] == 169 && bytes[1] == 254 || bytes[0] == 172 && bytes[1] is >= 16 and <= 31 || bytes[0] == 192 && bytes[1] == 168)) return false;
            if (bytes.Length == 16 && (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || (bytes[0] & 0xfe) == 0xfc || address.Equals(System.Net.IPAddress.IPv6Any))) return false;
        }
        return uri.Scheme == "https";
    }

    public static async Task<string> SendTextAsync(HttpJsonClient http, HttpRequestMessage request,
        AiProviderEndpointOptions provider, int maximumCharacters, CancellationToken cancellationToken, IProgress<string>? progress = null)
    {
        if (maximumCharacters is < 1 or > 256000) throw new ArgumentOutOfRangeException(nameof(maximumCharacters));
        cancellationToken.ThrowIfCancellationRequested();
        var fingerprint = await AiRequestAdmission.FingerprintAsync(request, provider.Id, cancellationToken).ConfigureAwait(false);
        using var admission = await AiRequestAdmission.Shared.AcquireAsync(fingerprint, cancellationToken).ConfigureAwait(false);
        using var response = await http.SendRawAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var retry = response.Headers.RetryAfter?.Delta;
            if (response.Headers.RetryAfter?.Date is DateTimeOffset date) retry = date - DateTimeOffset.UtcNow;
            if (retry is not null && (retry < TimeSpan.Zero || retry > TimeSpan.FromHours(24))) retry = null;
            throw new HttpApiException("http." + (int)response.StatusCode,
                (int)response.StatusCode == 429 ? "Provider rate limit reached. Review Retry-After guidance; no automatic retry or fallback was performed." :
                "AI provider rejected or could not complete this request; no automatic retry or fallback was performed.",
                (int)response.StatusCode, null, retryAfter: retry);
        }
        if (provider.StreamTextResponses)
        {
            if (response.Content.Headers.ContentType?.MediaType != "text/event-stream") throw new InvalidDataException("Configured streaming provider did not return SSE; no silent protocol fallback.");
            using var textStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var streamed = await OpenAiTextStream.ReadAsync(textStream, maximumCharacters, cancellationToken, progress).ConfigureAwait(false);
            admission.MarkCompleted();
            return streamed;
        }
        const int maximumBytes = 6 * 1024 * 1024;
        if (response.Content.Headers.ContentLength > maximumBytes) throw new InvalidDataException("Provider response exceeds the byte limit.");
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int count;
        while ((count = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) != 0)
        {
            if (buffer.Length + count > maximumBytes) throw new InvalidDataException("Provider response exceeds the byte limit.");
            buffer.Write(chunk, 0, count);
        }
        try
        {
            using var document = JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
            RejectAmbiguousProperties(document.RootElement);
            var text = ReadText(provider, document.RootElement, maximumCharacters);
            admission.MarkCompleted();
            return text;
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException("Provider response does not match the configured protocol; no proposal was adopted.");
        }
    }

    internal static void RejectAmbiguousProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Ambiguous provider response; no proposal adopted.");
                RejectAmbiguousProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectAmbiguousProperties(item);
    }

    private static object[] GeminiParts(object content)
    {
        if (content is string text) return new object[] { new { text } };
        var source = JsonSerializer.SerializeToElement(content);
        if (source.ValueKind != JsonValueKind.Array || source.GetArrayLength() > 10)
            throw new ArgumentException("Unsupported multimodal content.");
        var parts = new List<object>();
        foreach (var part in source.EnumerateArray())
        {
            var type = part.GetProperty("type").GetString();
            if (type == "text") parts.Add(new { text = part.GetProperty("text").GetString() });
            else if (type == "image_url")
            {
                var url = part.GetProperty("image_url").GetProperty("url").GetString() ?? "";
                const string prefix = "data:image/png;base64,";
                if (!url.StartsWith(prefix, StringComparison.Ordinal) || url.Length > 6_000_000)
                    throw new ArgumentException("Gemini adapter only accepts locally validated inline PNG references, not remote URLs.");
                parts.Add(new { inlineData = new { mimeType = "image/png", data = url[prefix.Length..] } });
            }
            else throw new ArgumentException("Unsupported input content type.");
        }
        return parts.ToArray();
    }

    public static string ReadText(AiProviderEndpointOptions provider, JsonElement response, int maximumCharacters)
    {
        JsonElement message;
        string? text;
        if (IsChatCompatible(provider.WireProtocol))
        {
            var choices = response.GetProperty("choices");
            if (choices.GetArrayLength() != 1) throw new InvalidDataException("Provider must return one candidate.");
            var choice = choices[0];
            if (!choice.TryGetProperty("finish_reason", out var finish) || finish.GetString() != "stop")
                throw new InvalidDataException("Provider output was incomplete, refused or requested unsupported tool execution.");
            message = choice.GetProperty("message");
            if (message.TryGetProperty("refusal", out var refusal) && refusal.ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("Provider refused the request.");
            if (message.TryGetProperty("tool_calls", out var calls) && calls.ValueKind != JsonValueKind.Null && calls.GetArrayLength() != 0)
                throw new InvalidDataException("Provider returned unsupported tool calls; no local execution authorized.");
            text = message.GetProperty("content").GetString();
        }
        else if (provider.WireProtocol == Gemini)
        {
            if (response.TryGetProperty("promptFeedback", out var feedback) && feedback.TryGetProperty("blockReason", out _))
                throw new InvalidDataException("Gemini blocked this request; no proposal adopted.");
            var candidates = response.GetProperty("candidates");
            if (candidates.GetArrayLength() != 1 || candidates[0].GetProperty("finishReason").GetString() != "STOP")
                throw new InvalidDataException("Gemini did not return one complete unblocked candidate.");
            var parts = candidates[0].GetProperty("content").GetProperty("parts");
            var visible = new List<string>();
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True) continue;
                if (!part.TryGetProperty("text", out var piece)) throw new InvalidDataException("Unsupported Gemini response part.");
                visible.Add(piece.GetString() ?? "");
            }
            text = string.Concat(visible);
        }
        else text = ReadNativeText(provider, response);
        if (string.IsNullOrWhiteSpace(text) || text.Length > maximumCharacters)
            throw new InvalidDataException("Missing or oversized provider proposal.");
        return text;
    }
}
