using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Licensing;

/// <summary>Process-only short lease. Wall-clock rollback cannot extend it; no cached/restart access or long offline grace.</summary>
public sealed class MachineLeaseClock
{
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private LicenseEntitlement? _plan;
    private long _started;
    private DateTimeOffset _wall;
    private TimeSpan _remaining;
    public MachineLeaseClock(TimeProvider? time = null) => _time = time ?? TimeProvider.System;
    public void Accept(LicenseEntitlement plan)
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            if (!plan.VerificationExpiresAt.HasValue || !plan.IsUsable(now, plan.DeviceId) || plan.Status != EntitlementStatus.Active) throw new InvalidOperationException("license.lease_invalid");
            var reference = now > plan.IssuedAt ? now : plan.IssuedAt;
            var until = plan.VerificationExpiresAt.Value < plan.ExpiresAt ? plan.VerificationExpiresAt.Value : plan.ExpiresAt;
            var remaining = until - reference;
            if (remaining <= TimeSpan.Zero || remaining > TimeSpan.FromSeconds(61)) throw new InvalidOperationException("license.lease_invalid");
            _plan = plan; _wall = now; _started = _time.GetTimestamp(); _remaining = remaining;
        }
    }
    public bool IsUsable(string? machineId)
    {
        lock (_gate)
        {
            if (_plan is null || machineId is null) return false;
            var elapsed = _time.GetElapsedTime(_started, _time.GetTimestamp());
            var now = _time.GetUtcNow();
            if (elapsed < TimeSpan.Zero || elapsed >= _remaining || now < _wall + elapsed - TimeSpan.FromSeconds(2) || !_plan.IsUsable(now, machineId))
            { _plan = null; return false; }
            return true;
        }
    }
    public void Clear() { lock (_gate) _plan = null; }
}
