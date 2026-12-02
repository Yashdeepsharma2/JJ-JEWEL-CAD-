using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class ParametricDesignModelTests
{
    [Fact]
    public void ParameterChange_RecomputesDependenciesAtomicallyAndNotifiesListeners()
    {
        var model = CreateRingParameterModel();
        ParametricParametersChangedEventArgs? observed = null;
        model.ParametersChanged += (_, args) => observed = args;

        var result = model.TrySetValue("innerDiameter", ParametricParameterValue.FromLength(Length.From(20d, LengthUnit.Millimeters)));

        Assert.True(result.Succeeded);
        Assert.Equal(1, result.Revision);
        Assert.Equal(20d, model.GetValue("innerDiameter").AsLength().Millimeters, 10);
        Assert.Equal(20d * Math.PI, model.GetValue("innerCircumference").AsLength().Millimeters, 10);
        Assert.NotNull(observed);
        Assert.Contains("innerDiameter", observed!.ChangedParameterNames);
        Assert.Contains("innerCircumference", observed.ChangedParameterNames);
    }

    [Fact]
    public void InvalidUpdate_LeavesPriorValuesAndRevisionUntouched()
    {
        var model = CreateRingParameterModel();
        var before = model.CreateSnapshot();

        var result = model.TrySetValue("innerDiameter", ParametricParameterValue.FromLength(Length.From(5d, LengthUnit.Millimeters)));

        Assert.False(result.Succeeded);
        Assert.Equal(0, result.Revision);
        Assert.Equal(before.Values["innerDiameter"], model.GetValue("innerDiameter"));
        Assert.Equal(before.Values["innerCircumference"], model.GetValue("innerCircumference"));
    }

    [Fact]
    public void DerivedParameters_CannotBeEditedDirectly()
    {
        var model = CreateRingParameterModel();

        var result = model.TrySetValue("innerCircumference", ParametricParameterValue.FromLength(Length.From(50d, LengthUnit.Millimeters)));

        Assert.False(result.Succeeded);
        Assert.Equal(0, model.Revision);
    }

    [Fact]
    public void SnapshotRestore_RecomputesAndChecksDerivedValues()
    {
        var model = CreateRingParameterModel();
        Assert.True(model.TrySetValue("innerDiameter", ParametricParameterValue.FromLength(Length.From(20d, LengthUnit.Millimeters))).Succeeded);
        var snapshot = model.CreateSnapshot();

        var restored = ParametricDesignModel.Restore(RingDefinitions(), snapshot);

        Assert.Equal(model.DesignId, restored.DesignId);
        Assert.Equal(model.ComponentId, restored.ComponentId);
        Assert.Equal(model.Revision, restored.Revision);
        Assert.Equal(model.GetValue("innerCircumference"), restored.GetValue("innerCircumference"));
    }

    [Fact]
    public void Restore_RejectsTamperedDerivedState()
    {
        var model = CreateRingParameterModel();
        var values = model.CreateSnapshot().Values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        values = new Dictionary<string, ParametricParameterValue>(values)
        {
            ["innerCircumference"] = ParametricParameterValue.FromLength(Length.From(1d, LengthUnit.Millimeters))
        };
        var snapshot = new ParametricModelSnapshot("design-1", "ring-1", 1, 0, DateTimeOffset.UtcNow, values);

        Assert.Throws<DomainValidationException>(() => ParametricDesignModel.Restore(RingDefinitions(), snapshot));
    }

    [Fact]
    public void DefinitionGraph_RejectsCyclesAndUnknownDependencies()
    {
        var first = new ParametricParameterDefinition("first", ParametricParameterKind.Number, ParametricParameterValue.FromNumber(2d),
            dependencies: new[] { "second", "input" }, formula: ParameterFormulaKind.Add);
        var second = new ParametricParameterDefinition("second", ParametricParameterKind.Number, ParametricParameterValue.FromNumber(3d),
            dependencies: new[] { "first", "input" }, formula: ParameterFormulaKind.Add);
        var unknown = new ParametricParameterDefinition("unknown", ParametricParameterKind.Number, ParametricParameterValue.FromNumber(2d),
            dependencies: new[] { "missing", "input" }, formula: ParameterFormulaKind.Add);

        Assert.Throws<DomainValidationException>(() => new ParametricDesignModel("d", "c", 1, new[] { first, second, NumberInput("input", 1d) }));
        Assert.Throws<DomainValidationException>(() => new ParametricDesignModel("d", "c", 1, new[] { NumberInput("input", 1d), unknown }));
    }

    [Fact]
    public void DivisionByZero_DoesNotPartiallyApplyInputChange()
    {
        var definitions = new[]
        {
            NumberInput("numerator", 10d),
            NumberInput("denominator", 2d),
            new ParametricParameterDefinition("ratio", ParametricParameterKind.Number, ParametricParameterValue.FromNumber(5d),
                dependencies: new[] { "numerator", "denominator" }, formula: ParameterFormulaKind.Divide)
        };
        var model = new ParametricDesignModel("design-1", "component-1", 1, definitions);

        var result = model.TrySetValue("denominator", ParametricParameterValue.FromNumber(0d));

        Assert.False(result.Succeeded);
        Assert.Equal(2d, model.GetValue("denominator").AsNumber());
        Assert.Equal(5d, model.GetValue("ratio").AsNumber());
    }

    private static ParametricDesignModel CreateRingParameterModel() =>
        new("design-1", "ring-1", 1, RingDefinitions());

    private static ParametricParameterDefinition[] RingDefinitions() => new[]
    {
        new ParametricParameterDefinition(
            "innerDiameter",
            ParametricParameterKind.Length,
            ParametricParameterValue.FromLength(Length.From(18d, LengthUnit.Millimeters)),
            ParametricParameterValue.FromLength(Length.From(10d, LengthUnit.Millimeters)),
            ParametricParameterValue.FromLength(Length.From(40d, LengthUnit.Millimeters))),
        new ParametricParameterDefinition(
            "innerCircumference",
            ParametricParameterKind.Length,
            ParametricParameterValue.FromLength(Length.From(18d * Math.PI, LengthUnit.Millimeters)),
            dependencies: new[] { "innerDiameter" },
            formula: ParameterFormulaKind.CircumferenceFromDiameter)
    };

    private static ParametricParameterDefinition NumberInput(string name, double value) =>
        new(name, ParametricParameterKind.Number, ParametricParameterValue.FromNumber(value));

}
