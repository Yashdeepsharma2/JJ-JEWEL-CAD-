namespace JJ.JewelCad.Domain.AiDesign;

public sealed record JewelleryComponentNode(string Id, IReadOnlyList<string> DependsOn);
public sealed record JewelleryCompilation(
    JewelleryDesignSpecification Specification, RingBandParameters Shank, GemstoneDefinition Stone,
    SettingDefinition Setting, IReadOnlyList<JewelleryComponentNode> Components,
    IReadOnlyList<string> ExecutionBlockers);

/// <summary>Pure compilation only. It cannot issue an IPC request, approve a plan or alter a document.</summary>
public static class JewellerySpecificationCompiler
{
    public static JewelleryCompilation Compile(JewelleryDesignSpecification spec, bool assumptionsApproved)
    {
        if (spec is null) throw new ArgumentNullException(nameof(spec));
        if (spec.Unknowns.Count != 0) throw new DomainValidationException("Clarification is required before compilation.");
        if (spec.Assumptions.Count != 0 && !assumptionsApproved)
            throw new DomainValidationException("Explicit assumption approval is required.");
        var band = new RingBandParameters(Length.From(spec.InnerDiameterMm, LengthUnit.Millimeters),
            Length.From(spec.ShankWidthMm, LengthUnit.Millimeters), Length.From(spec.ShankThicknessMm, LengthUnit.Millimeters),
            new JewelleryProfileDefinition("ai-shank-v1", spec.ShankProfile, spec.TaperRatio));
        var validation = band.Validate(ModellingPrecision.DefaultFor(LengthUnit.Millimeters));
        if (!validation.IsValid) throw new DomainValidationException(validation.Errors[0].Message);

        // Cut proportions govern actual height in the existing engine; never silently ignore the requested height.
        var defaults = GemstoneCutProfiles.MixedCut.CreateDefaults();
        var depth = spec.StoneHeightMm / ((spec.StoneLengthMm + spec.StoneWidthMm) / 2) * 100;
        var cut = defaults with { PavilionDepthPercentage = depth - defaults.CrownHeightPercentage - defaults.GirdleThicknessPercentage };
        var stone = GemstoneDefinition.Create(spec.Name + " centre", GemstoneCategory.Other, GemstoneShape.Oval,
            GemstoneCut.MixedCut, GemstoneDimensions.FromMillimeters(spec.StoneLengthMm, spec.StoneWidthMm, spec.StoneHeightMm), cut);
        var stoneValidation = stone.Validate();
        if (!stoneValidation.IsValid) throw new DomainValidationException(stoneValidation.Errors[0].Message);
        var prong = new ProngDimensions(spec.ProngDiameterMm, spec.ProngBaseDiameterMm, spec.ProngHeightMm, 0, spec.ProngTipLengthMm);
        var config = new ProngSettingConfiguration(ProngStyle.Round, spec.ProngCount, prong,
            ProngTipShape.Rounded, ProngBaseShape.Straight, spec.GripMm, true, false);
        var seat = new StoneSeatParameters(StoneSeatMode.GirdleBearings, spec.SeatDepthMm, spec.BearingWidthMm, spec.GirdleOverlapMm, true);
        var setting = SettingDefinition.Create(spec.Name + " setting", SettingStoneReference.FromGemstone(stone), config, seat);
        var prefix = spec.DesignId.ToString("N");
        return new JewelleryCompilation(spec, band, stone, setting, Array.AsReadOnly(new[] {
            new JewelleryComponentNode(prefix + "/shank", Array.Empty<string>()),
            new JewelleryComponentNode(prefix + "/centre", Array.Empty<string>()),
            new JewelleryComponentNode(prefix + "/setting", new[] { prefix + "/shank", prefix + "/centre" })
        }), Array.AsReadOnly(new[] {
            "Pure compilation is not execution authority: a reviewed host composite adapter must verify placement, connectivity and commit atomically.",
            "Host must verify connected metal, explicit prong layout, stable identities and separate stone; alloy metadata/display is not certified physical material assignment."
        }));
    }
}
