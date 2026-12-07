using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Materials;

/// <summary>The projection a camera uses.</summary>
public enum CameraProjection
{
    /// <summary>Perspective: what a photograph looks like. Foreshortening increases with distance.</summary>
    Perspective = 0,

    /// <summary>Orthographic: what a technical drawing looks like. No foreshortening at all.</summary>
    Orthographic = 1
}

/// <summary>
/// A camera position, stored so it can be restored exactly.
///
/// <para><b>Why every field is explicit.</b> A camera restored "approximately" is a camera that frames the piece differently
/// from the render the customer approved. Position, target, up, lens and projection are all recorded because dropping any one
/// of them changes the picture.</para>
/// </summary>
public sealed record CameraView
{
    public const int MaximumIdLength = 120;
    public const int MaximumNameLength = 80;

    private CameraView(
        string id,
        string name,
        double positionX,
        double positionY,
        double positionZ,
        double targetX,
        double targetY,
        double targetZ,
        double upX,
        double upY,
        double upZ,
        CameraProjection projection,
        double lensMillimeters,
        double? orthographicHeightMillimeters)
    {
        Id = id;
        Name = name;
        PositionX = positionX;
        PositionY = positionY;
        PositionZ = positionZ;
        TargetX = targetX;
        TargetY = targetY;
        TargetZ = targetZ;
        UpX = upX;
        UpY = upY;
        UpZ = upZ;
        Projection = projection;
        LensMillimeters = lensMillimeters;
        OrthographicHeightMillimeters = orthographicHeightMillimeters;
    }

    public string Id { get; }
    public string Name { get; }

    /// <summary>Camera position in model millimetres.</summary>
    public double PositionX { get; }
    public double PositionY { get; }
    public double PositionZ { get; }

    /// <summary>The point the camera looks at, in model millimetres.</summary>
    public double TargetX { get; }
    public double TargetY { get; }
    public double TargetZ { get; }

    /// <summary>The up direction. Not normalised on storage; a zero vector is refused.</summary>
    public double UpX { get; }
    public double UpY { get; }
    public double UpZ { get; }

    public CameraProjection Projection { get; }

    /// <summary>
    /// Focal length in millimetres on a full-frame sensor (36 mm), which is how photographers and jewellers both specify a
    /// lens. A shorter lens exaggerates a ring's front; a longer one flattens it.
    /// </summary>
    public double LensMillimeters { get; }

    /// <summary>
    /// The visible height for an orthographic camera, in model millimetres. Null for a perspective camera, where the focal
    /// length and distance decide the framing instead.
    /// </summary>
    public double? OrthographicHeightMillimeters { get; }

    /// <summary>The straight-line distance from the camera to its target, in model millimetres.</summary>
    public double DistanceToTarget => Math.Sqrt(
        Square(TargetX - PositionX) + Square(TargetY - PositionY) + Square(TargetZ - PositionZ));

    public static CameraView Create(
        string id,
        string name,
        double positionX,
        double positionY,
        double positionZ,
        double targetX,
        double targetY,
        double targetZ,
        CameraProjection projection = CameraProjection.Perspective,
        double lensMillimeters = 50d,
        double? orthographicHeightMillimeters = null,
        double upX = 0d,
        double upY = 0d,
        double upZ = 1d)
    {
        if (!Enum.IsDefined(typeof(CameraProjection), projection))
            throw new DomainValidationException("The camera projection is unsupported.", nameof(projection));

        foreach (var (value, parameter) in new[]
                 {
                     (positionX, nameof(positionX)), (positionY, nameof(positionY)), (positionZ, nameof(positionZ)),
                     (targetX, nameof(targetX)), (targetY, nameof(targetY)), (targetZ, nameof(targetZ)),
                     (upX, nameof(upX)), (upY, nameof(upY)), (upZ, nameof(upZ))
                 })
        {
            if (!Guard.IsFiniteValue(value))
                throw new DomainValidationException($"A camera coordinate must be finite ({parameter}).", parameter);
        }

        // A camera sitting exactly on its target has no viewing direction. Rhino would pick one arbitrarily and the render
        // would be of whatever it happened to choose.
        var distance = Math.Sqrt(Square(targetX - positionX) + Square(targetY - positionY) + Square(targetZ - positionZ));
        if (distance < 1e-6)
            throw new DomainValidationException(
                "A camera cannot sit on its own target: it would have no viewing direction and the host would choose one " +
                "arbitrarily.",
                nameof(positionX));

        // An up vector parallel to the view direction is degenerate: the camera's roll is undefined and the image can flip.
        var upLength = Math.Sqrt(Square(upX) + Square(upY) + Square(upZ));
        if (upLength < 1e-9)
            throw new DomainValidationException("A camera's up vector cannot be zero.", nameof(upX));

        var forward = new[] { (targetX - positionX) / distance, (targetY - positionY) / distance, (targetZ - positionZ) / distance };
        var upNormalised = new[] { upX / upLength, upY / upLength, upZ / upLength };
        var dot = forward[0] * upNormalised[0] + forward[1] * upNormalised[1] + forward[2] * upNormalised[2];
        if (Math.Abs(Math.Abs(dot) - 1d) < 1e-6)
            throw new DomainValidationException(
                "A camera's up vector is parallel to its viewing direction, which leaves the roll undefined and can flip the " +
                "image.",
                nameof(upX));

        if (!Guard.IsFiniteValue(lensMillimeters) || lensMillimeters < 8d || lensMillimeters > 500d)
            throw new DomainValidationException(
                "A focal length must be within [8, 500] mm on a full-frame sensor. A value outside that is a units error or a " +
                "lens that does not exist in jewellery photography.",
                nameof(lensMillimeters));

        if (projection == CameraProjection.Orthographic)
        {
            if (orthographicHeightMillimeters is null)
                throw new DomainValidationException(
                    "An orthographic camera must state the visible height; without it the framing is undefined.",
                    nameof(orthographicHeightMillimeters));

            if (!Guard.IsFiniteValue(orthographicHeightMillimeters.Value) || orthographicHeightMillimeters.Value <= 0d)
                throw new DomainValidationException(
                    "An orthographic camera's visible height must be positive.", nameof(orthographicHeightMillimeters));
        }
        else if (orthographicHeightMillimeters is not null)
        {
            throw new DomainValidationException(
                "A perspective camera has no orthographic height. Supplying one suggests the projection and the framing " +
                "disagree about which camera this is.",
                nameof(orthographicHeightMillimeters));
        }

        return new CameraView(
            ValidationFinding.Require(id, nameof(id), MaximumIdLength),
            ValidationFinding.Require(name, nameof(name), MaximumNameLength),
            positionX, positionY, positionZ,
            targetX, targetY, targetZ,
            upX, upY, upZ,
            projection,
            lensMillimeters,
            orthographicHeightMillimeters);
    }

    /// <summary>
    /// A camera framed on a bounding box, which is the "fit the piece" action.
    ///
    /// The distance is derived from the object's size and the lens so that a 20 mm ring and a 200 mm necklace are both framed
    /// filling the same fraction of the image. Framing by a fixed distance is how a necklace ends up as a speck.
    /// </summary>
    public static CameraView Framed(
        string id,
        string name,
        double centreX,
        double centreY,
        double centreZ,
        double radiusMillimeters,
        CameraProjection projection = CameraProjection.Perspective,
        double lensMillimeters = 50d,
        double azimuthDegrees = 35d,
        double elevationDegrees = 20d,
        double fillFraction = 0.75d)
    {
        if (!Guard.IsFiniteValue(radiusMillimeters) || radiusMillimeters <= 0d)
            throw new DomainValidationException("A camera framing radius must be positive.", nameof(radiusMillimeters));

        if (!Guard.IsFiniteValue(fillFraction) || fillFraction <= 0d || fillFraction > 1d)
            throw new DomainValidationException("A fill fraction must be within (0, 1].", nameof(fillFraction));

        var azimuth = azimuthDegrees * Math.PI / 180d;
        var elevation = elevationDegrees * Math.PI / 180d;

        if (projection == CameraProjection.Orthographic)
        {
            // An orthographic camera's framing is entirely its visible height, so the distance only has to clear the piece.
            return Create(id, name, centreX, centreY, centreZ + radiusMillimeters * 4d, centreX, centreY, centreZ,
                projection, lensMillimeters, orthographicHeightMillimeters: 2d * radiusMillimeters / fillFraction);
        }

        // For perspective, the half-angle of the (36 mm) sensor's vertical field sets the distance needed to fit the radius.
        var sensorHalfHeight = 12d;
        var halfAngle = Math.Atan(sensorHalfHeight / lensMillimeters);
        var distance = radiusMillimeters / (Math.Tan(halfAngle) * fillFraction);

        var positionX = centreX + distance * Math.Cos(elevation) * Math.Sin(azimuth);
        var positionY = centreY - distance * Math.Cos(elevation) * Math.Cos(azimuth);
        var positionZ = centreZ + distance * Math.Sin(elevation);

        return Create(id, name, positionX, positionY, positionZ, centreX, centreY, centreZ, projection, lensMillimeters);
    }

    private static double Square(double value) => value * value;
}

/// <summary>
/// A saved presentation: camera, lighting, background and the material assignments they were approved with.
///
/// <para><b>Why materials are part of the scene.</b> A customer approves a picture, and a picture is the camera, the lights and
/// the materials together. A scene that restored only the camera and lights but picked up whatever materials the design
/// currently has would produce a different picture under the same name.</para>
/// </summary>
public sealed record PresentationScene
{
    public const int MaximumIdLength = 120;
    public const int MaximumNameLength = 80;
    public const int MaximumNotesLength = 600;

    private PresentationScene(
        string id,
        string name,
        string cameraId,
        string rigId,
        IReadOnlyDictionary<string, string> materialAssignments,
        bool isolateTarget,
        string? notes,
        DateTimeOffset savedAt,
        string? savedBy)
    {
        Id = id;
        Name = name;
        CameraId = cameraId;
        RigId = rigId;
        MaterialAssignments = materialAssignments;
        IsolateTarget = isolateTarget;
        Notes = notes;
        SavedAt = savedAt;
        SavedBy = savedBy;
    }

    public string Id { get; }
    public string Name { get; }

    /// <summary>The camera this scene was saved with.</summary>
    public string CameraId { get; }

    /// <summary>The lighting rig this scene was saved with.</summary>
    public string RigId { get; }

    /// <summary>
    /// Appearance ids keyed by assignment target, so the scene restores the materials the picture was approved with.
    ///
    /// Stored as id@version strings because a scene that restored "the latest gold" would change when the library was updated,
    /// and the approved picture would no longer be reproducible.
    /// </summary>
    public IReadOnlyDictionary<string, string> MaterialAssignments { get; }

    /// <summary>Whether only the piece was shown, with everything else hidden.</summary>
    public bool IsolateTarget { get; }

    public string? Notes { get; }
    public DateTimeOffset SavedAt { get; }
    public string? SavedBy { get; }

    public static PresentationScene Create(
        string id,
        string name,
        string cameraId,
        string rigId,
        IReadOnlyDictionary<string, string>? materialAssignments = null,
        bool isolateTarget = false,
        string? notes = null,
        DateTimeOffset? savedAt = null,
        string? savedBy = null)
    {
        var assignments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (materialAssignments is not null)
        {
            foreach (var pair in materialAssignments)
            {
                if ((pair.Key is null || string.IsNullOrWhiteSpace(pair.Key)) || string.IsNullOrWhiteSpace(pair.Value))
                    throw new DomainValidationException(
                        "A scene material assignment needs both a target and an appearance version.", nameof(materialAssignments));

                // The version is not optional. A scene is a record of an approved picture; "the latest" is not a record.
                if (!pair.Value.Contains("@v"))
                    throw new DomainValidationException(
                        $"The scene material '{pair.Value}' does not carry a version. A scene restores the exact appearance " +
                        "that was approved, not whatever is latest.",
                        nameof(materialAssignments));

                assignments[pair.Key] = pair.Value;
            }
        }

        return new PresentationScene(
            ValidationFinding.Require(id, nameof(id), MaximumIdLength),
            ValidationFinding.Require(name, nameof(name), MaximumNameLength),
            ValidationFinding.Require(cameraId, nameof(cameraId), CameraView.MaximumIdLength),
            ValidationFinding.Require(rigId, nameof(rigId), LightingRig.MaximumIdLength),
            assignments,
            isolateTarget,
            ValidationFinding.Optional(notes, MaximumNotesLength, nameof(notes)),
            savedAt ?? DateTimeOffset.UtcNow,
            ValidationFinding.Optional(savedBy, 120, nameof(savedBy)));
    }

    /// <summary>The appearance id at a version, for a target, or null when the scene did not set one.</summary>
    public (string AppearanceId, int Version)? AppearanceFor(string targetId)
    {
        if ((targetId is null || string.IsNullOrWhiteSpace(targetId)) || !MaterialAssignments.TryGetValue(targetId, out var encoded))
            return null;

        var marker = encoded.LastIndexOf("@v", StringComparison.Ordinal);
        if (marker <= 0) return null;

        var id = encoded.Substring(0, marker);
        if (!int.TryParse(encoded.Substring(marker + 2), out var version)) return null;
        return (id, version);
    }

    /// <summary>Encodes an appearance reference the way a scene stores it.</summary>
    public static string Encode(string appearanceId, int version) =>
        ValidationFinding.Require(appearanceId, nameof(appearanceId), MaterialAppearance.MaximumIdLength) + "@v" + version;
}
