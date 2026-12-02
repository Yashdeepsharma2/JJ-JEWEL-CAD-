using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Net.Http.Json;

namespace JJ.JewelCad.Infrastructure.Http;

public sealed class HttpJsonClient : IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();
    private readonly HttpClient _client;

    public HttpJsonClient(HttpClient client) => _client = client ?? throw new ArgumentNullException(nameof(client));

    public Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage request, HttpCompletionOption completionOption, CancellationToken cancellationToken) =>
        _client.SendAsync(request, completionOption, cancellationToken);

    public void Dispose() => _client.Dispose();

    public async Task<TResponse> SendAsync<TResponse>(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using (request)
        using (var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
        {
            if (!response.IsSuccessStatusCode)
            {
                var correlationId = response.Headers.TryGetValues("X-Correlation-ID", out var values) ? values.FirstOrDefault() : null;
                var isTransient = response.StatusCode == HttpStatusCode.RequestTimeout || (int)response.StatusCode == 429 || (int)response.StatusCode >= 500;
                throw new HttpApiException(
                    $"http.{(int)response.StatusCode}",
                    isTransient ? "The remote service is temporarily unavailable." : "The remote service rejected the request.",
                    (int)response.StatusCode,
                    correlationId);
            }

            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                if (typeof(TResponse) == typeof(bool)) return (TResponse)(object)true;
                throw new HttpApiException("http.empty_response", "The remote service returned no response body.", (int)response.StatusCode, null);
            }

            try
            {
                var result = await response.Content.ReadFromJsonAsync<TResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false);
                return result ?? throw new HttpApiException("http.invalid_json", "The remote service returned an empty JSON response.", (int)response.StatusCode, null);
            }
            catch (JsonException exception)
            {
                throw new HttpApiException("http.invalid_json", "The remote service returned invalid JSON.", (int)response.StatusCode, null, exception);
            }
        }
    }

    public HttpRequestMessage CreateJsonRequest<TRequest>(HttpMethod method, Uri endpoint, TRequest payload)
    {
        var request = new HttpRequestMessage(method, endpoint)
        {
            Content = JsonContent.Create(payload, options: SerializerOptions)
        };
        return request;
    }

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            MaxDepth = 48
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }
}
