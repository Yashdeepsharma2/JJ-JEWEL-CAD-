using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Interoperability;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class CadInteroperabilityTests
{
    [Theory][InlineData("ring.3DM",CadExchangeFormat.ThreeDm)][InlineData("ring.stp",CadExchangeFormat.Step)][InlineData("ring.iges",CadExchangeFormat.Iges)][InlineData("ring.STL",CadExchangeFormat.Stl)][InlineData("ring.obj",CadExchangeFormat.Obj)][InlineData("ring.ply",CadExchangeFormat.Ply)][InlineData("ring.3mf",CadExchangeFormat.ThreeMf)][InlineData("ring.fbx",CadExchangeFormat.Fbx)]
    public void ExtensionIsOnlyDetection(string path,CadExchangeFormat expected)=>Assert.Equal(expected,CadCapabilityRegistry.Detect(path));
    [Theory][InlineData("ring.exe")][InlineData("ring.stl.exe")][InlineData("ring")]
    public void UnknownExtensionRefused(string path)=>Assert.Throws<DomainValidationException>(()=>CadCapabilityRegistry.Detect(path));
    [Fact]public void RegistryDoesNotInventRuntimeEvidence()=>Assert.All(CadCapabilityRegistry.All,c=>{Assert.False(c.RuntimeReadVerified);Assert.False(c.RuntimeWriteVerified);});
    [Theory][InlineData(CadLengthUnit.Inches,CadLengthUnit.Millimeters,25.4)][InlineData(CadLengthUnit.Centimeters,CadLengthUnit.Millimeters,10)][InlineData(CadLengthUnit.Meters,CadLengthUnit.Millimeters,1000)][InlineData(CadLengthUnit.Millimeters,CadLengthUnit.Inches,1/25.4)]
    public void Factors(CadLengthUnit from,CadLengthUnit to,double expected)=>Assert.Equal(expected,CadUnitConversion.Factor(from,to),12);
    [Fact]public void LengthRoundTrip(){var value=CadUnitConversion.ConvertLength(17.23,CadLengthUnit.Millimeters,CadLengthUnit.Inches);Assert.Equal(17.23,CadUnitConversion.ConvertLength(value,CadLengthUnit.Inches,CadLengthUnit.Millimeters),12);}
    [Fact]public void NonfiniteRefused()=>Assert.Throws<DomainValidationException>(()=>CadUnitConversion.ConvertLength(double.NaN,CadLengthUnit.Meters,CadLengthUnit.Inches));
    [Fact]public void UnknownUnitsRefused()=>Assert.Throws<DomainValidationException>(()=>CadUnitConversion.Factor((CadLengthUnit)999,CadLengthUnit.Inches));
    [Fact]public void ImportApprovalRequired()=>Assert.Throws<DomainValidationException>(()=>new CadImportRequest("ring.3dm",CadExchangeFormat.ThreeDm,CadLengthUnit.Millimeters,false));
    [Fact]public void SpoofedExtensionRefused()=>Assert.Throws<DomainValidationException>(()=>new CadImportRequest("ring.stl",CadExchangeFormat.ThreeDm,CadLengthUnit.Millimeters,true));
    [Fact]public void ExportApprovalRequired()=>Assert.Throws<DomainValidationException>(()=>new CadExportRequest("ring.3dm",CadExchangeFormat.ThreeDm,CadExchangeScope.Selection,CadLengthUnit.Millimeters,new[]{Guid.NewGuid()},false));
    [Fact]public void EmptySelectionRefused()=>Assert.Throws<DomainValidationException>(()=>new CadExportRequest("ring.3dm",CadExchangeFormat.ThreeDm,CadExchangeScope.Selection,CadLengthUnit.Millimeters,Array.Empty<Guid>(),true));
    [Fact]public void WholeDocumentCannotHideTargetList()=>Assert.Throws<DomainValidationException>(()=>new CadExportRequest("ring.3dm",CadExchangeFormat.ThreeDm,CadExchangeScope.CompleteDocument,CadLengthUnit.Millimeters,new[]{Guid.NewGuid()},true));
    [Fact]public void TargetsMustBeUnique(){var id=Guid.NewGuid();Assert.Throws<DomainValidationException>(()=>new CadExportRequest("ring.3dm",CadExchangeFormat.ThreeDm,CadExchangeScope.Selection,CadLengthUnit.Millimeters,new[]{id,id},true));}
    [Fact]public void ValidRequestPreservesExactTargets(){var id=Guid.NewGuid();var request=new CadExportRequest("ring.3dm",CadExchangeFormat.ThreeDm,CadExchangeScope.Selection,CadLengthUnit.Millimeters,new[]{id},true);Assert.Equal(id,Assert.Single(request.ObjectIds));}
}
