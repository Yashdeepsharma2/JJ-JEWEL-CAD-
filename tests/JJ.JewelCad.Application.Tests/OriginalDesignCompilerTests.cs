using System.Text.Json;
using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
public sealed class OriginalDesignCompilerTests
{
    private const string Json="""{"schemaVersion":1,"tool":"OriginalMotif","parameters":{"schemaVersion":1,"radiusMm":10,"bandWidthMm":2,"thicknessMm":1,"waveAmplitudeMm":1,"lobes":6,"samples":96,"phaseDegrees":0},"assumptions":[],"unknowns":[]}""";
    [Fact] public void StrictProposalCompilesToOnlyAllowlistedOperations()
    {var p=NativeToolProposal.Parse(Json);var result=OriginalDesignCompiler.Compile(p.Read<RadialMotifParameters>());Assert.Equal(3,result.Operations.Count);Assert.True(result.Geometry.SignedVolumeCubicMillimeters()>0);}
    [Fact] public void MissingDimensionRejected()=>Assert.Throws<JsonException>(()=>NativeToolProposal.Parse(Json.Replace("\"thicknessMm\":1,","")));
    [Fact] public void CodeRejected()=>Assert.Throws<JsonException>(()=>NativeToolProposal.Parse(Json.Replace("\"radiusMm\":10","\"script\":\"anything\",\"radiusMm\":10")));
    [Fact] public void InvalidGeometryInputRejected()=>Assert.Throws<DomainValidationException>(()=>NativeToolProposal.Parse(Json.Replace("\"bandWidthMm\":2","\"bandWidthMm\":8").Replace("\"waveAmplitudeMm\":1","\"waveAmplitudeMm\":2")));
    [Fact] public void VariantRoundTripRetainsUnknownsAndAssumptions()
    {var p=NativeToolProposal.Parse(Json.Replace("\"unknowns\":[]","\"unknowns\":[\"bail unavailable\"]"));var v=p.WithOriginalMotif(p.Read<RadialMotifParameters>() with{WaveAmplitudeMm=2});Assert.Single(v.Unknowns);Assert.Equal(2,v.Read<RadialMotifParameters>().WaveAmplitudeMm);}
}
