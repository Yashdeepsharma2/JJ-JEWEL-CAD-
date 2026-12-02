using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class LicenseEntitlementTests
{
    [Fact]
    public void IsUsable_RequiresActiveStatusUnexpiredTimeAndMatchingDevice()
    {
        var issued = DateTimeOffset.UtcNow.AddDays(-1);
        var active = new LicenseEntitlement("ent-1", "user-1", "pro", "device-1", EntitlementStatus.Active,
            issued, DateTimeOffset.UtcNow.AddDays(1), "key-1");
        var revoked = new LicenseEntitlement("ent-2", "user-1", "pro", "device-1", EntitlementStatus.Revoked,
            issued, DateTimeOffset.UtcNow.AddDays(1), "key-1");

        Assert.True(active.IsUsable(DateTimeOffset.UtcNow, "device-1"));
        Assert.False(active.IsUsable(DateTimeOffset.UtcNow, "device-2"));
        Assert.False(active.IsUsable(DateTimeOffset.UtcNow.AddDays(2), "device-1"));
        Assert.False(revoked.IsUsable(DateTimeOffset.UtcNow, "device-1"));
    }
}
