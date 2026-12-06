namespace JJ.JewelCad.Domain;

/// <summary>Allowlisted family-preserving parameter changes. Keeps stone links, counts, style, seats and decorative features fixed.</summary>
public static class SettingFamilyOptimization
{
    public static SettingDefinition Apply(SettingDefinition original,IReadOnlyDictionary<string,double> changes)
    {
        if(original is null||changes is null||changes.Count==0||changes.Count>6||changes.Values.Any(v=>!Guard.IsFiniteValue(v)))
            throw new DomainValidationException("One to six explicit finite setting changes required.");
        double V(string name,double before)=>changes.TryGetValue(name,out var value)?value:before;
        void Only(params string[] names){if(changes.Keys.Any(k=>!names.Contains(k,StringComparer.Ordinal)))throw new DomainValidationException("Field is not supported by this setting family; counts/style/seat/features cannot change.");}
        ISettingConfiguration configuration;
        switch(original.Configuration)
        {
            case BezelSettingConfiguration b:
                Only("wallMm","heightMm","rimMm","clearanceMm");
                configuration=b with{WallThicknessMillimeters=V("wallMm",b.WallThicknessMillimeters),HeightMillimeters=V("heightMm",b.HeightMillimeters),RimThicknessMillimeters=V("rimMm",b.RimThicknessMillimeters),ClearanceMillimeters=V("clearanceMm",b.ClearanceMillimeters)};break;
            case ChannelSettingConfiguration c:
                Only("wallMm","heightMm","floorMm","spacingMm");
                configuration=c with{WallThicknessMillimeters=V("wallMm",c.WallThicknessMillimeters),WallHeightMillimeters=V("heightMm",c.WallHeightMillimeters),FloorThicknessMillimeters=V("floorMm",c.FloorThicknessMillimeters),StoneSpacingMillimeters=V("spacingMm",c.StoneSpacingMillimeters)};break;
            case PaveSettingConfiguration p:
                Only("spacingMm","rowSpacingMm","beadMm","rotationDegrees");
                configuration=p with{StoneSpacingMillimeters=V("spacingMm",p.StoneSpacingMillimeters),RowSpacingMillimeters=V("rowSpacingMm",p.RowSpacingMillimeters),BeadDiameterMillimeters=V("beadMm",p.BeadDiameterMillimeters),PatternRotationDegrees=V("rotationDegrees",p.PatternRotationDegrees)};break;
            case ProngSettingConfiguration p:
                configuration=SettingOptimizationRecipe.ApplyProngs(p,changes);break;
            default:throw new DomainValidationException("This setting family has no optimization adapter; no fallback family is substituted.");
        }
        var issues=configuration.Validate();
        if(issues.Any(i=>i.Severity==GeometryValidationSeverity.Error))throw new DomainValidationException(string.Join("; ",issues.Where(i=>i.Severity==GeometryValidationSeverity.Error).Select(i=>i.Message)));
        return original.WithConfiguration(configuration,"Explicit bounded optimizer candidate; not approved or manufacturing-certified.","optimizer");
    }
}
