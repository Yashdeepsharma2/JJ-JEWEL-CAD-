using System.Security.Cryptography;
using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;

namespace JJ.JewelCad.Security.Windows;

public sealed class WindowsAuthTokenStore : IAuthTokenStore
{
    private const string StorageKey = "supabase.auth.session.v1";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ISecretStore _secrets;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public WindowsAuthTokenStore(ISecretStore secrets) => _secrets = secrets;

    public async Task<AuthTokenSet?> ReadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var bytes = await _secrets.ReadAsync(StorageKey, cancellationToken).ConfigureAwait(false);
            if (bytes is null) return null;
            try { return JsonSerializer.Deserialize<AuthTokenSet>(bytes, JsonOptions); }
            catch (JsonException exception) { throw new InvalidDataException("Stored authentication state is invalid.", exception); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        finally { _gate.Release(); }
    }

    public async Task SaveAsync(AuthTokenSet tokens, CancellationToken cancellationToken)
    {
        if (tokens is null) throw new ArgumentNullException(nameof(tokens));
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(tokens, JsonOptions);
            try { await _secrets.SaveAsync(StorageKey, bytes, cancellationToken).ConfigureAwait(false); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        finally { _gate.Release(); }
    }

    public async Task DeleteAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { await _secrets.DeleteAsync(StorageKey, cancellationToken).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }
}
