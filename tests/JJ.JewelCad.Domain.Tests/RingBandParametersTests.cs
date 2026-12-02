using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class RingBandParametersTests
{
    private static readonly ModellingPrecision Precision =
        new(Length.From(0.01d, LengthUnit.Millimeters), 3, LengthUnit.Millimeters);

    [Fact]
    public void FlatBand_AcceptsPositiveDimensionsAndCalculatesCircumferenceAndOuterDiameter()
    {
        var parameters = Create(18d, 2.5d, 1.6d, JewelleryProfileKind.Flat);

        var result = parameters.Validate(Precision);

        Assert.True(result.IsValid);
        Assert.Equal(Math.PI * 18d, parameters.InnerCircumference.Millimeters, 10);
        Assert.Equal(21.2d, parameters.OuterDiameter.Millimeters, 10);
    }

    [Theory]
    [InlineData(0d, 2d, 1d)]
    [InlineData(18d, -2d, 1d)]
    [InlineData(18d, 2d, 0d)]
    [InlineData(18d, 0.001d, 1d)]
    public void InvalidDimensions_AreRejectedWithValidationIssues(double diameter, double width, double thickness)
    {
        var parameters = Create(diameter, width, thickness, JewelleryProfileKind.Flat);

        var result = parameters.Validate(Precision);

        Assert.False(result.IsValid);
        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void RoundAndSquareProfiles_RequireMatchingWidthAndRadialThickness()
    {
        var round = Create(18d, 3d, 2d, JewelleryProfileKind.Round).Validate(Precision);
        var square = Create(18d, 3d, 2d, JewelleryProfileKind.Square).Validate(Precision);

        Assert.Contains(round.Errors, issue => issue.Code == "ring.round_profile.equal_dimensions");
        Assert.Contains(square.Errors, issue => issue.Code == "ring.square_profile.equal_dimensions");
    }

    [Fact]
    public void TaperedProfile_RequiresBoundedPositiveRatio()
    {
        var profile = new JewelleryProfileDefinition("taper", JewelleryProfileKind.Tapered, 0.2d);
        Assert.True(Create(18d, 3d, 1.5d, profile).Validate(Precision).IsValid);
        Assert.Throws<DomainValidationException>(() => new JewelleryProfileDefinition("bad", JewelleryProfileKind.Tapered, 0d));
        Assert.Throws<DomainValidationException>(() => new JewelleryProfileDefinition("bad", JewelleryProfileKind.Flat, 0.2d));
    }

    [Fact]
    public void CustomClosedProfile_RejectsSelfIntersectionAndAcceptsSimplePolygon()
    {
        var simple = new JewelleryProfileDefinition("custom-simple", JewelleryProfileKind.CustomClosed, customVertices: new[]
        {
            new ProfileVertex(0.1d, -0.4d), new ProfileVertex(0.9d, -0.4d),
            new ProfileVertex(0.9d, 0.4d), new ProfileVertex(0.1d, 0.4d)
        });
        var selfIntersecting = new JewelleryProfileDefinition("custom-cross", JewelleryProfileKind.CustomClosed, customVertices: new[]
        {
            new ProfileVertex(0.1d, -0.4d), new ProfileVertex(0.9d, 0.4d),
            new ProfileVertex(0.9d, -0.4d), new ProfileVertex(0.1d, 0.4d)
        });

        Assert.True(simple.Validate().IsValid);
        Assert.Contains(selfIntersecting.Validate().Errors, issue => issue.Code == "profile.self_intersection");
    }

    private static RingBandParameters Create(double diameter, double width, double thickness, JewelleryProfileKind kind) =>
        Create(diameter, width, thickness, new JewelleryProfileDefinition("profile-1", kind));

    private static RingBandParameters Create(double diameter, double width, double thickness, JewelleryProfileDefinition profile) =>
        new(Length.From(diameter, LengthUnit.Millimeters),
            Length.From(width, LengthUnit.Millimeters),
            Length.From(thickness, LengthUnit.Millimeters),
            profile);
}
