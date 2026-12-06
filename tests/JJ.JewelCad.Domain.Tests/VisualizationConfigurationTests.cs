using JJ.JewelCad.Domain.Materials;
using JJ.JewelCad.Domain.Rendering;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class VisualizationConfigurationTests
{
    [Fact]public void EmptySuggestionIsNotAnOperation()=>Assert.Throws<DomainValidationException>(()=>new VisualizationConfiguration(null,null,null,null));
    [Fact]public void AppearanceRequiresExactVersion()=>Assert.Throws<DomainValidationException>(()=>new VisualizationConfiguration(MetalAppearances.YellowGoldPolishedId,null,null,null));
    [Fact]public void VersionWithoutAppearanceIsRefused()=>Assert.Throws<DomainValidationException>(()=>new VisualizationConfiguration(null,1,null,null));
    [Fact]public void UnknownVersionIsNotSubstituted()=>Assert.Throws<DomainValidationException>(()=>new VisualizationConfiguration(MetalAppearances.YellowGoldPolishedId,999,null,null));
    [Fact]public void UnknownEngineLikeRigIsRefused()=>Assert.Throws<DomainValidationException>(()=>new VisualizationConfiguration(null,null,"cycles-ultra-caustics",null));
    [Fact]public void UnknownCameraIsRefused()=>Assert.Throws<DomainValidationException>(()=>new VisualizationConfiguration(null,null,null,"invented-dof"));
    [Fact]public void ValidDataDoesNotConstituteRendering(){var c=new VisualizationConfiguration(MetalAppearances.YellowGoldPolishedId,1,StudioPresets.GoldRingId,CameraCompositions.ThreeQuarterId);Assert.Equal(StudioPresets.GoldRingId,c.RigId);Assert.Contains("not final",VisualizationConfiguration.Limitations);}
    [Fact]public void CeramicLibraryIsNotColourOnly(){var ceramics=DecorativeMaterialAppearances.All.ToArray();Assert.Equal(2,ceramics.Length);Assert.All(ceramics,a=>{Assert.Equal(MaterialCategory.Ceramic,a.Category);Assert.Equal(0,a.Shader.Metallic);Assert.Null(a.PhysicalMaterialId);});Assert.NotEqual(ceramics[0].Shader.Roughness,ceramics[1].Shader.Roughness);}
    [Fact]public void ExistingGemstonePresetsRemainResolvable(){var library=MaterialAppearanceCatalogue.CreateDefault().Latest;foreach(var id in new[]{GemstoneAppearances.DiamondId,GemstoneAppearances.RubyId,GemstoneAppearances.EmeraldId,GemstoneAppearances.SapphireId,GemstoneAppearances.PearlWhiteId})Assert.Contains(library,a=>a.Id==id);}
    [Fact]public void TransparentJpegRefusedBeforeCapture()=>Assert.Throws<DomainValidationException>(()=>RenderOutput.Create(800,600,RenderOutputFormat.Jpeg,transparentBackground:true));
}
