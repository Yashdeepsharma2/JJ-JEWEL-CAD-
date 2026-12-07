namespace JJ.JewelCad.Domain;

public sealed class CustomerProfile
{
    public CustomerProfile(string userId, string displayName, string? locale, DateTimeOffset createdAt)
    {
        UserId = Guard.Required(userId, nameof(userId), 200);
        DisplayName = Guard.Required(displayName, nameof(displayName), 120);
        Locale = (locale is null || string.IsNullOrWhiteSpace(locale)) ? "en" : Guard.Required(locale, nameof(locale), 20);
        CreatedAt = createdAt.ToUniversalTime();
    }

    public string UserId { get; }
    public string DisplayName { get; }
    public string Locale { get; }
    public DateTimeOffset CreatedAt { get; }
}
