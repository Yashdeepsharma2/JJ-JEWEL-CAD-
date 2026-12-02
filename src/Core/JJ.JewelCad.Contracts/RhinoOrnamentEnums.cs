namespace JJ.JewelCad.Contracts;

/// <summary>Which ornament family a typed operation targets. Ordinals mirror the domain enums exactly.</summary>
public enum RhinoOrnamentCategory
{
    Earring = 0,
    Pendant = 1,
    Necklace = 2
}

/// <summary>Face-on outline of a stone seat. Mirrors the domain <c>StoneSeatShape</c> ordinals one-for-one.</summary>
public enum RhinoStoneSeatShape
{
    Round = 0,
    Oval = 1,
    Pear = 2,
    Marquise = 3,
    Cushion = 4,
    Heart = 5
}

public enum RhinoEarringStyle
{
    Stud = 0, Drop = 1, Dangle = 2, Hoop = 3, Huggie = 4,
    Jhumka = 5, Chandelier = 6, Cluster = 7, EarCuff = 8, Custom = 9
}

public enum RhinoEarringBackStyle
{
    None = 0, PushBack = 1, ScrewBack = 2, Butterfly = 3, LeverBack = 4, HoopHinge = 5, PaddleBack = 6
}

public enum RhinoPendantStyle
{
    Solitaire = 0, Halo = 1, Initial = 2, Name = 3, ReligiousSymbol = 4,
    Geometric = 5, Floral = 6, PhotoLocket = 7, HeartLocket = 8, Custom = 9
}

public enum RhinoNecklaceStyle
{
    Cable = 0, Box = 1, Rope = 2, Snake = 3, Curb = 4,
    Figaro = 5, Ball = 6, LinkChain = 7, BeadNecklace = 8, Custom = 9
}

public enum RhinoClaspStyle
{
    SpringRing = 0, Lobster = 1, Toggle = 2, Magnetic = 3, Box = 4,
    Hook = 5, JumpRing = 6, Bail = 7, EndCap = 8, Custom = 9
}

/// <summary>Which half of a mirrored pair a component is.</summary>
public enum RhinoOrnamentSide
{
    Centre = 0,
    Left = 1,
    Right = 2
}

public enum RhinoOrnamentComponentRole
{
    Body = 0, Post = 1, Back = 2, Hinge = 3, Bail = 4,
    Clasp = 5, Connector = 6, Drop = 7, Link = 8, Stone = 9, Decorative = 10
}

/// <summary>Closed set of typed ornament operations. No script or command pass-through exists.</summary>
public enum RhinoOrnamentOperationKind
{
    CreateOrnament = 0,
    RegenerateOrnament = 1,
    InspectOrnament = 2,
    RemoveOrnament = 3
}
