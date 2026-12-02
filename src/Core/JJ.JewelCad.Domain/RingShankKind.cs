namespace JJ.JewelCad.Domain;

/// <summary>Supported parametric shank constructions.</summary>
public enum RingShankKind
{
    Straight = 0,
    Tapered = 1,
    ReverseTapered = 2,
    Split = 3,
    Double = 4,
    Twisted = 5,
    Bypass = 6,
    KnifeEdge = 7,
    Cathedral = 8,
    CustomProfile = 9
}
