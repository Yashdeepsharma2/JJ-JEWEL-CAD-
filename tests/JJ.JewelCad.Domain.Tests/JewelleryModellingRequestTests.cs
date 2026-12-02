using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class JewelleryModellingRequestTests
{
    private static RingBandParameters CreateBandParameters() =>
        new(
            Length.From(17.0d, LengthUnit.Millimeters),
            Length.From(4.0d, LengthUnit.Millimeters),
            Length.From(1.8d, LengthUnit.Millimeters),
            new JewelleryProfileDefinition("profile-default", JewelleryProfileKind.Rounded));

    [Fact]
    public void CreateRingBand_RequiresOneTimeApprovalAndParameters()
    {
        var parameters = CreateBandParameters();

        Assert.Throws<DomainValidationException>(() => new JewelleryModellingRequest(
            JewelleryModellingOperationKind.CreateRingBand,
            "42", "revision-1", "design-1", "component-1",
            approvalId: null,
            ringBandParameters: parameters));

        Assert.Throws<DomainValidationException>(() => new JewelleryModellingRequest(
            JewelleryModellingOperationKind.CreateRingBand,
            "42", "revision-1", "design-1", "component-1",
            approvalId: new string('a', 63),
            ringBandParameters: parameters));

        Assert.Throws<ArgumentNullException>(() => new JewelleryModellingRequest(
            JewelleryModellingOperationKind.CreateRingBand,
            "42", "revision-1", "design-1", "component-1",
            approvalId: new string('a', 64),
            ringBandParameters: null));

        var valid = new JewelleryModellingRequest(
            JewelleryModellingOperationKind.CreateRingBand,
            "42", "revision-1", "design-1", "component-1",
            approvalId: new string('a', 64),
            ringBandParameters: parameters);
        Assert.Equal(JewelleryModellingOperationKind.CreateRingBand, valid.Operation);
        Assert.Equal(new string('a', 64), valid.ApprovalId);
    }

    [Fact]
    public void InspectRingBand_RejectsApprovalTokensAndParameters()
    {
        var parameters = CreateBandParameters();

        Assert.Throws<DomainValidationException>(() => new JewelleryModellingRequest(
            JewelleryModellingOperationKind.InspectRingBand,
            "42", "revision-1", "design-1", "component-1",
            approvalId: new string('a', 64)));

        Assert.Throws<DomainValidationException>(() => new JewelleryModellingRequest(
            JewelleryModellingOperationKind.InspectRingBand,
            "42", "revision-1", "design-1", "component-1",
            approvalId: null,
            ringBandParameters: parameters));

        var inspect = new JewelleryModellingRequest(
            JewelleryModellingOperationKind.InspectRingBand,
            "42", "revision-1", "design-1", "component-1");
        Assert.Null(inspect.ApprovalId);
        Assert.Null(inspect.RingBandParameters);
    }

    [Fact]
    public void Approval_MustBeHexadecimal()
    {
        Assert.Throws<DomainValidationException>(() => new JewelleryModellingRequest(
            JewelleryModellingOperationKind.RegenerateRingBand,
            "42", "revision-1", "design-1", "component-1",
            approvalId: new string('z', 64),
            ringBandParameters: CreateBandParameters()));
    }

    [Fact]
    public void RingBandParameters_RoundTripsDisplayNameAndParameterVersionForPersistence()
    {
        var defaulted = CreateBandParameters();
        Assert.Equal("Ring band", defaulted.DisplayName);
        Assert.Equal(1, defaulted.ParameterVersion);

        var named = new RingBandParameters(
            defaulted.InnerDiameter, defaulted.BandWidth, defaulted.RadialThickness,
            defaulted.Profile, "Wedding band", 7);
        Assert.Equal("Wedding band", named.DisplayName);
        Assert.Equal(7, named.ParameterVersion);

        Assert.Throws<DomainValidationException>(() => new RingBandParameters(
            defaulted.InnerDiameter, defaulted.BandWidth, defaulted.RadialThickness,
            defaulted.Profile, "Invalid", 0));
        Assert.Throws<DomainValidationException>(() => new RingBandParameters(
            defaulted.InnerDiameter, defaulted.BandWidth, defaulted.RadialThickness,
            defaulted.Profile, "Invalid", 1001));
    }

    [Fact]
    public void SuccessfulGeometryChangingResult_RequiresActualReferences()
    {
        Assert.Throws<DomainValidationException>(() => JewelleryModellingResult.Success(
            "operation-1",
            "revision-2",
            Array.Empty<GeometryReference>(),
            GeometryValidationResult.Valid,
            geometryChanged: true));

        var reference = new GeometryReference("42", Guid.NewGuid().ToString("D"),
            GeometryRepresentationKind.Solid, "component-1", DateTimeOffset.UtcNow);
        var success = JewelleryModellingResult.Success(
            "operation-1",
            "revision-2",
            new[] { reference },
            GeometryValidationResult.Valid,
            geometryChanged: true);
        Assert.True(success.Succeeded);
        Assert.True(success.OutcomeKnown);
        Assert.Single(success.GeometryReferences);
    }

    [Fact]
    public void FailedResult_RequiresStructuredError()
    {
        Assert.Throws<DomainValidationException>(() => JewelleryModellingResult.Failure(
            "operation-1", "", "missing code"));
        Assert.Throws<DomainValidationException>(() => JewelleryModellingResult.Failure(
            "operation-1", "code", "   "));

        var failure = JewelleryModellingResult.Failure(
            "operation-1", "ring.validation.failed", "Ring dimensions are invalid.", geometryChanged: false, outcomeKnown: true);
        Assert.False(failure.Succeeded);
        Assert.True(failure.OutcomeKnown);
        Assert.False(failure.GeometryChanged);
    }
}
