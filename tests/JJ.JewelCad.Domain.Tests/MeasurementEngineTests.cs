using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class MeasurementEngineTests
{
    [Theory]
    [InlineData(25.4, LengthUnit.Millimeters, 1d)]
    [InlineData(2.54, LengthUnit.Centimeters, 1d)]
    [InlineData(0.0254, LengthUnit.Meters, 1d)]
    [InlineData(1d, LengthUnit.Inches, 25.4d)]
    [InlineData(1d, LengthUnit.Feet, 304.8d)]
    public void Length_ConvertsThroughCanonicalMillimeters(double value, LengthUnit unit, double expectedMillimeters)
    {
        var length = Length.From(value, unit);

        Assert.Equal(expectedMillimeters, length.Millimeters, 10);
        Assert.Equal(value, length.In(unit), 10);
    }

    [Theory]
    [InlineData("Millimeters", LengthUnit.Millimeters)]
    [InlineData("cm", LengthUnit.Centimeters)]
    [InlineData("Metres", LengthUnit.Meters)]
    [InlineData("inches", LengthUnit.Inches)]
    [InlineData("Feet", LengthUnit.Feet)]
    public void DocumentUnits_AreDetectedWithoutChangingDocumentSettings(string documentUnits, LengthUnit expected)
    {
        Assert.True(LengthUnitConverter.TryFromDocumentUnits(documentUnits, out var actual));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void UnsupportedDocumentUnits_AreReportedRatherThanSilentlyAssumed()
    {
        Assert.False(LengthUnitConverter.TryFromDocumentUnits("Furlongs", out _));
        Assert.Throws<DomainValidationException>(() => LengthUnitConverter.FromDocumentUnits(1d, "Furlongs"));
    }

    [Fact]
    public void Length_RejectsNonFiniteValuesAndOverflow()
    {
        Assert.Throws<DomainValidationException>(() => Length.From(double.NaN, LengthUnit.Millimeters));
        Assert.Throws<DomainValidationException>(() => Length.From(double.PositiveInfinity, LengthUnit.Inches));
        Assert.Throws<DomainValidationException>(() => Length.From(double.MaxValue, LengthUnit.Feet));
    }

    [Theory]
    [InlineData(1.2345, 3, 1.235)]
    [InlineData(-1.2345, 3, -1.235)]
    public void Precision_RoundsMidpointsAwayFromZero(double input, int places, double expected)
    {
        var precision = new ModellingPrecision(Length.From(0.001d, LengthUnit.Millimeters), places, LengthUnit.Millimeters);

        Assert.Equal(expected, precision.Round(Length.From(input, LengthUnit.Millimeters)).Millimeters, 10);
    }

    [Fact]
    public void RingSize_UsesInnerDiameterAndRoundTripsSupportedScales()
    {
        var diameter = Length.From(17.3d, LengthUnit.Millimeters);
        var circumference = RingSize.InnerCircumference(diameter);
        var iso = RingSize.FromInnerDiameter(diameter, RingSizeScale.IsoCircumferenceMillimeters);
        var us = RingSize.FromInnerDiameter(diameter, RingSizeScale.UsCanada);
        var fromCircumference = RingSize.FromInnerCircumference(circumference, RingSizeScale.UsCanada);

        Assert.Equal(Math.PI * 17.3d, circumference.Millimeters, 10);
        Assert.Equal(circumference.Millimeters, iso.Value, 10);
        Assert.Equal((17.3d - 11.63d) / 0.8128d, us.Value, 10);
        Assert.Equal(us.Value, fromCircumference.Value, 10);
        Assert.Equal(17.3d, iso.ToInnerDiameter(LengthUnit.Millimeters).Millimeters, 10);
        Assert.Equal(17.3d, us.ToInnerDiameter(LengthUnit.Millimeters).Millimeters, 10);
        Assert.Equal(circumference.Millimeters, iso.ToInnerCircumference(LengthUnit.Millimeters).Millimeters, 10);
        Assert.Equal(circumference.Millimeters, us.ToInnerCircumference(LengthUnit.Millimeters).Millimeters, 10);
    }
}
