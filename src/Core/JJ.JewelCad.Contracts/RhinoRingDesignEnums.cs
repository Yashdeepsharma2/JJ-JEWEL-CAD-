namespace JJ.JewelCad.Contracts;

/// <summary>Closed wire enums for the advanced ring design operations. Values never accept scripts.</summary>
public enum RhinoRingStyleKind { Solitaire = 0, Halo = 1, DoubleHalo = 2, ThreeStone = 3, FiveStone = 4, SevenStone = 5, Eternity = 6, HalfEternity = 7, WeddingBand = 8, Engagement = 9 }
public enum RhinoRingShankKind { Straight = 0, Tapered = 1, ReverseTapered = 2, Split = 3, Double = 4, Twisted = 5, Bypass = 6, KnifeEdge = 7, Cathedral = 8, CustomProfile = 9 }
public enum RhinoRingShoulderKind { Plain = 0, StoneSet = 1, Pave = 2, Channel = 3, Bezel = 4, Cathedral = 5, Split = 6, Decorative = 7 }
public enum RhinoRingSide { Both = 0, Left = 1, Right = 2 }
public enum RhinoRingHeadKind { None = 0, Raised = 1, Cathedral = 2, Bezel = 3, ProngBasket = 4, Custom = 5 }
public enum RhinoStoneCutKind { Round = 0, Princess = 1, Oval = 2, Pear = 3, Emerald = 4, Marquise = 5, Cushion = 6 }
public enum RhinoStoneArrangementKind { None = 0, SingleCenter = 1, ThreeStone = 2, FiveStone = 3, SevenStone = 4, CircularHalo = 5, DoubleHalo = 6, StraightRow = 7, CurvedRow = 8, HalfEternity = 9, FullEternity = 10 }
public enum RhinoRingDesignOperationKind { CreateRingDesign = 0, RegenerateRingDesign = 1, InspectRingDesign = 2 }
