using JJ.JewelCad.Domain.AiDesign;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;

/// <summary>Source-authored domain fixtures; no actual Rhino execution.</summary>
public sealed class CombinedOptimizationTests
{
    private static JewelleryDesignSpecification Spec()=>new(1,Guid.NewGuid(),JewelleryDesignCategory.Ring,"Fixture",DesignMetal.YellowGold,0.75,18,JewelleryProfileKind.Flat,2,1.8,0,8,6,4.2,0,0,0,12,6,0.8,1.1,2.4,0.45,0.25,0.6,0.3,0.05,Array.Empty<string>(),Array.Empty<string>(),0.8);
    private static SettingDefinition Setting(ISettingConfiguration configuration)
    {
        var compiled=JewellerySpecificationCompiler.Compile(Spec(),true);
        return SettingDefinition.Create("Fixture",compiled.Setting.Stone,configuration,compiled.Setting.Seat);
    }
    [Fact]public void CombinedScopeRegeneratesMetalButPreservesCentre()
    {
        var before=Spec();var after=AssemblyOptimizationRecipe.Apply(before,new Dictionary<string,double>{{"shank.widthMm",1.9},{"prong.diameterMm",0.75}});
        var plan=JewelleryScopedEdit.Plan(before,after,JewelleryEditTarget.ShankAndSetting,"doc-1","doc-1",true);
        Assert.Contains("ShankWidthMm",plan.ChangedFields);Assert.Contains("ProngDiameterMm",plan.ChangedFields);
        Assert.Contains(before.DesignId.ToString("N")+"/centre",plan.PreservedComponentIds);Assert.Equal(2,plan.AffectedComponentIds.Count);
    }
    [Fact]public void CombinedChangesCannotUseOldShankOnlyApproval()
    {
        var before=Spec();var after=AssemblyOptimizationRecipe.Apply(before,new Dictionary<string,double>{{"shank.widthMm",1.9},{"prong.diameterMm",0.75}});
        Assert.Throws<DomainValidationException>(()=>JewelleryScopedEdit.Plan(before,after,JewelleryEditTarget.Shank,"doc-1","doc-1",true));
    }
    [Fact]public void CombinedScopeRejectsStaleRevision()
    {
        var before=Spec();var after=AssemblyOptimizationRecipe.Apply(before,new Dictionary<string,double>{{"shank.widthMm",1.9},{"prong.diameterMm",0.75}});
        Assert.Throws<DomainValidationException>(()=>JewelleryScopedEdit.Plan(before,after,JewelleryEditTarget.ShankAndSetting,"doc-1","doc-2",true));
    }
    [Fact]public void BezelOptimizationPreservesStoneIdentitySeatAndDecorations()
    {
        var original=Setting(BezelSettingConfiguration.Default);var result=SettingFamilyOptimization.Apply(original,new Dictionary<string,double>{{"wallMm",0.8}});
        Assert.Equal(original.Id,result.Id);Assert.Same(original.Stone,result.Stone);Assert.Same(original.Seat,result.Seat);Assert.Equal(original.Revision+1,result.Revision);
        var b=Assert.IsType<BezelSettingConfiguration>(result.Configuration);Assert.Equal(0.8,b.WallThicknessMillimeters);Assert.Equal(((BezelSettingConfiguration)original.Configuration).DecorativeMilgrain,b.DecorativeMilgrain);
    }
    [Fact]public void PaveOptimizationPreservesStoneCountsAndStyle()
    {
        var original=Setting(PaveSettingConfiguration.Default);var result=SettingFamilyOptimization.Apply(original,new Dictionary<string,double>{{"spacingMm",0.2},{"beadMm",0.4}});
        var before=(PaveSettingConfiguration)original.Configuration;var after=Assert.IsType<PaveSettingConfiguration>(result.Configuration);
        Assert.Equal(before.Rows,after.Rows);Assert.Equal(before.StonesPerRow,after.StonesPerRow);Assert.Equal(before.Style,after.Style);Assert.Same(original.Stone,result.Stone);
    }
    [Fact]public void ChannelOptimizationKeepsEndsAndGroove()
    {
        var original=Setting(ChannelSettingConfiguration.Default);var result=SettingFamilyOptimization.Apply(original,new Dictionary<string,double>{{"wallMm",0.8}});
        var before=(ChannelSettingConfiguration)original.Configuration;var after=Assert.IsType<ChannelSettingConfiguration>(result.Configuration);
        Assert.Equal(before.ClosedEnds,after.ClosedEnds);Assert.Equal(before.GrooveDepthMillimeters,after.GrooveDepthMillimeters);Assert.Equal(before.Style,after.Style);
    }
    [Fact]public void PaveCountCannotBeOptimizedAway()=>Assert.Throws<DomainValidationException>(()=>SettingFamilyOptimization.Apply(Setting(PaveSettingConfiguration.Default),new Dictionary<string,double>{{"StonesPerRow",1}}));
    [Fact]public void InvalidBezelWallCannotPassFamilyValidation()=>Assert.Throws<DomainValidationException>(()=>SettingFamilyOptimization.Apply(Setting(BezelSettingConfiguration.Default),new Dictionary<string,double>{{"wallMm",0.01}}));
}
