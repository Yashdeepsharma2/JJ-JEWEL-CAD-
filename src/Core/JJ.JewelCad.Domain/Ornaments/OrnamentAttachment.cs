namespace JJ.JewelCad.Domain;

/// <summary>
/// A named point on a component where another component can be joined. Position is in the component's own
/// millimetre frame; the axis is the outward direction of the join (unit length).
/// </summary>
public sealed record AttachmentPoint
{
    public AttachmentPoint(
        string name,
        OrnamentComponentRole role,
        double xMillimeters,
        double yMillimeters,
        double zMillimeters,
        double axisX,
        double axisY,
        double axisZ,
        double clearanceRadiusMillimeters)
    {
        Name = Guard.Required(name, nameof(name), 80);
        if (!Enum.IsDefined(typeof(OrnamentComponentRole), role))
            throw new DomainValidationException("The attachment role is unsupported.", nameof(role));
        Role = role;
        if (!Guard.IsFiniteValue(xMillimeters) || !Guard.IsFiniteValue(yMillimeters) || !Guard.IsFiniteValue(zMillimeters))
            throw new DomainValidationException("Attachment coordinates must be finite.", nameof(xMillimeters));
        if (Math.Abs(xMillimeters) > 500d || Math.Abs(yMillimeters) > 500d || Math.Abs(zMillimeters) > 500d)
            throw new DomainValidationException("Attachment coordinates must be within +/-500 mm.", nameof(xMillimeters));
        XMillimeters = xMillimeters;
        YMillimeters = yMillimeters;
        ZMillimeters = zMillimeters;

        var length = Math.Sqrt(axisX * axisX + axisY * axisY + axisZ * axisZ);
        if (!Guard.IsFiniteValue(length) || length <= 1e-9d)
            throw new DomainValidationException("An attachment axis must be a non-zero finite vector.", nameof(axisX));
        AxisX = axisX / length;
        AxisY = axisY / length;
        AxisZ = axisZ / length;

        if (!Guard.IsFiniteValue(clearanceRadiusMillimeters) || clearanceRadiusMillimeters < 0d || clearanceRadiusMillimeters > 20d)
            throw new DomainValidationException("An attachment clearance radius must be within [0, 20] mm.", nameof(clearanceRadiusMillimeters));
        ClearanceRadiusMillimeters = clearanceRadiusMillimeters;
    }

    public string Name { get; }
    public OrnamentComponentRole Role { get; }
    public double XMillimeters { get; }
    public double YMillimeters { get; }
    public double ZMillimeters { get; }
    public double AxisX { get; }
    public double AxisY { get; }
    public double AxisZ { get; }

    /// <summary>How much room a mating part needs around this point before it is considered seated.</summary>
    public double ClearanceRadiusMillimeters { get; }

    /// <summary>Mirrors this attachment across the YZ plane (x negated) and flips its axis, for the right-hand pair member.</summary>
    public AttachmentPoint MirrorX() =>
        new(Name, Role, -XMillimeters, YMillimeters, ZMillimeters, -AxisX, AxisY, AxisZ, ClearanceRadiusMillimeters);

    /// <summary>Same attachment translated by an offset — used when a component is placed in a chain.</summary>
    public AttachmentPoint At(double dx, double dy, double dz) =>
        new(Name, Role, XMillimeters + dx, YMillimeters + dy, ZMillimeters + dz, AxisX, AxisY, AxisZ, ClearanceRadiusMillimeters);

    public double DistanceTo(AttachmentPoint other)
    {
        if (other is null) throw new ArgumentNullException(nameof(other));
        var dx = XMillimeters - other.XMillimeters;
        var dy = YMillimeters - other.YMillimeters;
        var dz = ZMillimeters - other.ZMillimeters;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>True when the two attachments sit within the sum of their clearance radii and face each other.</summary>
    public bool CanJoin(AttachmentPoint other, double maximumGapMillimeters = 0.05d)
    {
        if (other is null) throw new ArgumentNullException(nameof(other));
        var gap = DistanceTo(other);
        if (gap > ClearanceRadiusMillimeters + other.ClearanceRadiusMillimeters + maximumGapMillimeters) return false;
        var facing = AxisX * other.AxisX + AxisY * other.AxisY + AxisZ * other.AxisZ;
        // Opposing axes face each other; a positive dot means the two parts point the same way and cannot mate.
        return facing <= 0.05d;
    }
}

/// <summary>
/// A declared join between two components' attachment points. Symmetric by construction: the design stores it once
/// and both components see it.
/// </summary>
public sealed record OrnamentConnection
{
    public OrnamentConnection(string fromComponentId, string fromAttachment, string toComponentId, string toAttachment, ClaspStyle? claspStyle = null)
    {
        FromComponentId = Guard.Required(fromComponentId, nameof(fromComponentId), 80);
        FromAttachment = Guard.Required(fromAttachment, nameof(fromAttachment), 80);
        ToComponentId = Guard.Required(toComponentId, nameof(toComponentId), 80);
        ToAttachment = Guard.Required(toAttachment, nameof(toAttachment), 80);
        if (string.Equals(FromComponentId, ToComponentId, StringComparison.Ordinal))
            throw new DomainValidationException("A connection must join two different components.", nameof(toComponentId));
        if (claspStyle is not null && !Enum.IsDefined(typeof(ClaspStyle), claspStyle.Value))
            throw new DomainValidationException("The clasp style is unsupported.", nameof(claspStyle));
        ClaspStyle = claspStyle;
    }

    public string FromComponentId { get; }
    public string FromAttachment { get; }
    public string ToComponentId { get; }
    public string ToAttachment { get; }

    /// <summary>When set, the join is made by a modelled clasp of this style rather than direct metal contact.</summary>
    public ClaspStyle? ClaspStyle { get; }

    public bool Touches(string componentId) =>
        string.Equals(FromComponentId, componentId, StringComparison.Ordinal) ||
        string.Equals(ToComponentId, componentId, StringComparison.Ordinal);

    public string Other(string componentId) =>
        string.Equals(FromComponentId, componentId, StringComparison.Ordinal) ? ToComponentId : FromComponentId;
}
