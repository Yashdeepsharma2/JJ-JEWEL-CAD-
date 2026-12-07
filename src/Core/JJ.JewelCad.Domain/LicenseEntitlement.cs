namespace JJ.JewelCad.Domain;

public enum EntitlementStatus
{
    Active,
    GracePeriod,
    Expired,
    Revoked,
    Suspended
}

public sealed class LicenseEntitlement
{
    public LicenseEntitlement(
        string entitlementId,
        string userId,
        string planId,
        string deviceId,
        EntitlementStatus status,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt,
        string keyId,
        DateTimeOffset? verificationExpiresAt = null)
    {
        EntitlementId = Guard.Required(entitlementId, nameof(entitlementId), 160);
        UserId = Guard.Required(userId, nameof(userId), 200);
        PlanId = Guard.Required(planId, nameof(planId), 120);
        DeviceId = Guard.Required(deviceId, nameof(deviceId), 160);
        KeyId = Guard.Required(keyId, nameof(keyId), 120);
        if (!Enum.IsDefined(typeof(EntitlementStatus), status))
        {
            throw new DomainValidationException("Entitlement status is invalid.", nameof(status));
        }

        IssuedAt = issuedAt.ToUniversalTime();
        ExpiresAt = expiresAt.ToUniversalTime();
        if (ExpiresAt <= IssuedAt)
        {
            throw new DomainValidationException("Entitlement expiry must be after issue time.", nameof(expiresAt));
        }

        VerificationExpiresAt = verificationExpiresAt?.ToUniversalTime();
        Status = status;
    }

    public string EntitlementId { get; }
    public string UserId { get; }
    public string PlanId { get; }
    public string DeviceId { get; }
    public EntitlementStatus Status { get; }
    public DateTimeOffset IssuedAt { get; }
    public DateTimeOffset ExpiresAt { get; }
    public string KeyId { get; }
    public DateTimeOffset? VerificationExpiresAt { get; }

    public bool IsUsable(DateTimeOffset now, string deviceId) =>
        (Status == EntitlementStatus.Active || Status == EntitlementStatus.GracePeriod) &&
        ExpiresAt > now.ToUniversalTime() &&
        (VerificationExpiresAt is null || VerificationExpiresAt > now.ToUniversalTime()) &&
        string.Equals(DeviceId, deviceId, StringComparison.Ordinal);
}
