using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class RadialMotifDesignTests
{
    private static RadialMotifParameters Example()=>new(1,10,2,1,1,6,96,0);
    [Fact] public void GeneratedMeshIsClosedOutwardAndNondegenerate()
    {var m=RadialMotifDesign.Generate(Example());Assert.True(m.IsClosedManifold());Assert.True(m.HasNoDegenerateTriangles());Assert.True(m.SignedVolumeCubicMillimeters()>0);Assert.Equal(384,m.Vertices.Count);}
    [Fact] public void ExplicitThicknessControlsMeasuredZExtent()
    {var m=RadialMotifDesign.Generate(Example() with{ThicknessMm=2});Assert.Equal(0,m.Vertices.Min(v=>v.Z));Assert.Equal(2,m.Vertices.Max(v=>v.Z));}
    [Fact] public void ZeroWaveVolumeMatchesPolygonAnnulus()
    {var p=Example() with{WaveAmplitudeMm=0};var m=RadialMotifDesign.Generate(p);var expected=p.Samples/2d*Math.Sin(2*Math.PI/p.Samples)*(p.RadiusMm*p.RadiusMm-Math.Pow(p.RadiusMm-p.BandWidthMm,2))*p.ThicknessMm;Assert.Equal(expected,m.SignedVolumeCubicMillimeters(),7);}
    [Theory][InlineData(double.NaN)][InlineData(double.PositiveInfinity)][InlineData(-1)][InlineData(11)]
    public void InvalidAmplitudeRefused(double a)=>Assert.Throws<DomainValidationException>(()=>RadialMotifDesign.Generate(Example() with{WaveAmplitudeMm=a}));
    [Fact] public void CollapsedApertureRefused()=>Assert.Throws<DomainValidationException>(()=>RadialMotifDesign.Generate(Example() with{BandWidthMm=8,WaveAmplitudeMm=2}));
    [Fact] public void UnderSampledLobesRefused()=>Assert.Throws<DomainValidationException>(()=>RadialMotifDesign.Generate(Example() with{Samples=48,Lobes=12}));
    [Fact] public void UnknownSchemaRefused()=>Assert.Throws<DomainValidationException>(()=>RadialMotifDesign.Generate(Example() with{SchemaVersion=2}));
    [Fact] public void VariationsPreserveAllOtherConstraints()
    {var p=Example();var variants=RadialMotifDesign.VaryAmplitude(p,new[]{0.5,1,1.5});Assert.Equal(3,variants.Count);Assert.All(variants,v=>Assert.Equal(p,v with{WaveAmplitudeMm=p.WaveAmplitudeMm}));Assert.Equal(3,variants.Select(v=>RadialMotifDesign.Generate(v).Vertices[0].X).Distinct().Count());}
    [Fact] public void RepeatedVariationsRefused()=>Assert.Throws<DomainValidationException>(()=>RadialMotifDesign.VaryAmplitude(Example(),new[]{1d,1d}));
}
