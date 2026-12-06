namespace JJ.JewelCad.Domain;

/// <summary>Typed ring search adapter. Preserves style, size, stone definitions/counts, symmetry, profiles and all unlisted fields.</summary>
public static class RingOptimizationRecipe
{
    public static readonly IReadOnlyList<string> SupportedFields=Array.AsReadOnly(new[]{"shank.widthMm","shank.thicknessMm","shank.taperRatio","head.heightMm","head.bezelWallMm","stones.spacingMm","stones.heightAboveSeatMm","stones.arcDegrees"});
    public static RingDesignParameters Apply(RingDesignParameters original,IReadOnlyDictionary<string,double> changes)
    {
        if(original is null||changes is null||changes.Keys.Any(k=>!SupportedFields.Contains(k,StringComparer.Ordinal)))
            throw new DomainValidationException("Only explicit allowlisted ring optimization fields accepted. Size, stones, counts and style cannot be searched.");
        if(changes.Values.Any(v=>!Guard.IsFiniteValue(v)))throw new DomainValidationException("Finite values required.");
        double V(string name,double before)=>changes.TryGetValue(name,out var value)?value:before;
        Length L(string name,Length before)=>Length.From(V(name,before.Millimeters),LengthUnit.Millimeters);
        var s=original.Shank;var h=original.Head;var t=original.Stones;
        if(h.Kind==RingHeadKind.None&&changes.Keys.Any(k=>k.StartsWith("head.",StringComparison.Ordinal)))throw new DomainValidationException("No head exists; optimization must not invent one.");
        if(h.Kind!=RingHeadKind.Bezel&&changes.ContainsKey("head.bezelWallMm"))throw new DomainValidationException("Bezel wall search requires an existing bezel head.");
        if(t.Kind==StoneArrangementKind.None&&changes.Keys.Any(k=>k.StartsWith("stones.",StringComparison.Ordinal)))throw new DomainValidationException("No arrangement exists; optimization must not invent stones.");
        var result=new RingDesignParameters(original.Style,original.InnerDiameter,
            new RingShankParameters(s.Kind,L("shank.widthMm",s.Width),L("shank.thicknessMm",s.Thickness),V("shank.taperRatio",s.TaperRatio),s.SplitDistance,s.TwistDegrees,s.CurvatureRatio,s.Symmetric,s.CustomProfile),
            original.Shoulders,
            new RingHeadParameters(h.Kind,L("head.heightMm",h.HeightAboveShank),h.ProngCount==0?4:h.ProngCount,L("head.bezelWallMm",h.BezelWallThickness)),
            new StoneArrangementParameters(t.Kind,t.CenterStone,t.SideStone,t.HaloStone,t.HaloCount,L("stones.spacingMm",t.Spacing),t.Clearance,L("stones.heightAboveSeatMm",t.HeightAboveSeat),V("stones.arcDegrees",t.ArcDegrees),t.RowCount),
            original.Material,original.DisplayName,original.ParameterVersion);
        var validation=result.Validate(ModellingPrecision.DefaultFor(LengthUnit.Millimeters));
        if(!validation.IsValid)throw new DomainValidationException("Ring candidate fails existing ring/arrangement validation: "+string.Join("; ",validation.Errors.Select(e=>e.Message)));
        return result;
    }
}
/// <summary>Setting dimension and prong adapters preserve family/layout/count and do not infer engineering minima.</summary>
public static class SettingOptimizationRecipe
{
    public static SettingDimensions ApplyDimensions(SettingDimensions original,IReadOnlyDictionary<string,double> changes)
    {
        if(original is null||changes is null||changes.Keys.Any(k=>k is not ("wallMm" or "heightMm" or "clearanceMm" or "baseMm")))throw new DomainValidationException("Unsupported setting dimension search field.");
        double V(string k,double b)=>changes.TryGetValue(k,out var v)?v:b;
        return new SettingDimensions(V("wallMm",original.WallThickness),V("heightMm",original.Height),V("clearanceMm",original.Clearance),original.Tolerance,V("baseMm",original.BaseThickness));
    }
    public static ProngSettingConfiguration ApplyProngs(ProngSettingConfiguration original,IReadOnlyDictionary<string,double> changes)
    {
        if(original is null||changes is null||changes.Keys.Any(k=>k is not ("diameterMm" or "baseDiameterMm" or "heightMm" or "angleDegrees" or "tipLengthMm")))throw new DomainValidationException("Unsupported prong search field; count/layout/grip/features stay fixed.");
        var p=original.Prong;double V(string k,double b)=>changes.TryGetValue(k,out var v)?v:b;
        var dimensions=new ProngDimensions(V("diameterMm",p.DiameterMillimeters),V("baseDiameterMm",p.BaseDiameterMillimeters),V("heightMm",p.HeightAboveGirdleMillimeters),V("angleDegrees",p.AngleDegrees),V("tipLengthMm",p.TipLengthMillimeters)).Validated();
        return original with{Prong=dimensions};
    }
}
