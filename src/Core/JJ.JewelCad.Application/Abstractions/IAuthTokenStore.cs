namespace JJ.JewelCad.Application.Abstractions;

public sealed class AuthTokenSet
{
    public AuthTokenSet(string accessToken, string refreshToken, DateTimeOffset expiresAt, string tokenType = "Bearer")
    {
        AccessToken = Require(accessToken, nameof(accessToken));
        RefreshToken = Require(refreshToken, nameof(refreshToken));
        ExpiresAt = expiresAt.ToUniversalTime();
        TokenType = Require(tokenType, nameof(tokenType));
    }

    public string AccessToken { get; }
    public string RefreshToken { get; }
    public DateTimeOffset ExpiresAt { get; }
    public string TokenType { get; }

    private static string Require(string value, string name) =>
        (value is null || string.IsNullOrWhiteSpace(value)) ? throw new ArgumentException("Value is required.", name) : value.Trim();
}

public interface IAuthTokenStore
{
    public Task<AuthTokenSet?> ReadAsync(CancellationToken cancellationToken);
    public Task SaveAsync(AuthTokenSet tokens, CancellationToken cancellationToken);
    public Task DeleteAsync(CancellationToken cancellationToken);
}
