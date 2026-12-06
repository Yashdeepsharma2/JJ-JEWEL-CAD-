using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.BraceletStudio;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class BraceletStudioTests
{
    private static (WristwearDesign Design,string Id) Fixture()
    {
        var id=Guid.NewGuid().ToString("N");
        return(WristwearDesign.Create("Test bangle",WristwearCategory.Bangle).Add(new WristwearComponent(id,"Band",WristwearComponentRole.Band,BangleConfiguration.Default())),id);
    }
    [Fact]public void EditUndoRedoPreserveIdentity()
    {
        var(d,id)=Fixture();var session=new BraceletDesignSession(d);var c=(BangleConfiguration)d.Find(id)!.Configuration;
        session.ReplaceConfiguration(id,c with{Profile=BandProfile.Flat},1);
        Assert.Equal(BandProfile.Flat,((BangleConfiguration)session.Current.Find(id)!.Configuration).Profile);
        session.Undo(2);Assert.Equal(c.Profile,((BangleConfiguration)session.Current.Find(id)!.Configuration).Profile);
        session.Redo(3);Assert.Equal(BandProfile.Flat,((BangleConfiguration)session.Current.Find(id)!.Configuration).Profile);Assert.Equal(d.DesignId,session.Current.DesignId);
    }
    [Fact]public void StaleEditRefused(){var(d,id)=Fixture();var s=new BraceletDesignSession(d);Assert.Throws<DomainValidationException>(()=>s.ReplaceConfiguration(id,BangleConfiguration.Default(),2));Assert.Same(d,s.Current);}
    [Fact]public void SourceChangeRefused(){var(d,id)=Fixture();var s=new BraceletDesignSession(d);s.CheckBaseline(d);Assert.Throws<DomainValidationException>(()=>s.CheckBaseline(d.Replace(d.Find(id)!.WithConfiguration(BangleConfiguration.Default(BangleStyle.Flat)))));}
    [Fact]public void WrongFamilyRefused(){var(d,id)=Fixture();var s=new BraceletDesignSession(d);Assert.Throws<DomainValidationException>(()=>s.ReplaceConfiguration(id,KadaConfiguration.Default(),1));}
    [Theory][InlineData(double.NaN)][InlineData(double.PositiveInfinity)][InlineData(double.NegativeInfinity)]
    public void BraceletNonfinitePitchRefused(double value)=>Assert.Contains((BraceletConfiguration.Default() with{LinkPitchMillimeters=value}).Validate(),i=>i.Code=="wristwear.bracelet.nonfinite");
    [Theory][InlineData(double.NaN)][InlineData(double.PositiveInfinity)]
    public void KadaNonfiniteWallRefused(double value)=>Assert.Contains((KadaConfiguration.Default(KadaStyle.Hollow) with{WallThicknessMillimeters=value}).Validate(),i=>i.Code=="wristwear.kada.nonfinite");
    [Theory][InlineData(double.NaN)][InlineData(0)][InlineData(-0.1)][InlineData(3)]
    public void BadAlignmentPolicyRefused(double value)=>Assert.Throws<DomainValidationException>(()=>new WristwearSizingRules(hingeAlignmentToleranceMillimeters:value));
    [Fact]public void MultiRowCapCannotSilentlyTruncate()=>Assert.Contains((BraceletConfiguration.Default(BraceletStyle.MultiRow) with{Sizing=new BraceletSizing(300),Rows=5,LinkPitchMillimeters=2,LinkLengthMillimeters=4}).Validate(),i=>i.Code=="wristwear.bracelet.unit_cap");
}
