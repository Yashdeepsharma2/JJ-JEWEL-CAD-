using System.Net.Http.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Supabase;

public sealed class SupabaseAuthService : IUserSessionService, IUserIdentityService
{
    private readonly HttpJsonClientFactory _httpFactory;
    private readonly SupabaseOptions _options;
    private readonly IAuthTokenStore _tokenStore;
    private readonly ILogger<SupabaseAuthService> _logger;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);

    public SupabaseAuthService(HttpJsonClientFactory httpFactory, IOptions<SupabaseOptions> options, IAuthTokenStore tokenStore, ILogger<SupabaseAuthService> logger)
    {
        _httpFactory = httpFactory ?? throw new ArgumentNullException(nameof(httpFactory));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<UserIdentity> SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        if (string.IsNullOrWhiteSpace(email) || email.Length > 320 || string.IsNullOrWhiteSpace(password) || password.Length > 4096)
            throw new ArgumentException("Email and password are required and must be within the supported size limits.");

        using var request = new HttpRequestMessage(HttpMethod.Post, BuildUri("auth/v1/token?grant_type=password"));
        AddPublicKey(request);
        request.Content = JsonContent.Create(new PasswordGrantRequest(email.Trim(), password));
        using var http = _httpFactory.Create("JewelCad.Supabase");
        var response = await http.SendAsync<TokenResponse>(request, cancellationToken).ConfigureAwait(false);
        var tokens = CreateTokenSet(response);
        var identity = ToIdentity(response.User);
        await _tokenStore.SaveAsync(tokens, cancellationToken).ConfigureAwait(false);
        return identity;
    }

    public async Task<UserIdentity?> GetCurrentAsync(CancellationToken cancellationToken)
    {
        var tokens = await _tokenStore.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (tokens is null || !_options.IsConfigured) return null;
        if (tokens.ExpiresAt <= DateTimeOffset.UtcNow.AddMinutes(1))
            return await RefreshAsync(cancellationToken).ConfigureAwait(false);
        return await GetUserAsync(tokens.AccessToken, cancellationToken).ConfigureAwait(false);
    }

    public async Task<UserIdentity?> RefreshAsync(CancellationToken cancellationToken)
    {
        await _refreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var tokens = await _tokenStore.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (tokens is null || !_options.IsConfigured) return null;
            if (tokens.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
                return await GetUserAsync(tokens.AccessToken, cancellationToken).ConfigureAwait(false);

            using var request = new HttpRequestMessage(HttpMethod.Post, BuildUri("auth/v1/token?grant_type=refresh_token"));
            AddPublicKey(request);
            request.Content = JsonContent.Create(new RefreshGrantRequest(tokens.RefreshToken));
            using var http = _httpFactory.Create("JewelCad.Supabase");
            var response = await http.SendAsync<TokenResponse>(request, cancellationToken).ConfigureAwait(false);
            var refreshedTokens = CreateTokenSet(response);
            var identity = response.User is null
                ? await GetUserAsync(response.AccessToken!, cancellationToken).ConfigureAwait(false)
                : ToIdentity(response.User);
            if (identity is null) return null;
            await _tokenStore.SaveAsync(refreshedTokens, cancellationToken).ConfigureAwait(false);
            return identity;
        }
        finally { _refreshGate.Release(); }
    }

    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        var tokens = await _tokenStore.ReadAsync(cancellationToken).ConfigureAwait(false);
        // Clear the local credential first so offline/canceled remote sign-out cannot retain a usable refresh token.
        await _tokenStore.DeleteAsync(CancellationToken.None).ConfigureAwait(false);
        if (tokens is null || !_options.IsConfigured) return;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, BuildUri("auth/v1/logout"));
            AddPublicKey(request);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            using var client = _httpFactory.CreateHttpClient("JewelCad.Supabase");
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                _logger.LogInformation("Remote sign-out returned status {StatusCode}; local tokens are already cleared.", (int)response.StatusCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            _logger.LogInformation(exception, "Remote sign-out failed; local credentials are already removed.");
        }
    }

    private async Task<UserIdentity?> GetUserAsync(string accessToken, CancellationToken cancellationToken)
    {
        if (!_options.IsConfigured) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, BuildUri("auth/v1/user"));
        AddPublicKey(request);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        using var http = _httpFactory.Create("JewelCad.Supabase");
        var user = await http.SendAsync<SupabaseUser>(request, cancellationToken).ConfigureAwait(false);
        return ToIdentity(user);
    }

    private static AuthTokenSet CreateTokenSet(TokenResponse response)
    {
        if (string.IsNullOrWhiteSpace(response.AccessToken) || string.IsNullOrWhiteSpace(response.RefreshToken) || response.ExpiresIn <= 0)
            throw new InvalidDataException("Supabase returned an incomplete authentication response.");
        return new AuthTokenSet(response.AccessToken, response.RefreshToken, DateTimeOffset.UtcNow.AddSeconds(response.ExpiresIn), response.TokenType ?? "Bearer");
    }

    private static UserIdentity ToIdentity(SupabaseUser? user)
    {
        if (user is null || string.IsNullOrWhiteSpace(user.Id) || string.IsNullOrWhiteSpace(user.Email))
            throw new InvalidDataException("Supabase returned an incomplete user identity.");
        return new UserIdentity(user.Id, user.Email, !string.IsNullOrWhiteSpace(user.EmailConfirmedAt));
    }

    private void EnsureConfigured()
    {
        if (!_options.IsConfigured) throw new InvalidOperationException("Supabase is not configured for this environment.");
    }

    private Uri BuildUri(string relative) => new(new Uri(_options.ProjectUrl!.TrimEnd('/') + "/"), relative);

    private void AddPublicKey(HttpRequestMessage request) => request.Headers.TryAddWithoutValidation("apikey", _options.PublicKey);

    private sealed record PasswordGrantRequest([property: JsonPropertyName("email")] string Email, [property: JsonPropertyName("password")] string Password);
    private sealed record RefreshGrantRequest([property: JsonPropertyName("refresh_token")] string RefreshToken);

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
        [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; }
        [JsonPropertyName("token_type")] public string? TokenType { get; set; }
        [JsonPropertyName("user")] public SupabaseUser? User { get; set; }
    }

    private sealed class SupabaseUser
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("email")] public string? Email { get; set; }
        [JsonPropertyName("email_confirmed_at")] public string? EmailConfirmedAt { get; set; }
    }
}
