using JJ.JewelCad.Application.Geometry;
using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class SettingCoordinateRegressionTests
{
    private static GemstoneDefinition Stone(GemstoneCut cut=GemstoneCut.RoundBrilliant)=>GemstoneDefinition.Create("Coordinate fixture",GemstoneCategory.Diamond,GemstoneShape.Round,cut,GemstoneDimensions.FromMillimeters(6,6,3.6));
    [Theory][InlineData(GemstoneCut.RoundBrilliant)][InlineData(GemstoneCut.StepCut)][InlineData(GemstoneCut.MixedCut)][InlineData(GemstoneCut.Cabochon)][InlineData(GemstoneCut.RoseCut)]
    public void ReferenceDepthMatchesGeneratedMeshZBounds(GemstoneCut cut)
    {
        var stone=Stone(cut);var mesh=GemstoneMeshBuilder.Build(stone,out var validation);Assert.True(validation.IsValid);Assert.NotNull(mesh);
        var reference=SettingStoneReference.FromGemstone(stone);Assert.Equal(-mesh!.Vertices.Min(v=>v.Z),reference.PavilionDepthMillimeters,9);Assert.Equal(mesh.Vertices.Max(v=>v.Z),reference.HeightMillimeters-reference.PavilionDepthMillimeters,9);
    }
    [Fact]public void FlatBackDoesNotInventPavilion()
    {
        var r=SettingStoneReference.FromGemstone(Stone());var flat=new SettingStoneReference(r.GemstoneId,r.DisplayName,r.Shape,r.Cut,r.LengthMillimeters,r.WidthMillimeters,r.HeightMillimeters,0,0,r.Outline,r.StoneSignature);
        Assert.Equal(0,new StoneEnvelope(flat).PavilionDepthMillimeters);
    }
    [Fact]public void OldSeatingEvidenceIsStaleEvenWhenSignatureMatches()
    {
        var r=SettingStoneReference.FromGemstone(Stone());var old=new SettingStoneReference(r.GemstoneId,r.DisplayName,r.Shape,r.Cut,r.LengthMillimeters,r.WidthMillimeters,r.HeightMillimeters,r.GirdleHeightMillimeters+.1,r.PavilionDepthMillimeters+.1,r.Outline,r.StoneSignature);
        Assert.Equal(r.StoneSignature,old.StoneSignature);Assert.NotNull(r.DiffersFrom(old));Assert.Null(r.DiffersFrom(r.At(10,5)));
    }
    private static SettingDefinition Definition()=>SettingDefinition.Create("Edit fixture",SettingStoneReference.FromGemstone(Stone()),ProngSettingConfiguration.Default);
    [Fact]public void DirectEditRetainsStoneAndIdentity(){var d=Definition();var changed=SettingParameterEdit.Apply(d,"heightMm=3");Assert.Equal(d.Id,changed.Id);Assert.Equal(d.Stone,changed.Stone);Assert.Equal(3,((ProngSettingConfiguration)changed.Configuration).Prong.HeightAboveGirdleMillimeters);}
    [Fact]public void MultipleValuesAreNotDirectEdits()=>Assert.Throws<DomainValidationException>(()=>SettingParameterEdit.Apply(Definition(),"heightMm=2,3"));
    [Fact]public void UnknownFieldsRefused()=>Assert.Throws<DomainValidationException>(()=>SettingParameterEdit.Apply(Definition(),"stoneDiameter=10"));
    [Fact]public void UnchangedValuesRefused(){var d=Definition();var h=((ProngSettingConfiguration)d.Configuration).Prong.HeightAboveGirdleMillimeters.ToString("R",System.Globalization.CultureInfo.InvariantCulture);Assert.Throws<DomainValidationException>(()=>SettingParameterEdit.Apply(d,"heightMm="+h));}
}
