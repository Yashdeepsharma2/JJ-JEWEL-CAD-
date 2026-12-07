namespace JJ.JewelCad.Domain.Export;

/// <summary>A point in millimetres, using the domain's own type so nothing here depends on Rhino.</summary>
public readonly record struct PlatformPoint(double Xmm, double Ymm, double Zmm);

/// <summary>How a model is turned before it is placed.</summary>
public sealed record BuildOrientation
{
    public double RotationXDegrees { get; }
    public double RotationYDegrees { get; }
    public double RotationZDegrees { get; }

    /// <summary>Whether the model's lowest point has been placed on the platform surface.</summary>
    public bool SitsOnPlatform { get; }

    public BuildOrientation(double rotationXDegrees = 0d, double rotationYDegrees = 0d, double rotationZDegrees = 0d,
        bool sitsOnPlatform = true)
    {
        RotationXDegrees = RequireAngle(rotationXDegrees, nameof(rotationXDegrees));
        RotationYDegrees = RequireAngle(rotationYDegrees, nameof(rotationYDegrees));
        RotationZDegrees = RequireAngle(rotationZDegrees, nameof(rotationZDegrees));
        SitsOnPlatform = sitsOnPlatform;
    }

    /// <summary>Whether the orientation is unrotated, which is the default a new placement starts from.</summary>
    public bool IsDefault => RotationXDegrees == 0d && RotationYDegrees == 0d && RotationZDegrees == 0d;

    public string Description =>
        IsDefault
            ? "As modelled"
            : $"{RotationXDegrees:0.#}° / {RotationYDegrees:0.#}° / {RotationZDegrees:0.#}°";

    private static double RequireAngle(double value, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < -360d || value > 360d)
            throw new DomainValidationException("A rotation is within [-360, 360] degrees.", name);

        return value;
    }
}

/// <summary>One model placed on the platform.</summary>
public sealed record PlatformItem
{
    public string Id { get; }
    public string Name { get; }

    /// <summary>The document object this placement refers to. Empty for a duplicated placement of the same object.</summary>
    public string ObjectId { get; }

    /// <summary>Where the model's origin sits on the platform, in millimetres.</summary>
    public PlatformPoint Position { get; }

    public BuildOrientation Orientation { get; }

    /// <summary>The model's bounding size before rotation, in millimetres.</summary>
    public double SizeXmm { get; }
    public double SizeYmm { get; }
    public double SizeZmm { get; }

    /// <summary>How much clear space to leave between this model and its neighbours, in millimetres.</summary>
    public double SpacingMm { get; }

    public PlatformItem(
        string id,
        string name,
        double sizeXmm,
        double sizeYmm,
        double sizeZmm,
        PlatformPoint position,
        BuildOrientation? orientation = null,
        string? objectId = null,
        double spacingMm = 1d)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new DomainValidationException("A placed model needs an id.", nameof(id));

        RequirePositive(sizeXmm, nameof(sizeXmm), "a model's X size");
        RequirePositive(sizeYmm, nameof(sizeYmm), "a model's Y size");
        RequirePositive(sizeZmm, nameof(sizeZmm), "a model's Z size");
        RequirePositiveSpacing(spacingMm);

        Id = id.Trim();
        Name = (name is null || string.IsNullOrWhiteSpace(name)) ? Id : name.Trim();
        SizeXmm = sizeXmm;
        SizeYmm = sizeYmm;
        SizeZmm = sizeZmm;
        Position = position;
        Orientation = orientation ?? new BuildOrientation();
        ObjectId = (objectId is null || string.IsNullOrWhiteSpace(objectId)) ? string.Empty : objectId.Trim();
        SpacingMm = spacingMm;
    }

    /// <summary>The axis-aligned box this model occupies after rotation, in millimetres.</summary>
    public (double X, double Y, double Z) RotatedExtent()
    {
        // Rotation about Z only swaps X and Y. Rotation about X or Y mixes in Z. Handling the general case needs a rotation matrix, which is
        // worth doing because a jewellery model is routinely tipped forward to stand a band on its edge.
        var (rx, ry, rz) = (Radians(Orientation.RotationXDegrees), Radians(Orientation.RotationYDegrees),
            Radians(Orientation.RotationZDegrees));

        // The half-extent of a box under a rotation is the sum of |R[i,j]| * halfExtent[j].
        var hx = SizeXmm / 2d;
        var hy = SizeYmm / 2d;
        var hz = SizeZmm / 2d;

        var cx = Math.Abs(Cos(ry) * Cos(rz)) * hx + Math.Abs(Cos(ry) * Sin(rz)) * hy + Math.Abs(Sin(ry)) * hz;
        var cy = Math.Abs(Cos(rx) * Sin(rz) + Sin(rx) * Sin(ry) * Cos(rz)) * hx +
                 Math.Abs(Cos(rx) * Cos(rz) - Sin(rx) * Sin(ry) * Sin(rz)) * hy +
                 Math.Abs(Sin(rx) * Cos(ry)) * hz;
        var cz = Math.Abs(Sin(rx) * Sin(rz) - Cos(rx) * Sin(ry) * Cos(rz)) * hx +
                 Math.Abs(Sin(rx) * Cos(rz) + Cos(rx) * Sin(ry) * Sin(rz)) * hy +
                 Math.Abs(Cos(rx) * Cos(ry)) * hz;

        return (cx * 2d, cy * 2d, cz * 2d);
    }

    /// <summary>The footprint on the platform, with spacing included, used for overlap checks.</summary>
    public (double MinX, double MinY, double MaxX, double MaxY) Footprint()
    {
        var (extentX, extentY, _) = RotatedExtent();
        var half = SpacingMm / 2d;

        return (
            Position.Xmm - extentX / 2d - half,
            Position.Ymm - extentY / 2d - half,
            Position.Xmm + extentX / 2d + half,
            Position.Ymm + extentY / 2d + half);
    }

    public PlatformItem Moved(PlatformPoint position) =>
        new(Id, Name, SizeXmm, SizeYmm, SizeZmm, position, Orientation, ObjectId, SpacingMm);

    public PlatformItem Rotated(BuildOrientation orientation) =>
        new(Id, Name, SizeXmm, SizeYmm, SizeZmm, Position, orientation, ObjectId, SpacingMm);

    private static double Radians(double degrees) => degrees * Math.PI / 180d;
    private static double Sin(double radians) => Math.Sin(radians);
    private static double Cos(double radians) => Math.Cos(radians);

    private static void RequirePositive(double value, string name, string what)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0d)
            throw new DomainValidationException($"{char.ToUpperInvariant(what[0])}{what.Substring(1)} must be greater than zero.", name);
    }

    private static void RequirePositiveSpacing(double spacing)
    {
        if (double.IsNaN(spacing) || spacing < 0d || spacing > 50d)
            throw new DomainValidationException("A model spacing must be within [0, 50] mm.", nameof(spacing));
    }
}

/// <summary>
/// A virtual build platform holding several placed models.
///
/// <para><b>What this is.</b> A layout: models, where they sit, how they are turned, and whether the arrangement fits the machine. It is the thing a
/// jeweller needs before sending work to a service — how many rings fit, at what spacing, and whether anything overhangs.</para>
///
/// <para><b>What this is not, and says so everywhere.</b> It is not a slicing job. There is no verified slicer integration in this build, so nothing
/// here produces layer paths, supports, a resin estimate or a printer-ready file. The report carries
/// <see cref="SlicingRefusal"/> so no screen can present a layout as a print job.</para>
/// </summary>
public sealed record BuildPlatformLayout
{
    public const string SlicingRefusal =
        "This is a build layout, not a sliced print job. It records where each model sits and how it is turned. Turning it into layers, supports " +
        "and a printer file needs a slicer, and this application has no verified slicer integration; use your provider's software for that step.";

    public const int MaximumItems = 40;
    public const double MaximumPlatformMm = 2000d;

    public string Name { get; }
    public double PlatformXmm { get; }
    public double PlatformYmm { get; }
    public double PlatformZmm { get; }
    public IReadOnlyList<PlatformItem> Items { get; }

    public BuildPlatformLayout(
        string name,
        double platformXmm,
        double platformYmm,
        double platformZmm,
        IEnumerable<PlatformItem>? items = null)
    {
        RequirePlatformSide(platformXmm, nameof(platformXmm));
        RequirePlatformSide(platformYmm, nameof(platformYmm));
        RequirePlatformSide(platformZmm, nameof(platformZmm));

        Name = (name is null || string.IsNullOrWhiteSpace(name)) ? "Build platform" : name.Trim();
        PlatformXmm = platformXmm;
        PlatformYmm = platformYmm;
        PlatformZmm = platformZmm;

        var placed = (items ?? Array.Empty<PlatformItem>()).ToArray();

        if (placed.Length > MaximumItems)
            throw new DomainValidationException(
                $"A layout holds at most {MaximumItems} models. Beyond that a platform check stops being useful and starts costing more than it saves.",
                nameof(items));

        var duplicate = placed.GroupBy(item => item.Id, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicate is not null)
            throw new DomainValidationException($"Two placed models share the id '{duplicate.Key}'.", nameof(items));

        Items = Array.AsReadOnly(placed);
    }

    /// <summary>A layout sized from a profile's build volume, which is the honest way to size one.</summary>
    public static BuildPlatformLayout FromProfile(string name, ManufacturingProfile profile, IEnumerable<PlatformItem>? items = null)
    {
        if (profile is null) throw new DomainValidationException("A layout needs a profile.", nameof(profile));

        if (!profile.HasBuildVolume)
            throw new DomainValidationException(
                $"The profile '{profile.Name}' states no build volume, so a platform cannot be sized from it. Enter the machine's build " +
                "volume in the profile first.",
                nameof(profile));

        return new BuildPlatformLayout(
            name,
            profile.BuildVolumeXmm!.Value,
            profile.BuildVolumeYmm!.Value,
            profile.BuildVolumeZmm!.Value,
            items);
    }

    /// <summary>Every placed model's rotated footprint, for the fit checks.</summary>
    public bool IsEmpty => Items.Count == 0;

    /// <summary>Whether every model fits inside the platform's vertical range.</summary>
    public bool FitsHeight => Items.All(item => item.RotatedExtent().Z + item.Position.Zmm <= PlatformZmm);

    /// <summary>Whether every model's footprint lies inside the platform.</summary>
    public bool FitsFootprint => Items.All(item =>
    {
        var (minX, minY, maxX, maxY) = item.Footprint();
        return minX >= 0d && minY >= 0d && maxX <= PlatformXmm && maxY <= PlatformYmm;
    });

    /// <summary>Every pair of models whose footprints overlap, including their spacing. Empty when nothing collides.</summary>
    public IReadOnlyList<(PlatformItem A, PlatformItem B)> Overlaps()
    {
        var overlaps = new List<(PlatformItem, PlatformItem)>();

        for (var i = 0; i < Items.Count; i++)
        {
            for (var j = i + 1; j < Items.Count; j++)
            {
                var (aMinX, aMinY, aMaxX, aMaxY) = Items[i].Footprint();
                var (bMinX, bMinY, bMaxX, bMaxY) = Items[j].Footprint();

                var separated = aMaxX <= bMinX || bMaxX <= aMinX || aMaxY <= bMinY || bMaxY <= aMinY;

                if (!separated) overlaps.Add((Items[i], Items[j]));
            }
        }

        return overlaps;
    }

    /// <summary>Whether the whole arrangement is placeable as it stands.</summary>
    public bool IsValid => !IsEmpty && FitsFootprint && FitsHeight && Overlaps().Count == 0;

    public BuildPlatformLayout WithItem(PlatformItem item)
    {
        if (item is null) throw new DomainValidationException("A placed model is required.", nameof(item));

        var items = Items.Where(existing => existing.Id != item.Id).Append(item).ToArray();
        return new BuildPlatformLayout(Name, PlatformXmm, PlatformYmm, PlatformZmm, items);
    }

    public BuildPlatformLayout WithoutItem(string itemId) =>
        new(Name, PlatformXmm, PlatformYmm, PlatformZmm, Items.Where(item => item.Id != itemId));

    /// <summary>The arrangement's overall extent, which is what a provider asks for.</summary>
    public (double X, double Y, double Z) OverallExtent()
    {
        if (IsEmpty) return (0d, 0d, 0d);

        var minX = Items.Min(item => item.Footprint().MinX);
        var minY = Items.Min(item => item.Footprint().MinY);
        var maxX = Items.Max(item => item.Footprint().MaxX);
        var maxY = Items.Max(item => item.Footprint().MaxY);
        var maxZ = Items.Max(item => item.RotatedExtent().Z + item.Position.Zmm);

        return (maxX - minX, maxY - minY, maxZ);
    }

    /// <summary>The layout's state in a sentence, complete enough for a report.</summary>
    public string Summary
    {
        get
        {
            if (IsEmpty) return "The platform is empty.";

            var overlaps = Overlaps().Count;

            if (overlaps > 0)
                return $"{Items.Count} model(s) placed, but {overlaps} pair(s) overlap or fall inside the requested spacing. Move them apart before export.";

            if (!FitsFootprint)
                return $"{Items.Count} model(s) placed, but at least one falls outside the {PlatformXmm:0.#} × {PlatformYmm:0.#} mm platform.";

            if (!FitsHeight)
                return $"{Items.Count} model(s) placed, but at least one exceeds the {PlatformZmm:0.#} mm build height.";

            var (x, y, z) = OverallExtent();
            return $"{Items.Count} model(s) placed and fitting: {x:0.#} × {y:0.#} × {z:0.#} mm used of " +
                   $"{PlatformXmm:0.#} × {PlatformYmm:0.#} × {PlatformZmm:0.#} mm.";
        }
    }

    private static void RequirePlatformSide(double value, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0d || value > MaximumPlatformMm)
            throw new DomainValidationException(
                $"A build platform side must be within (0, {MaximumPlatformMm:0}] mm.", name);
    }
}
