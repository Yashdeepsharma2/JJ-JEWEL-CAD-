namespace JJ.JewelCad.Domain.AiDesign;

public enum JewelleryDesignCategory { Ring }
public enum DesignMetal { YellowGold, WhiteGold, RoseGold, Silver, Platinum }

/// <summary>Version 1 is deliberately narrow: one shank, one oval stone, one prong setting. No arbitrary parameter dictionaries.</summary>
public sealed class JewelleryDesignSpecification
{
    public JewelleryDesignSpecification(int schemaVersion, Guid designId, JewelleryDesignCategory category,
        string name, DesignMetal metal, double purityFraction, double innerDiameterMm,
        JewelleryProfileKind shankProfile, double shankWidthMm, double shankThicknessMm, double taperRatio,
        double stoneLengthMm, double stoneWidthMm, double stoneHeightMm, double stoneRotationDegrees,
        double stoneXmm, double stoneYmm, double stoneGirdleZmm,
        int prongCount, double prongDiameterMm, double prongBaseDiameterMm, double prongHeightMm,
        double prongTipLengthMm, double gripMm, double seatDepthMm, double bearingWidthMm,
        double girdleOverlapMm, IReadOnlyList<string> assumptions, IReadOnlyList<string> unknowns, double confidence)
    {
        if (schemaVersion != 1 || designId == Guid.Empty || category != JewelleryDesignCategory.Ring ||
            !Enum.IsDefined(typeof(DesignMetal), metal)) throw new DomainValidationException("Unsupported schema, category, metal or design identity.");
        if (shankProfile != JewelleryProfileKind.Flat && shankProfile != JewelleryProfileKind.Oval && shankProfile != JewelleryProfileKind.Tapered)
            throw new DomainValidationException("V1 supports flat, oval or tapered shank profiles only.");
        Range(purityFraction, 0.01, 1, nameof(purityFraction));
        Range(innerDiameterMm, 10, 45, nameof(innerDiameterMm)); Range(shankWidthMm, 0.5, 20, nameof(shankWidthMm));
        Range(shankThicknessMm, 0.3, 12, nameof(shankThicknessMm)); Range(taperRatio, 0, 0.89, nameof(taperRatio));
        if ((shankProfile == JewelleryProfileKind.Tapered) != (taperRatio > 0)) throw new DomainValidationException("Taper must agree with shank profile.");
        Range(stoneLengthMm, 0.5, 30, nameof(stoneLengthMm)); Range(stoneWidthMm, 0.5, 30, nameof(stoneWidthMm));
        Range(stoneHeightMm, 0.3, 20, nameof(stoneHeightMm));
        if (stoneLengthMm <= stoneWidthMm) throw new DomainValidationException("Oval length must exceed width.");
        Range(stoneRotationDegrees, -180, 180, nameof(stoneRotationDegrees));
        Range(stoneXmm, -50, 50, nameof(stoneXmm)); Range(stoneYmm, -50, 50, nameof(stoneYmm));
        Range(stoneGirdleZmm, -50, 50, nameof(stoneGirdleZmm));
        if (prongCount != 4 && prongCount != 6 && prongCount != 8) throw new DomainValidationException("V1 prongs must number 4, 6 or 8.");
        new ProngDimensions(prongDiameterMm, prongBaseDiameterMm, prongHeightMm, 0, prongTipLengthMm).Validated();
        Range(gripMm, 0, 2, nameof(gripMm)); Range(seatDepthMm, 0.1, 4, nameof(seatDepthMm));
        Range(bearingWidthMm, 0.05, 2, nameof(bearingWidthMm)); Range(girdleOverlapMm, 0, 0.5, nameof(girdleOverlapMm));
        Range(confidence, 0, 1, nameof(confidence));
        SchemaVersion = schemaVersion; DesignId = designId; Category = category; Name = Guard.Required(name, nameof(name), 120);
        Metal = metal; PurityFraction = purityFraction; InnerDiameterMm = innerDiameterMm; ShankProfile = shankProfile;
        ShankWidthMm = shankWidthMm; ShankThicknessMm = shankThicknessMm; TaperRatio = taperRatio;
        StoneLengthMm = stoneLengthMm; StoneWidthMm = stoneWidthMm; StoneHeightMm = stoneHeightMm;
        StoneRotationDegrees = stoneRotationDegrees; StoneXmm = stoneXmm; StoneYmm = stoneYmm; StoneGirdleZmm = stoneGirdleZmm;
        ProngCount = prongCount; ProngDiameterMm = prongDiameterMm; ProngBaseDiameterMm = prongBaseDiameterMm;
        ProngHeightMm = prongHeightMm; ProngTipLengthMm = prongTipLengthMm; GripMm = gripMm;
        SeatDepthMm = seatDepthMm; BearingWidthMm = bearingWidthMm; GirdleOverlapMm = girdleOverlapMm;
        Assumptions = Notes(assumptions); Unknowns = Notes(unknowns); Confidence = confidence;
    }
    public int SchemaVersion { get; }
    public Guid DesignId { get; }
    public JewelleryDesignCategory Category { get; }
    public string Name { get; }
    public DesignMetal Metal { get; }
    public double PurityFraction { get; }
    public double InnerDiameterMm { get; }
    public JewelleryProfileKind ShankProfile { get; }
    public double ShankWidthMm { get; }
    public double ShankThicknessMm { get; }
    public double TaperRatio { get; }
    public double StoneLengthMm { get; }
    public double StoneWidthMm { get; }
    public double StoneHeightMm { get; }
    public double StoneRotationDegrees { get; }
    public double StoneXmm { get; }
    public double StoneYmm { get; }
    public double StoneGirdleZmm { get; }
    public int ProngCount { get; }
    public double ProngDiameterMm { get; }
    public double ProngBaseDiameterMm { get; }
    public double ProngHeightMm { get; }
    public double ProngTipLengthMm { get; }
    public double GripMm { get; }
    public double SeatDepthMm { get; }
    public double BearingWidthMm { get; }
    public double GirdleOverlapMm { get; }
    public IReadOnlyList<string> Assumptions { get; }
    public IReadOnlyList<string> Unknowns { get; }
    public double Confidence { get; }
    private static IReadOnlyList<string> Notes(IEnumerable<string> notes)
    {
        if (notes is null) throw new ArgumentNullException(nameof(notes));
        var rows = notes.Take(33).Select(n => Guard.Required(n, nameof(notes), 1000)).ToArray();
        if (rows.Length > 32) throw new DomainValidationException("At most 32 assumptions or unknowns.");
        return Array.AsReadOnly(rows);
    }
    private static void Range(double n, double min, double max, string field)
    {
        if (!Guard.IsFiniteValue(n) || n < min || n > max) throw new DomainValidationException($"{field} must be finite in [{min}, {max}].", field);
    }
}
