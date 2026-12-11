using JJ.JewelCad.Domain;

internal static class AutomationSafetyChecks
{
    internal static void Run()
    {
        var stone = GemstoneDefinition.Create("seat fixture", GemstoneCategory.Diamond, GemstoneShape.Round,
            GemstoneCut.RoundBrilliant, GemstoneDimensions.FromMillimeters(2, 2, 1));
        var reference = SettingStoneReference.FromGemstone(stone);
        var seat = StoneSeatParameters.DefaultFor(StoneSeatMode.FullBezel);
        foreach (var width in new[] { double.NaN, double.PositiveInfinity, 0d, -.1d, 6.1d })
            Refuse(() => StoneSeatEngine.Analyse(reference, seat, bearingWidthMillimeters: width));
        foreach (var count in new[] { -1, 25, int.MaxValue })
            Refuse(() => StoneSeatEngine.Analyse(reference, seat, bearingCount: count));
        Refuse(() => StoneSeatEngine.Analyse(reference, seat, new[] { double.NaN }));
        Refuse(() => StoneSeatEngine.Analyse(reference, seat, new[] { 0d, Math.PI * 2d }));
        Refuse(() => StoneSeatEngine.Analyse(reference, seat, Enumerable.Range(0, 25).Select(i => (double)i).ToArray()));
        var analysis = StoneSeatEngine.Analyse(reference, seat, new[] { 0d, Math.PI });
        if (analysis.Bearings.Count != 2) throw new InvalidOperationException("Explicit bearing directions changed.");

        var flat = PaveFieldLayout.Build(2, 3, 1, .2, 1.2, 20, 0);
        if (PaveFieldLayout.CheckStoneCollisions(flat, .1).Count != 0)
            throw new InvalidOperationException("Separated rotated placement refused.");
        Refuse(() => PaveFieldLayout.CheckStoneCollisions(new[] { flat[0] with { SurfaceNormalZ = 0 } }, 0));
        Refuse(() => PaveFieldLayout.BuildBeads(new[] { flat[0] with { SurfaceNormalX = 2 } }, .2, true));
        if (PaveFieldLayout.CheckStoneCollisions(PaveFieldLayout.Build(2, 2, 1, 0, .35, 0, 0), 0).Count == 0)
            throw new InvalidOperationException("Dense overlapping placement not diagnosed.");
        var definitions = new[] {
            new ParametricParameterDefinition("a", ParametricParameterKind.Number, ParametricParameterValue.FromNumber(2)),
            new ParametricParameterDefinition("b", ParametricParameterKind.Number, ParametricParameterValue.FromNumber(1)),
            new ParametricParameterDefinition("ratio", ParametricParameterKind.Number, ParametricParameterValue.FromNumber(2),
                dependencies: new[] { "a", "b" }, formula: ParameterFormulaKind.Divide)
        };
        Refuse(() => new ParametricDesignModel("design", "component", 1, new[] { definitions[0], definitions[0] }));
        var model = new ParametricDesignModel("design", "component", 1, definitions);
        var events = 0;
        model.ParametersChanged += (_, _) => events++;
        var success = model.TrySetValues(new Dictionary<string, ParametricParameterValue> {
            ["a"] = ParametricParameterValue.FromNumber(6), ["b"] = ParametricParameterValue.FromNumber(2) }, 0);
        if (!success.Succeeded || model.Revision != 1 || events != 1 || model.GetValue("ratio").AsNumber() != 3)
            throw new InvalidOperationException("Atomic dependency recompute failed.");
        var bad = model.TrySetValues(new Dictionary<string, ParametricParameterValue> {
            ["a"] = ParametricParameterValue.FromNumber(9), ["b"] = ParametricParameterValue.FromNumber(0) }, 1);
        if (bad.Succeeded || model.Revision != 1 || model.GetValue("a").AsNumber() != 6 || events != 1)
            throw new InvalidOperationException("Failed recompute partially committed.");
        if (model.TrySetValues(new Dictionary<string, ParametricParameterValue>(), 0).Succeeded)
            throw new InvalidOperationException("Stale edit accepted.");
        if (model.TrySetValues(new Dictionary<string, ParametricParameterValue> { ["ratio"] = ParametricParameterValue.FromNumber(7) }, 1).Succeeded)
            throw new InvalidOperationException("Derived override silently accepted.");
        var restored = ParametricDesignModel.Restore(definitions, model.CreateSnapshot());
        if (restored.Revision != 1 || restored.GetValue("ratio").AsNumber() != 3)
            throw new InvalidOperationException("Atomic state did not round-trip.");
        Console.WriteLine("PASS: explicit seat bounds/directions and atomic revision-bound parameter edits; synthetic only, no native fit certification.");
    }
    private static void Refuse(Action action)
    {
        try { action(); } catch (DomainValidationException) { return; }
        throw new InvalidOperationException("Unsafe automation input accepted.");
    }
}
