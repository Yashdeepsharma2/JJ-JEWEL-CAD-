namespace JJ.JewelCad.Domain.Production;

public enum WorkshopResourceKind { Worker, Department, Workstation }

/// <summary>Explicit concurrent-slot capacity, not an invented productivity rate.</summary>
public sealed class WorkshopResource
{
    public WorkshopResource(Guid id, Guid businessId, string name, WorkshopResourceKind kind, int concurrentCapacity)
    {
        if (id == Guid.Empty || businessId == Guid.Empty || concurrentCapacity < 1 || concurrentCapacity > 10000 ||
            !Enum.IsDefined(typeof(WorkshopResourceKind), kind) || (kind == WorkshopResourceKind.Worker && concurrentCapacity != 1))
            throw new DomainValidationException("Resource identity and configured capacity are required; workers have one slot.");
        Id = id; BusinessId = businessId; Name = Guard.Required(name, nameof(name), 160);
        Kind = kind; ConcurrentCapacity = concurrentCapacity;
    }
    public Guid Id { get; }
    public Guid BusinessId { get; }
    public string Name { get; }
    public WorkshopResourceKind Kind { get; }
    public int ConcurrentCapacity { get; }
}

/// <summary>Half-open [start,end) allocation; neighbouring slots do not conflict. Times stored in UTC.</summary>
public sealed class ProductionBooking
{
    public ProductionBooking(Guid id, Guid businessId, Guid jobId, Guid resourceId,
        DateTimeOffset start, DateTimeOffset end, int slots = 1)
    {
        if (id == Guid.Empty || businessId == Guid.Empty || jobId == Guid.Empty || resourceId == Guid.Empty ||
            start == default || end <= start || slots < 1 || slots > 10000)
            throw new DomainValidationException("Invalid production booking.");
        Id = id; BusinessId = businessId; JobId = jobId; ResourceId = resourceId;
        Start = start.ToUniversalTime(); End = end.ToUniversalTime(); Slots = slots;
    }
    public Guid Id { get; }
    public Guid BusinessId { get; }
    public Guid JobId { get; }
    public Guid ResourceId { get; }
    public DateTimeOffset Start { get; }
    public DateTimeOffset End { get; }
    public int Slots { get; }
}

public static class ProductionSchedule
{
    /// <summary>Checks the supplied schedule only. Does not reserve a resource or prevent a database race.</summary>
    public static bool Fits(WorkshopResource resource, ProductionBooking proposed, IEnumerable<ProductionBooking> existing)
    {
        if (resource is null || proposed is null || existing is null) throw new ArgumentNullException(nameof(resource));
        if (resource.Id != proposed.ResourceId || resource.BusinessId != proposed.BusinessId)
            throw new DomainValidationException("Booking resource belongs to another business or resource.");
        var all = existing.Take(100001).ToArray();
        if (all.Length > 100000 || all.Any(b => b is null) || all.Any(b => b.Id == proposed.Id))
            throw new DomainValidationException("Schedule is too large, invalid or duplicates this booking; remove old booking explicitly when rescheduling.");
        var rows = all.Where(b => b.ResourceId == resource.Id).ToArray();
        if (rows.Any(b => b.BusinessId != resource.BusinessId))
            throw new DomainValidationException("Schedule contains a cross-business resource association.");
        // Sum simultaneous slots, not all overlapping bookings: some overlap each other only at different times.
        var events = rows.Where(b => b.Start < proposed.End && b.End > proposed.Start)
            .Concat(new[] { proposed })
            .SelectMany(b => new[] { (At: b.Start < proposed.Start ? proposed.Start : b.Start, Delta: b.Slots),
                (At: b.End > proposed.End ? proposed.End : b.End, Delta: -b.Slots) })
            .OrderBy(e => e.At).ThenBy(e => e.Delta);
        long active = 0;
        foreach (var e in events)
        {
            active += e.Delta;
            if (active > resource.ConcurrentCapacity) return false;
        }
        return true;
    }
}
