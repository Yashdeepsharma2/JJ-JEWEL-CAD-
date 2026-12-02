using System.Net.Http.Json;
using System.Text.RegularExpressions;
using JJ.JewelCad.Application.Abstractions;

namespace JJ.JewelCad.Supabase;

public sealed class SupabasePostgrestClient : IDatabaseAccess
{
    private static readonly Regex Identifier = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly SupabaseRestClient _client;

    public SupabasePostgrestClient(SupabaseRestClient client) => _client = client ?? throw new ArgumentNullException(nameof(client));

    public async Task<T?> GetAsync<T>(string resource, IReadOnlyDictionary<string, string> filters, CancellationToken cancellationToken)
    {
        var values = await QueryAsync<T>(resource, filters, 1, cancellationToken).ConfigureAwait(false);
        return values.FirstOrDefault();
    }

    public async Task<IReadOnlyList<T>> QueryAsync<T>(string resource, IReadOnlyDictionary<string, string> filters, int limit, CancellationToken cancellationToken)
    {
        ValidateIdentifier(resource, nameof(resource));
        if (filters is null) throw new ArgumentNullException(nameof(filters));
        if (limit is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(limit));
        var query = BuildQuery(filters, limit);
        using var request = await _client.CreateAuthorizedRequestAsync(HttpMethod.Get, $"rest/v1/{resource}{query}", cancellationToken).ConfigureAwait(false);
        using var http = _client.CreateHttpJsonClient();
        var values = await http.SendAsync<List<T>>(request, cancellationToken).ConfigureAwait(false);
        return values.AsReadOnly();
    }

    public async Task<T> InsertAsync<T>(string resource, object value, string idempotencyKey, CancellationToken cancellationToken)
    {
        ValidateIdentifier(resource, nameof(resource));
        ValidateWrite(value, idempotencyKey);
        using var request = await _client.CreateAuthorizedRequestAsync(HttpMethod.Post, $"rest/v1/{resource}", cancellationToken).ConfigureAwait(false);
        request.Headers.TryAddWithoutValidation("Prefer", "return=representation");
        request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        request.Content = JsonContent.Create(value);
        using var http = _client.CreateHttpJsonClient();
        var created = await http.SendAsync<List<T>>(request, cancellationToken).ConfigureAwait(false);
        return created.FirstOrDefault() ?? throw new InvalidDataException("Supabase returned no inserted row.");
    }

    public async Task<T> UpsertAsync<T>(string resource, string conflictColumn, object value, string idempotencyKey, CancellationToken cancellationToken)
    {
        ValidateIdentifier(resource, nameof(resource));
        ValidateIdentifier(conflictColumn, nameof(conflictColumn));
        ValidateWrite(value, idempotencyKey);
        using var request = await _client.CreateAuthorizedRequestAsync(HttpMethod.Post,
            $"rest/v1/{resource}?on_conflict={Uri.EscapeDataString(conflictColumn)}", cancellationToken).ConfigureAwait(false);
        request.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=representation");
        request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        request.Content = JsonContent.Create(value);
        using var http = _client.CreateHttpJsonClient();
        var updated = await http.SendAsync<List<T>>(request, cancellationToken).ConfigureAwait(false);
        return updated.FirstOrDefault() ?? throw new InvalidDataException("Supabase returned no upserted row.");
    }

    public async Task<T> UpdateAsync<T>(string resource, string resourceId, object value, string expectedRevision, CancellationToken cancellationToken)
    {
        ValidateIdentifier(resource, nameof(resource));
        if (string.IsNullOrWhiteSpace(resourceId) || resourceId.Length > 200 || string.IsNullOrWhiteSpace(expectedRevision) || expectedRevision.Length > 160)
            throw new ArgumentException("Resource ID and expected revision are required and must be bounded.");
        if (value is null) throw new ArgumentNullException(nameof(value));
        var filters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["id"] = "eq." + resourceId,
            ["revision"] = "eq." + expectedRevision
        };
        using var request = await _client.CreateAuthorizedRequestAsync(HttpMethod.Patch, $"rest/v1/{resource}{BuildQuery(filters, 1)}", cancellationToken).ConfigureAwait(false);
        request.Headers.TryAddWithoutValidation("Prefer", "return=representation");
        request.Content = JsonContent.Create(value);
        using var http = _client.CreateHttpJsonClient();
        var updated = await http.SendAsync<List<T>>(request, cancellationToken).ConfigureAwait(false);
        return updated.FirstOrDefault() ?? throw new InvalidOperationException("The row was not updated; it may have changed concurrently or is not visible under RLS.");
    }

    private static string BuildQuery(IReadOnlyDictionary<string, string> filters, int limit)
    {
        var parts = new List<string> { "select=*", "limit=" + limit.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        foreach (var pair in filters.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            ValidateIdentifier(pair.Key, nameof(filters));
            if (pair.Value is null || pair.Value.Length > 1000) throw new ArgumentException("Filter values must be non-null and bounded.", nameof(filters));
            parts.Add(Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value));
        }

        return "?" + string.Join("&", parts);
    }

    private static void ValidateWrite(object value, string idempotencyKey)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 200)
            throw new ArgumentException("A bounded idempotency key is required for writes.", nameof(idempotencyKey));
    }

    private static void ValidateIdentifier(string value, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || !Identifier.IsMatch(value))
            throw new ArgumentException("Resource identifiers must be simple names.", name);
    }
}
