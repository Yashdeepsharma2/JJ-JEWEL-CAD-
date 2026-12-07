using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
/// <summary>Analytic math fixtures, not Rhino sphere-recognition integration evidence.</summary>
public sealed class SphericalSolidClearanceTests
{
    private static Length Mm(double v)=>Length.From(v,LengthUnit.Millimeters);
    [Fact]public void Separated(){var r=SphericalSolidClearance.Evaluate(Mm(10),Mm(2),Mm(3),Mm(.001));Assert.Equal(SphericalPairStatus.Separated,r.Status);Assert.Equal(5,r.SolidSeparation.Millimeters);}
    [Fact]public void TangencyWithinTolerance(){var r=SphericalSolidClearance.Evaluate(Mm(5),Mm(2),Mm(3),Mm(.001));Assert.Equal(SphericalPairStatus.BoundaryContactWithinTolerance,r.Status);Assert.Equal(0,r.SolidSeparation.Millimeters);}
    [Fact]public void CrossingInteriors(){var r=SphericalSolidClearance.Evaluate(Mm(4),Mm(2),Mm(3),Mm(.001));Assert.Equal(SphericalPairStatus.OverlappingInteriors,r.Status);Assert.Equal(0,r.SolidSeparation.Millimeters);}
    [Fact]public void ContainmentIsZeroSolidSeparation(){var r=SphericalSolidClearance.Evaluate(Mm(1),Mm(10),Mm(1),Mm(.001));Assert.Equal(SphericalPairStatus.OverlappingInteriors,r.Status);Assert.Equal(0,r.SolidSeparation.Millimeters);}
    [Fact]public void ConcentricBallsOverlap()=>Assert.Equal(SphericalPairStatus.OverlappingInteriors,SphericalSolidClearance.Evaluate(Mm(0),Mm(2),Mm(1),Mm(.001)).Status);
    [Fact]public void UnitNormalization()=>Assert.Equal(5,SphericalSolidClearance.Evaluate(Length.From(1,LengthUnit.Centimeters),Mm(2),Mm(3),Mm(.001)).SolidSeparation.Millimeters);
    [Fact]public void InvalidRadiusRefused()=>Assert.Throws<DomainValidationException>(()=>SphericalSolidClearance.Evaluate(Mm(1),Mm(0),Mm(3),Mm(.001)));
}
