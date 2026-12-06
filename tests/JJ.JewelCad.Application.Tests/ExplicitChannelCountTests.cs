using JJ.JewelCad.Domain;
using JJ.JewelCad.Application.Cad;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class ExplicitChannelCountTests
{
    private static SettingDefinition Definition(int count)
    {
        var stone=GemstoneDefinition.Create("Channel fixture",GemstoneCategory.Diamond,GemstoneShape.Round,GemstoneCut.RoundBrilliant,GemstoneDimensions.FromMillimeters(3,3,1.8));
        return SettingDefinition.Create("Explicit channel",SettingStoneReference.FromGemstone(stone),ChannelSettingConfiguration.Default with{StoneCount=count});
    }
    [Theory][InlineData(1)][InlineData(3)][InlineData(24)]
    public void CountSurvivesTransport(int count){var payload=SettingContractMapper.ToContract(Definition(count));Assert.Null(payload.Validate());Assert.Equal(count,payload.Channel!.StoneCount);}
    [Fact]public void CountSurvivesPersistence(){var original=Definition(7);var stored=SettingPersistence.Serialize(original);var loaded=SettingPersistence.Deserialize(stored);Assert.NotNull(loaded);Assert.Equal(7,((ChannelSettingConfiguration)loaded!.Configuration).StoneCount);}
    [Theory][InlineData(0)][InlineData(-1)][InlineData(25)]
    public void InvalidExplicitCountRefused(int count)=>Assert.Contains((ChannelSettingConfiguration.Default with{StoneCount=count}).Validate(),i=>i.Code=="setting.channel.count");
    [Fact]public void MissingWireCountCannotBeInferred(){var d=ChannelSettingConfiguration.Default;var wire=new JJ.JewelCad.Contracts.RhinoChannelSettingParameters(JJ.JewelCad.Contracts.RhinoSettingChannelStyle.Straight,d.WallThicknessMillimeters,d.WallHeightMillimeters,d.FloorThicknessMillimeters,d.GrooveDepthMillimeters,d.StoneSpacingMillimeters,0,true,false);Assert.NotNull(wire.Validate());}
    [Fact]public void ScalarEditPreservesExplicitCount(){var d=Definition(5);var changed=SettingParameterEdit.Apply(d,"wallMm=1.1");Assert.Equal(5,((ChannelSettingConfiguration)changed.Configuration).StoneCount);}
}
