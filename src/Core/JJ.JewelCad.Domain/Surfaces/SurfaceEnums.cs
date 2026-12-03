namespace JJ.JewelCad.Domain;

/// <summary>
/// The advanced-geometry categories the engine can build. Each is a distinct construction, not a parameter of one:
/// a loft between sections and a SubD primitive share a definition and a validation contract but almost no code.
/// </summary>
public enum AdvancedGeometryCategory
{
    NurbsCurve = 0,
    NurbsSurface = 1,
    SweptSolid = 2,
    LoftedSurface = 3,
    RevolvedSurface = 4,
    SubdForm = 5,
    BooleanResult = 6,
    DecorativeSurface = 7
}

/// <summary>
/// How a NURBS curve is defined. The choice decides whether the control points are interpolated (the curve passes
/// through them) or approximated (they pull the curve toward them). Confusing the two is the single most common
/// cause of a "correct" design that is the wrong size, so the definition records which it is.
/// </summary>
public enum CurveDefinitionKind
{
    /// <summary>The curve passes exactly through every supplied point.</summary>
    Interpolated = 0,

    /// <summary>The supplied points are control points; the curve is pulled toward them and passes through the ends only.</summary>
    ControlPoint = 1,

    /// <summary>A degree-1 curve through every supplied point: exact, with a corner at each point.</summary>
    Polyline = 2
}

/// <summary>How a surface is built from its inputs.</summary>
public enum SurfaceDefinitionKind
{
    /// <summary>A single span surface lofted between two boundary curves.</summary>
    Boundary = 0,

    /// <summary>A surface interpolating a grid of points.</summary>
    PointGrid = 1,

    /// <summary>A surface through a set of section curves.</summary>
    SectionCurves = 2,

    /// <summary>A surface through a network of curves in two directions.</summary>
    Network = 3,

    /// <summary>A control net, evaluated directly.</summary>
    ControlNet = 4,

    /// <summary>A surface from its four corner points (a bilinear patch).</summary>
    CornerPoints = 5
}

/// <summary>
/// A sweep cross-section shape. The profile is swept along a rail; its own plane is oriented by the rail tangent,
/// so a round profile produces a pipe and a rectangular one produces a band.
/// </summary>
public enum SweepProfile
{
    Circle = 0,
    Square = 1,
    Rectangle = 2,
    Oval = 3,
    Triangle = 4,
    Hexagon = 5,
    DShape = 6,
    Custom = 7
}

/// <summary>How a swept profile is oriented as it travels along the rail.</summary>
public enum SweepFrame
{
    /// <summary>The profile keeps a fixed world direction: predictable, and wrong on a tightly curving rail.</summary>
    Fixed = 0,

    /// <summary>The profile turns with the rail's tangent (a rotation-minimizing frame).</summary>
    Rail = 1,

    /// <summary>The profile's up vector follows a supplied surface normal.</summary>
    SurfaceNormal = 2
}

/// <summary>
/// A SubD primitive. Rhino 8 exposes these through <c>SubD</c>; the domain records which one so the host calls the
/// matching factory rather than a generic "make a SubD" that cannot know what shape is wanted.
/// </summary>
public enum SubdPrimitive
{
    Box = 0,
    Sphere = 1,
    Cylinder = 2,
    Cone = 3,
    Torus = 4,
    Plane = 5,
    Extrusion = 6,
    Revolve = 7
}

/// <summary>What a SubD form is converted into when it must become a traditional object.</summary>
public enum SubdConversion
{
    /// <summary>Remain SubD. The only option that preserves SubD cage editing.</summary>
    None = 0,

    /// <summary>Convert to a NURBS (Brep) representation. Editing becomes control-point editing of the result.</summary>
    ToNurbs = 1,

    /// <summary>Convert to a polygon mesh. The result is no longer smooth; it is a faceted approximation.</summary>
    ToMesh = 2
}

/// <summary>A Boolean operation. Every one is destructive on its operands unless the caller duplicates first,
/// which the host does.</summary>
public enum BooleanOperationKind
{
    Union = 0,
    Difference = 1,
    Intersection = 2,
    Split = 3
}

/// <summary>The state of a geometry repair attempt.</summary>
public enum RepairOutcome
{
    /// <summary>Nothing needed doing; the input was already valid.</summary>
    Unchanged = 0,

    /// <summary>The repair succeeded and the result was re-validated.</summary>
    Repaired = 1,

    /// <summary>The repair was attempted and the result is still invalid. The input is preserved.</summary>
    Failed = 2,

    /// <summary>The repair could not be attempted because a precondition was not met.</summary>
    Refused = 3
}

/// <summary>
/// A decorative surface treatment. These are the jewellery-facing uses of the surface engine: a shank with a
/// twisted rib, a pendant face with a recessed channel, a bangle with a raised repeating motif.
/// </summary>
public enum SurfaceDecoration
{
    /// <summary>No treatment: the plain surface.</summary>
    Plain = 0,

    /// <summary>Parallel raised ribs along the U direction.</summary>
    Ribs = 1,

    /// <summary>A raised or recessed hammered field.</summary>
    Hammered = 2,

    /// <summary>Repeating raised motifs at a pitch.</summary>
    RepeatingMotif = 3,

    /// <summary>A single raised boss at the surface centre.</summary>
    CentreBoss = 4,

    /// <summary>A recessed channel along the U direction.</summary>
    Channel = 5,

    /// <summary>A lattice of raised bands.</summary>
    Lattice = 6,

    /// <summary>A scaled (fish-scale) field.</summary>
    Scaled = 7,

    /// <summary>Raised lettering or a monogram plate. Requires a host font; the domain models the plate.</summary>
    Lettering = 8
}

/// <summary>
/// The modelling precision a document uses. Tolerance decisions (welding, continuity, repair) depend on it, so it
/// travels with a request instead of being guessed inside a builder.
/// </summary>
public enum AdvancedToleranceClass
{
    /// <summary>0.01 mm: a decorative surface.</summary>
    Coarse = 0,

    /// <summary>0.001 mm: a piece that will be cast.</summary>
    Standard = 1,

    /// <summary>0.0001 mm: a piece that will be machined or measured.</summary>
    Fine = 2
}
