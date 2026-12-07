using JJ.JewelCad.Application.Abstractions;

namespace JJ.JewelCad.Supabase;

public interface IUserAccessTokenProvider
{
    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken);
}

public sealed class SupabaseUserAccessTokenProvider : IUserAccessTokenProvider
{
    private readonly IAuthTokenStore _tokenStore;
    private readonly IUserSessionService _session;

    public SupabaseUserAccessTokenProvider(IAuthTokenStore tokenStore, IUserSessionService session)
    {
        _tokenStore = tokenStore;
        _session = session;
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var current = await _tokenStore.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (current is null) throw new UnauthorizedAccessException("Sign-in is required for this operation.");
        if (current.ExpiresAt <= DateTimeOffset.UtcNow.AddMinutes(2))
        {
            var identity = await _session.RefreshAsync(cancellationToken).ConfigureAwait(false);
            if (identity is null) throw new UnauthorizedAccessException("The session expired; sign in again.");
            current = await _tokenStore.ReadAsync(cancellationToken).ConfigureAwait(false);
        }

        return current?.AccessToken ?? throw new UnauthorizedAccessException("No active access token is available.");
    }
}
