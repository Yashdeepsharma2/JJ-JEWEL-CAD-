using System.Text.Json.Serialization;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Supabase;

public sealed class SupabaseCustomerProfileService : ICustomerProfileService
{
    private readonly IDatabaseAccess _database;
    private readonly IUserIdentityService _identity;

    public SupabaseCustomerProfileService(IDatabaseAccess database, IUserIdentityService identity)
    {
        _database = database;
        _identity = identity;
    }

    public async Task<CustomerProfile?> GetAsync(string userId, CancellationToken cancellationToken)
    {
        var current = await _identity.GetCurrentAsync(cancellationToken).ConfigureAwait(false);
        if (current is null || !string.Equals(current.Subject, userId, StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Profiles can only be read for the signed-in user.");
        var row = await _database.GetAsync<CustomerProfileRow>("customer_profiles",
            new Dictionary<string, string> { ["user_id"] = "eq." + userId }, cancellationToken).ConfigureAwait(false);
        return row is null ? null : new CustomerProfile(row.UserId, row.DisplayName, row.Locale, row.CreatedAt);
    }

    public async Task<CustomerProfile> SaveAsync(CustomerProfile profile, CancellationToken cancellationToken)
    {
        if (profile is null) throw new ArgumentNullException(nameof(profile));
        var current = await _identity.GetCurrentAsync(cancellationToken).ConfigureAwait(false);
        if (current is null || !string.Equals(current.Subject, profile.UserId, StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Profiles can only be written for the signed-in user.");
        var row = new CustomerProfileRow(profile.UserId, profile.DisplayName, profile.Locale, profile.CreatedAt);
        var saved = await _database.UpsertAsync<CustomerProfileRow>("customer_profiles", "user_id", row,
            "profile-" + Guid.NewGuid().ToString("N"), cancellationToken).ConfigureAwait(false);
        return new CustomerProfile(saved.UserId, saved.DisplayName, saved.Locale, saved.CreatedAt);
    }

    private sealed record CustomerProfileRow(
        [property: JsonPropertyName("user_id")] string UserId,
        [property: JsonPropertyName("display_name")] string DisplayName,
        [property: JsonPropertyName("locale")] string Locale,
        [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);
}
