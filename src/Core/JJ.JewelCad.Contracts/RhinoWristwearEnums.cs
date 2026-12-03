namespace JJ.JewelCad.Contracts;

/// <summary>
/// The wristwear commands the host accepts. The list is closed and typed: there is no "run this" member, and no
/// member takes a script, a file path or an expression. That is the allow-list the AI layer is restricted to.
/// </summary>
public enum RhinoWristwearOperationKind
{
    /// <summary>Builds a bangle, kada or bracelet and adds it to the document.</summary>
    CreateWristwear = 0,

    /// <summary>Rebuilds one existing component in place, leaving the rest of the design untouched.</summary>
    RegenerateComponent = 1,

    /// <summary>Removes the design's objects. Wristwear never removes a single component in isolation.</summary>
    RemoveWristwear = 2,

    /// <summary>Reports the geometry already in the document without changing it.</summary>
    InspectWristwear = 3,

    /// <summary>Runs a geometric opening sweep and reports clearance. Never a mechanical test.</summary>
    SimulateOpening = 4
}

/// <summary>The wristwear families the host will build.</summary>
public enum RhinoWristwearCategory
{
    Bangle = 0,
    Kada = 1,
    Bracelet = 2,
    Cuff = 3
}

/// <summary>Which band construction a component uses.</summary>
public enum RhinoBandKind
{
    Bangle = 0,
    Kada = 1,
    Bracelet = 2,
    Hinge = 3,
    Clasp = 4,
    Decoration = 5
}

/// <summary>How a repeated bracelet attaches its units.</summary>
public enum RhinoWristwearRepeatKind
{
    None = 0,
    Link = 1,
    Tennis = 2,
    Chain = 3,
    Bead = 4,
    MultiRow = 5
}
