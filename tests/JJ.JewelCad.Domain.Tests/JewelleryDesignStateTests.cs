using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class JewelleryDesignStateTests
{
    [Fact]
    public void Design_StableComponentIdsAndVersionedUpsertsArePreserved()
    {
        var timestamp = DateTimeOffset.UtcNow;
        var design = new JewelleryDesign("design-1", "Everyday band", 1, timestamp, timestamp, new JewelleryDesignMetadata("test"));
        var component = CreateComponent("component-1", ComponentRegenerationStatus.Current, Parameters(18d), Array.Empty<GeometryReference>());

        design.UpsertComponent(component);
        design.UpsertComponent(component.WithStatus(ComponentRegenerationStatus.Dirty));

        Assert.Equal(3, design.Version);
        Assert.Single(design.Components);
        Assert.True(design.TryGetComponent("component-1", out var stored));
        Assert.Equal(ComponentRegenerationStatus.Dirty, stored!.RegenerationStatus);
        Assert.True(design.RemoveComponent("component-1"));
        Assert.Equal(4, design.Version);
    }

    [Fact]
    public void ComponentFingerprint_IsDeterministicAndParameterEditsMarkGeometryDirty()
    {
        var references = new[]
        {
            new GeometryReference("42", Guid.NewGuid().ToString("D"), GeometryRepresentationKind.Solid, "component-1", DateTimeOffset.UtcNow)
        };
        var firstValues = Parameters(18d);
        var reorderedValues = new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal)
        {
            ["bandWidth"] = firstValues["bandWidth"],
            ["innerDiameter"] = firstValues["innerDiameter"]
        };
        var first = CreateComponent("component-1", ComponentRegenerationStatus.Current, firstValues, references);
        var reordered = CreateComponent("component-1", ComponentRegenerationStatus.Current, reorderedValues, references);

        var edited = first.WithParameters(Parameters(19d), 2);

        Assert.Equal(first.ParameterFingerprint, reordered.ParameterFingerprint);
        Assert.NotEqual(first.ParameterFingerprint, edited.ParameterFingerprint);
        Assert.Equal(ComponentRegenerationStatus.Dirty, edited.RegenerationStatus);
        Assert.Equal("component-1", edited.GeometryReferences[0].ComponentId);
        Assert.Equal(first.GeometryReferences[0].RhinoObjectId, edited.GeometryReferences[0].RhinoObjectId);
    }

    [Fact]
    public void Component_RejectsGeometryReferencesBelongingToAnotherComponent()
    {
        var reference = new GeometryReference("42", Guid.NewGuid().ToString("D"), GeometryRepresentationKind.Solid, "other-component", DateTimeOffset.UtcNow);

        Assert.Throws<DomainValidationException>(() => CreateComponent(
            "component-1", ComponentRegenerationStatus.Current, Parameters(18d), new[] { reference }));
    }

    [Fact]
    public void FailedRegenerationResult_CannotClaimGeometryChangedOrLoseItsValidationReport()
    {
        var validation = new GeometryValidationResult(new[]
        {
            new GeometryValidationIssue("ring.invalid", "Radial thickness exceeds the active safety limit.", GeometryValidationSeverity.Error)
        });

        var result = JewelleryModellingResult.Failure("operation-1", "ring.validation.failed", "Ring dimensions are invalid.", validation);

        Assert.False(result.Succeeded);
        Assert.False(result.GeometryChanged);
        Assert.NotEmpty(result.Validation.Errors);
        Assert.Empty(result.GeometryReferences);
    }

    private static JewelleryDesignComponent CreateComponent(
        string componentId,
        ComponentRegenerationStatus status,
        IDictionary<string, ParametricParameterValue> parameters,
        IEnumerable<GeometryReference> references) =>
        new("design-1", componentId, "RingBand", "Band", 1, status, parameters, references);

    private static Dictionary<string, ParametricParameterValue> Parameters(double innerDiameter) => new(StringComparer.Ordinal)
    {
        ["innerDiameter"] = ParametricParameterValue.FromLength(Length.From(innerDiameter, LengthUnit.Millimeters)),
        ["bandWidth"] = ParametricParameterValue.FromLength(Length.From(2.2d, LengthUnit.Millimeters))
    };
}
