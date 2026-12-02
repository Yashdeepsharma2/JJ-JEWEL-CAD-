namespace JJ.JewelCad.Contracts;

/// <summary>
/// The advanced-surface commands the host accepts. As with every other typed operation family in this protocol, the
/// list is closed: there is no member that runs a script, evaluates an expression, loads a file, or takes an
/// arbitrary procedure name. That restriction is the boundary the AI layer is held to — a model can choose one of
/// these operations and fill in typed parameters, and it can do nothing else.
/// </summary>
public enum RhinoSurfaceOperationKind
{
    /// <summary>Builds advanced geometry and adds it to the document as real Rhino objects.</summary>
    CreateSurface = 0,

    /// <summary>Rebuilds one existing component in place, leaving the rest of the design untouched.</summary>
    RegenerateComponent = 1,

    /// <summary>Removes the design's advanced-geometry objects.</summary>
    RemoveSurface = 2,

    /// <summary>Reports the geometry already in the document without changing it.</summary>
    InspectSurface = 3,

    /// <summary>
    /// Runs a Boolean between existing components. The host performs the Boolean on real Breps; the domain
    /// pre-flights the operands and refuses the operation when either is not a closed solid.
    /// </summary>
    BooleanCombine = 4,

    /// <summary>Analyses continuity between two existing components and reports the measured level.</summary>
    AnalyseContinuity = 5
}

/// <summary>
/// Which advanced geometry family a request builds. The members mirror the domain enum one-for-one; a pipe is a
/// swept solid with a radius profile, so it carries <see cref="SweptSolid"/> rather than a member of its own.
/// </summary>
public enum RhinoSurfaceCategory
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

/// <summary>The kind of advanced geometry a request builds.</summary>
public enum RhinoSurfaceGeometryKind
{
    Curve = 0,
    Surface = 1,
    Solid = 2,
    Subd = 3,
    Relief = 4
}

/// <summary>The sweep profiles the host will build. Mirrors the domain enum but is a separate wire type, so a change
/// to one cannot silently change the other.</summary>
public enum RhinoSweepProfile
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

/// <summary>The SubD primitives the host will build.</summary>
public enum RhinoSubdPrimitive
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

/// <summary>What a SubD becomes when it is converted on the host.</summary>
public enum RhinoSubdConversion
{
    None = 0,
    ToNurbs = 1,
    ToMesh = 2
}

/// <summary>The Boolean operations the host will perform.</summary>
public enum RhinoBooleanOperation
{
    Union = 0,
    Difference = 1,
    Intersection = 2
}

/// <summary>The continuity levels a request may ask for, and a report may claim.</summary>
public enum RhinoContinuityLevel
{
    Disconnected = 0,
    Position = 1,
    Tangent = 2,
    Curvature = 3
}

/// <summary>The decorative surface treatments the host will build.</summary>
public enum RhinoSurfaceDecoration
{
    Plain = 0,
    Ribs = 1,
    Hammered = 2,
    RepeatingMotif = 3,
    CentreBoss = 4,
    Channel = 5,
    Lattice = 6,
    Scaled = 7,
    Lettering = 8
}
