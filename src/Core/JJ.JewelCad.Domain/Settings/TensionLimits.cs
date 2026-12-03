namespace JJ.JewelCad.Domain;

/// <summary>
/// Structural and material-limit reporting for tension settings. The geometry is a faithful model of the intended
/// shape, but it is explicitly NOT a structural or safety analysis: real tension settings depend on alloy fatigue
/// limits, work-hardening, stone fracture toughness and a press-fit interference that this system does not model.
/// </summary>
public static class TensionLimits
{
    /// <summary>Indicative minimum band cross-sections, published as guidance only — never a certification.</summary>
    public static IReadOnlyList<GeometryValidationIssue> Report(SettingDefinition definition, AdvancedSettingConfiguration configuration)
    {
        var notes = new List<GeometryValidationIssue>();
        var stone = definition.Stone;

        notes.Add(new GeometryValidationIssue("setting.tension.not_analysed",
            "TENSION SETTING — the model reproduces the intended geometry; no structural, fatigue or press-fit analysis "
            + "has been performed and no safety claim is made.", GeometryValidationSeverity.Warning));
        notes.Add(new GeometryValidationIssue("setting.tension.material",
            $"{stone.DisplayName}: a {stone.AverageDiameterMillimeters:0.00} mm stone in a {configuration.BandThicknessMillimeters:0.00} mm "
            + $"thick × {configuration.BandWidthMillimeters:0.00} mm wide band needs a hard, high-yield alloy (e.g. 950 platinum or "
            + "a hardened gold alloy) and a stone without internal inclusions; none of this is verified here.",
            GeometryValidationSeverity.Information));
        notes.Add(new GeometryValidationIssue("setting.tension.interference",
            "Real tension settings rely on a manufactured interference fit of roughly 0.02–0.05 mm; the generated geometry "
            + "is nominal and does not include that pre-load.", GeometryValidationSeverity.Information));

        if (stone.AverageDiameterMillimeters > 8d)
            notes.Add(new GeometryValidationIssue("setting.tension.stone_size",
                $"A {stone.AverageDiameterMillimeters:0.00} mm stone exceeds the usual 8 mm practical limit for tension settings; "
                + "a qualified structural review is mandatory.", GeometryValidationSeverity.Warning));
        if (configuration.BandThicknessMillimeters < 2.4d)
            notes.Add(new GeometryValidationIssue("setting.tension.band_thickness",
                $"A band thickness of {configuration.BandThicknessMillimeters:0.00} mm is below the 2.4 mm typically used for tension "
                + "bands; the geometry is still generated but the design is not recommended.", GeometryValidationSeverity.Warning));
        if (definition.Seat.Mode == StoneSeatMode.FullBezel)
            notes.Add(new GeometryValidationIssue("setting.tension.seat_mode",
                "A tension setting uses pressure contact, not a full bezel seat; the seat mode has been reported for review.",
                GeometryValidationSeverity.Warning));

        return notes.AsReadOnly();
    }
}
