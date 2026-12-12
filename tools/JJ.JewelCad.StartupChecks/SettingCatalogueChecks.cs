using JJ.JewelCad.Domain;

internal static class SettingCatalogueChecks
{
    public static void Run()
    {
        var stones = PaveFieldLayout.Build(1, 2, 1, .2, 1, 0, 0);
        if (stones.Count != 2 || PaveFieldLayout.CheckStoneCollisions(stones, .2).Count != 0)
            throw new InvalidOperationException("Valid bounded pavé spacing refused.");
        if (PaveFieldLayout.CheckStoneCollisions(stones, .3).Count == 0)
            throw new InvalidOperationException("Pavé clearance violation not reported.");
        foreach (var gap in new[] { double.NaN, double.PositiveInfinity, -.1 })
        {
            Refuse(() => PaveFieldLayout.CheckStoneCollisions(stones, gap));
            Refuse(() => PaveFieldLayout.CheckBeadClearance(stones, Array.Empty<PaveBeadPosition>(), gap));
        }
        var malformed = new[] { stones[0] with { X = double.NaN } };
        Refuse(() => PaveFieldLayout.CheckStoneCollisions(malformed, 0));
        Refuse(() => PaveFieldLayout.BuildBeads(malformed, .2, true));
        Refuse(() => PaveFieldLayout.CheckStoneCollisions(Enumerable.Repeat(stones[0], 481).ToArray(), 0));
        var invalidBead = new PaveBeadPosition(0, 0, 0, .1, 0, 99, 0, 0, 1);
        Refuse(() => PaveFieldLayout.CheckBeadClearance(stones, new[] { invalidBead }, 0));
        foreach (var gap in new[] { double.NaN, double.PositiveInfinity, -.1 })
        {
            Refuse(() => ChannelStoneRun.Straight(2, 1, 1, gap, 0));
            Refuse(() => ChannelStoneRun.Curved(2, 1, 1, gap, 10, 90, 0));
        }
        Refuse(() => ChannelStoneRun.Straight(2, 1, 1, .2, double.NaN));
        Refuse(() => ChannelStoneRun.Curved(2, 1, 1, .2, 10, 90, double.PositiveInfinity));
        var curved = ChannelStoneRun.Curved(3, 1, 1, .2, 3, 120, 0);
        for (var i = 1; i < curved.Count; i++)
        {
            var dx = curved[i].CentreX - curved[i - 1].CentreX;
            var dy = curved[i].CentreY - curved[i - 1].CentreY;
            if (Math.Abs(Math.Sqrt(dx * dx + dy * dy) - 1.2) > 1e-10)
                throw new InvalidOperationException("Curved stone chord clearance changed.");
        }
        Refuse(() => ChannelStoneRun.Curved(1, 2, 2, 0, 3, 10, 0));
        Refuse(() => ChannelStoneRun.Curved(2, 2, 2, .1, .5, 180, 0));
        Refuse(() => GemstoneCaratCalculator.FromGeometryVolume(10, GemstoneCategory.Diamond, new GemstoneDimensions(double.NaN, 2, 1)));
        var ruby = GemstoneDefinition.Create("fixture", GemstoneCategory.Ruby, GemstoneShape.Round,
            GemstoneCut.RoundBrilliant, GemstoneDimensions.FromMillimeters(2, 2, 1));
        Refuse(() => GemstoneCaratCalculator.FromDimensions(ruby));
        var dimensions = GemstoneDimensions.FromMillimeters(2, 2, 1);
        Refuse(() => GemstoneCaratCalculator.FromGeometryVolume(10, GemstoneCategory.Other, dimensions));
        Refuse(() => GemstoneCaratCalculator.FromGeometryVolume(10, GemstoneCategory.Other, dimensions, 3, " "));
        var sourced = GemstoneCaratCalculator.FromGeometryVolume(10, GemstoneCategory.Other, dimensions, 3, "Synthetic density fixture");
        if (Math.Abs(sourced.WeightGrams - .03) > 1e-12 || !sourced.IsApproximation || sourced.DensitySource != "Synthetic density fixture")
            throw new InvalidOperationException("Sourced volume/density estimate lost units or approximation label.");
        var recorded = GemstoneCaratCalculator.FromRecordedWeight(1, GemstoneCategory.Other, dimensions);
        if (recorded.Method != CaratEstimateMethod.RecordedWeight || recorded.WeightGrams != .2)
            throw new InvalidOperationException("Recorded weight must not depend on placeholder density.");
        Console.WriteLine("PASS: pavé invalid-clearance/data bounds and unknown-species sourced-density requirements; no native contact/manufacturability certification.");
    }

    private static void Refuse(Action action)
    {
        try { action(); }
        catch (DomainValidationException) { return; }
        throw new InvalidOperationException("Unsafe setting/catalogue input accepted.");
    }
}
