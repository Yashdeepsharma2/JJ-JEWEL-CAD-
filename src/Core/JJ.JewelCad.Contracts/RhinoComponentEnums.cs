namespace JJ.JewelCad.Contracts;

/// <summary>
/// The component-library operations the host accepts. Closed, like every other operation family in this protocol:
/// there is no member that evaluates a script, loads a file, or names an arbitrary procedure. That restriction is what
/// the AI layer is held to - it may choose one of these operations and fill in typed fields, and nothing else.
/// </summary>
public enum RhinoComponentOperationKind
{
    /// <summary>Inserts one component as real Rhino geometry.</summary>
    InsertComponent = 0,

    /// <summary>Rebuilds one inserted component in place, leaving every other object alone.</summary>
    RegenerateComponent = 1,

    /// <summary>Removes the objects belonging to one component instance.</summary>
    RemoveComponent = 2,

    /// <summary>Reports the components already in the document without changing it.</summary>
    InspectComponents = 3,

    /// <summary>Inserts every node of an assembly, each linked to its node id.</summary>
    InsertAssembly = 4,

    /// <summary>Validation only: builds the geometry and reports it, adding nothing to the document.</summary>
    ValidateComponent = 5
}

/// <summary>
/// How a component is placed when it is inserted.
///
/// The distinction matters because a component inserted at the world origin and one placed on a curve are different
/// operations, and pretending they are the same is how a bail ends up floating next to a pendant instead of on it.
/// </summary>
public enum RhinoComponentPlacement
{
    /// <summary>At the world origin, unrotated.</summary>
    Origin = 0,

    /// <summary>At the active construction plane origin.</summary>
    ConstructionPlane = 1,

    /// <summary>At a supplied point.</summary>
    Point = 2,

    /// <summary>On a supplied plane, aligned to its normal.</summary>
    Plane = 3,

    /// <summary>At the current selection's pick point.</summary>
    Selection = 4
}

/// <summary>What a component insert produced, or why it was refused.</summary>
public enum RhinoComponentResultKind
{
    Created = 0,
    Replaced = 1,
    Removed = 2,
    Inspected = 3,
    Validated = 4,
    Refused = 5
}

/// <summary>
/// The primitive a user component is built from.
///
/// This is a closed list that mirrors <c>ComponentBuilderRegistry.UserBuilderKinds</c>. A stored entry naming a member
/// outside it is refused on both sides, so a package cannot ask the host for geometry the domain cannot describe.
/// </summary>
public enum RhinoComponentPrimitive
{
    Tube = 0,
    Bar = 1,
    Torus = 2,
    Annulus = 3,
    Sphere = 4,
    Taper = 5,
    ChainLink = 6
}
