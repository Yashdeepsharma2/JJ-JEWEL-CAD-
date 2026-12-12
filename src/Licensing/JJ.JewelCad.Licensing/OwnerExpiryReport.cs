using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Licensing;

public sealed record OwnerPlanObservation(EntitlementStatus Status, bool Banned, DateTimeOffset? ExpiresAt);
public sealed record OwnerPageExpirySummary(int Rows, int Active, int Expired, int Suspended, int Revoked, int Banned, int ExpiringSoon, int UnknownExpiry, int HorizonDays, DateTimeOffset ObservedAt, DateTimeOffset EvaluatedAt)
{
    public string Scope => "Displayed server page only; not global counts, customer sync/activity telemetry or billing usage. Categories may overlap (ban/status).";
}
public static class OwnerExpiryReport
{
    public static OwnerPageExpirySummary Build(IEnumerable<OwnerPlanObservation> source, DateTimeOffset observedAt, DateTimeOffset now, int horizonDays = 7)
    {
        if (horizonDays is < 1 or > 30 || observedAt == default || now == default) throw new ArgumentOutOfRangeException(nameof(horizonDays));
        var rows = source.Take(101).ToArray();
        if (rows.Length > 100 || rows.Any(r => r is null || !Enum.IsDefined(r.Status))) throw new ArgumentException("At most 100 actual page observations required.",nameof(source));
        bool Active(OwnerPlanObservation r) => !r.Banned && r.Status == EntitlementStatus.Active && r.ExpiresAt > now;
        return new(rows.Length, rows.Count(Active), rows.Count(r => !r.Banned && (r.Status == EntitlementStatus.Expired || r.Status == EntitlementStatus.Active && r.ExpiresAt <= now)),
            rows.Count(r => r.Status == EntitlementStatus.Suspended), rows.Count(r => r.Status == EntitlementStatus.Revoked), rows.Count(r => r.Banned),
            rows.Count(r => Active(r) && r.ExpiresAt <= now.AddDays(horizonDays)), rows.Count(r => !r.ExpiresAt.HasValue), horizonDays, observedAt.ToUniversalTime(), now.ToUniversalTime());
    }
}
