namespace JJ.JewelCad.Contracts;

/// <summary>Closed wire enum for gemstone operations. Strings are never interpreted as commands.</summary>
public enum RhinoGemstoneOperationKind { CreateGemstone = 0, RegenerateGemstone = 1, InspectGemstone = 2 }

/// <summary>Closed wire enum mirroring the domain gemstone shape families.</summary>
public enum RhinoGemstoneShapeKind
{
    Round = 0, Oval = 1, Princess = 2, Emerald = 3, Asscher = 4, Radiant = 5,
    Baguette = 6, Marquise = 7, Pear = 8, Cushion = 9, Heart = 10, Trillion = 11,
    Hexagonal = 12, Octagonal = 13, Custom = 14
}

/// <summary>Closed wire enum mirroring the domain cut families.</summary>
public enum RhinoGemstoneCutKind
{
    RoundBrilliant = 0, StepCut = 1, MixedCut = 2, RoseCut = 3, SingleCut = 4, Cabochon = 5
}

/// <summary>Closed wire enum mirroring the domain gemstone species categories.</summary>
public enum RhinoGemstoneCategoryKind
{
    Diamond = 0, Ruby = 1, Sapphire = 2, Emerald = 3, Amethyst = 4, Topaz = 5,
    Garnet = 6, Aquamarine = 7, Tourmaline = 8, Other = 9
}
