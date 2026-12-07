using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.DesignExploration;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class MotifDesignExplorationTests
{
    private static RadialMotifParameters Source()=>new(1,12,2,1,1,6,96,0);
    private static MotifDesignDna Dna()=>MotifDesignExploration.Analyze(Guid.NewGuid(),"revision",Source());
    [Fact]public void EvidenceIsRecipeNotVisual(){var dna=Dna();Assert.Equal(DesignStyleDescriptor.Unclassified,dna.Style);Assert.Contains("Recipe-derived",dna.Evidence);Assert.Equal(2d/12,dna.BandToRadiusRatio,12);}
    [Fact]public void CorrectStyleDoesNotChangeGeometry(){var dna=Dna();var corrected=dna.CorrectStyle(DesignStyleDescriptor.Traditional);Assert.Equal(dna.Source,corrected.Source);Assert.Equal(DesignStyleDescriptor.Unclassified,dna.Style);}
    [Fact]public void OriginalPreservedAndIdentitiesDistinct(){var dna=Dna();var variants=MotifDesignExploration.Propose(dna,MotifEditField.Thickness,new[]{0.6,0.8,1.2},true);Assert.Equal(3,variants.Select(v=>v.VariationId).Distinct().Count());Assert.All(variants,v=>{Assert.Equal(dna.SourceObjectId,v.SourceObjectId);Assert.Equal(dna.Source,v.Original);Assert.Equal(12,v.Proposed.RadiusMm);Assert.Equal(6,v.Proposed.Lobes);});Assert.Equal(1,dna.Source.ThicknessMm);}
    [Fact]public void ProtectedSilhouetteRefusesAmplitudeChange()=>Assert.Throws<DomainValidationException>(()=>MotifDesignExploration.Propose(Dna(),MotifEditField.WaveAmplitude,new[]{0.5},true));
    [Fact]public void DuplicateDimensionsRefused()=>Assert.Throws<DomainValidationException>(()=>MotifDesignExploration.Propose(Dna(),MotifEditField.Thickness,new[]{0.6,0.6},true));
    [Fact]public void NoOpRefused()=>Assert.Throws<DomainValidationException>(()=>MotifDesignExploration.Propose(Dna(),MotifEditField.Thickness,new[]{1d},true));
    [Theory][InlineData(double.NaN)][InlineData(double.PositiveInfinity)][InlineData(0.1)][InlineData(7)]public void BadDimensionRefused(double v)=>Assert.Throws<DomainValidationException>(()=>MotifDesignExploration.Propose(Dna(),MotifEditField.Thickness,new[]{v},true));
    [Fact]public void Bounds()=>Assert.Throws<DomainValidationException>(()=>MotifDesignExploration.Propose(Dna(),MotifEditField.Thickness,new[]{0.5,0.6,0.7,0.8,0.9,1.1},true));
    [Fact]public void CancellationObserved(){using var c=new CancellationTokenSource();c.Cancel();Assert.Throws<OperationCanceledException>(()=>MotifDesignExploration.Propose(Dna(),MotifEditField.Thickness,new[]{0.6},true,c.Token));}
    [Fact]public void SameRecipeRebuildsValidMesh(){var v=Assert.Single(MotifDesignExploration.Propose(Dna(),MotifEditField.Thickness,new[]{0.6},true));var mesh=RadialMotifDesign.Generate(v.Proposed);Assert.True(mesh.IsClosedManifold());Assert.True(mesh.SignedVolumeCubicMillimeters()>0);}
}
