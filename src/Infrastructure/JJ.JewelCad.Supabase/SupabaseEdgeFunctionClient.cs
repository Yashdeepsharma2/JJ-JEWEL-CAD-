using System.Net.Http.Json;
using System.Text.RegularExpressions;
using JJ.JewelCad.Application.Abstractions;

namespace JJ.JewelCad.Supabase;

public sealed class SupabaseEdgeFunctionClient : IEdgeFunctionClient
{
    private static readonly Regex FunctionName = new(@"^[a-z0-9][a-z0-9_-]{0,62}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly SupabaseRestClient _client;

    public SupabaseEdgeFunctionClient(SupabaseRestClient client) => _client = client;

    public async Task<TResponse> InvokeAsync<TRequest, TResponse>(string functionName, TRequest requestPayload, string idempotencyKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(functionName) || !FunctionName.IsMatch(functionName)) throw new ArgumentException("Function name is invalid.", nameof(functionName));
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 200) throw new ArgumentException("A bounded idempotency key is required.", nameof(idempotencyKey));
        var licenseAction = functionName is "license-status" or "license-activate" or "license-trial";
        using var request = await _client.CreateAuthorizedRequestAsync(HttpMethod.Post, $"functions/v1/{(licenseAction ? "license-api" : functionName)}", cancellationToken).ConfigureAwait(false);
        request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        request.Content = licenseAction ? JsonContent.Create(new { action = functionName, body = requestPayload }) : JsonContent.Create(requestPayload);
        using var http = _client.CreateHttpJsonClient();
        return await http.SendAsync<TResponse>(request, cancellationToken).ConfigureAwait(false);
    }
}
