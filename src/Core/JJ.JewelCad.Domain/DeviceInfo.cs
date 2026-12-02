namespace JJ.JewelCad.Domain;

public sealed class DeviceInfo
{
    public DeviceInfo(string deviceId, string friendlyName, string platform, DateTimeOffset firstSeenAt, DateTimeOffset? lastSeenAt)
    {
        DeviceId = Guard.Required(deviceId, nameof(deviceId), 160);
        FriendlyName = Guard.Required(friendlyName, nameof(friendlyName), 120);
        Platform = Guard.Required(platform, nameof(platform), 80);
        FirstSeenAt = firstSeenAt.ToUniversalTime();
        LastSeenAt = lastSeenAt?.ToUniversalTime();
        if (LastSeenAt.HasValue && LastSeenAt.Value < FirstSeenAt)
        {
            throw new DomainValidationException("Last-seen time cannot precede first-seen time.", nameof(lastSeenAt));
        }
    }

    public string DeviceId { get; }
    public string FriendlyName { get; }
    public string Platform { get; }
    public DateTimeOffset FirstSeenAt { get; }
    public DateTimeOffset? LastSeenAt { get; }
}
