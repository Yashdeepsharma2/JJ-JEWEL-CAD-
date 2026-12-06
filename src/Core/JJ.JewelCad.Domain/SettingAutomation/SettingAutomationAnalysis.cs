namespace JJ.JewelCad.Domain;

public sealed record SettingAutomationOption(string Id,string RequiredInputs,string Limitation);
/// <summary>Rule-based eligibility and recipe evidence, never inferred gemological measurements or fit certification.</summary>
public sealed class SettingAutomationAnalysis
{
    private SettingAutomationAnalysis(GemstoneDefinition stone,SettingStoneReference reference)
    {Stone=stone;Reference=reference;}
    public int SchemaVersion=>1;
    public GemstoneDefinition Stone{get;}public SettingStoneReference Reference{get;}
    public string MeasurementMethod=>"Dimensions and sampled outline from validated managed gemstone recipe, not independent physical measurements. Crown/girdle/pavilion positions use existing setting adapter conventions; geometric seating/fit requires separate inspection.";
    public IReadOnlyList<SettingAutomationOption> Options{get;}=Array.AsReadOnly(new[]{
        new SettingAutomationOption("prong","Explicit count, dimensions, seat, bearing, overlap, grip, tip and gallery/basket choice.","Existing 4/6/8 round-prong editor only; no individual prong adjustment here. Positions follow the recipe outline, not an inferred universal diameter."),
        new SettingAutomationOption("full-bezel","Explicit wall/height/rim/seat/clearance/bearing/overlap.","Existing full-bezel editor and contour engine only. Existing fixed base/tolerance disclosed by editor. No manufacturing-fit guarantee.")});
    public static SettingAutomationAnalysis FromVerifiedRecipe(GemstoneDefinition stone)
    {
        if(stone is null)throw new ArgumentNullException(nameof(stone));
        if(!Guid.TryParse(stone.Id,out _))throw new DomainValidationException("Stable managed gemstone identity required.");
        var validation=stone.Validate();if(!validation.IsValid)throw new DomainValidationException(string.Join("; ",validation.Errors.Select(e=>e.Message)));
        return new(stone,SettingStoneReference.FromGemstone(stone));
    }
}
