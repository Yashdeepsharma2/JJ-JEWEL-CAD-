using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.VisualProgramming;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class VisualParameterGraphTests
{
    private static ParameterGraphNode N(double value,ParameterNodeOperation operation=ParameterNodeOperation.Number,params Guid[] inputs)=>new(Guid.NewGuid(),"Node",operation,value,LengthUnit.Millimeters,inputs);
    [Fact]public void NumberPortCannotFeedLength()=>Assert.False(VisualParameterGraph.CanConnect(ParameterNodeOperation.Number,ParameterNodeOperation.RadiusFromDiameter,0));
    [Fact]public void LengthPortCannotFeedScalarMath()=>Assert.False(VisualParameterGraph.CanConnect(ParameterNodeOperation.Length,ParameterNodeOperation.Add,0));
    [Fact]public void MissingPortRefused()=>Assert.False(VisualParameterGraph.CanConnect(ParameterNodeOperation.Number,ParameterNodeOperation.Number,0));
    [Fact]public void EightRegisteredParameterNodes()=>Assert.Equal(8,VisualParameterGraph.Catalogue().Count);
    [Fact]public void AddUsesExistingModel(){var a=N(2);var b=N(3);var c=N(0,ParameterNodeOperation.Add,a.Id,b.Id);var graph=new VisualParameterGraph(Guid.NewGuid(),new[]{a,b,c});Assert.Equal(5,graph.Values[c.Id].AsNumber());}
    [Fact]public void LengthNormalization(){var a=N(2,ParameterNodeOperation.Length) with{Unit=LengthUnit.Centimeters};var c=N(0,ParameterNodeOperation.RadiusFromDiameter,a.Id);var g=new VisualParameterGraph(Guid.NewGuid(),new[]{a,c});Assert.Equal(10,g.Values[c.Id].AsLength().Millimeters);}
    [Fact]public void ParameterUpdateRecomputes(){var a=N(2,ParameterNodeOperation.Length);var c=N(0,ParameterNodeOperation.DiameterFromRadius,a.Id);var g=new VisualParameterGraph(Guid.NewGuid(),new[]{a,c});Assert.True(g.UpdateInput(a.Id,3,LengthUnit.Millimeters).Succeeded);Assert.Equal(6,g.Values[c.Id].AsLength().Millimeters);}
    [Fact]public void MissingInputRefused(){var c=N(0,ParameterNodeOperation.Add,Guid.NewGuid(),Guid.NewGuid());Assert.Throws<DomainValidationException>(()=>new VisualParameterGraph(Guid.NewGuid(),new[]{c}));}
    [Fact]public void CycleRefused(){var a=N(0,ParameterNodeOperation.DiameterFromRadius,Guid.NewGuid());var b=N(0,ParameterNodeOperation.RadiusFromDiameter,a.Id);a=a with{Inputs=new[]{b.Id}};Assert.Throws<DomainValidationException>(()=>new VisualParameterGraph(Guid.NewGuid(),new[]{a,b}));}
    [Fact]public void GeometryOrScriptOperationNotRegistered()=>Assert.Throws<DomainValidationException>(()=>VisualParameterGraph.Signature((ParameterNodeOperation)999));
    [Fact]public void DuplicateNodeRefused(){var a=N(2);Assert.Throws<DomainValidationException>(()=>new VisualParameterGraph(Guid.NewGuid(),new[]{a,a}));}
    [Fact]public void OversizedGraphRefused()=>Assert.Throws<DomainValidationException>(()=>new VisualParameterGraph(Guid.NewGuid(),Enumerable.Range(0,129).Select(_=>N(1))));
    [Fact]public void BadUpdatePreservesValues(){var a=N(8);var b=N(2);var c=N(0,ParameterNodeOperation.Divide,a.Id,b.Id);var g=new VisualParameterGraph(Guid.NewGuid(),new[]{a,b,c});Assert.False(g.UpdateInput(b.Id,0,LengthUnit.Millimeters).Succeeded);Assert.Equal(4,g.Values[c.Id].AsNumber());Assert.Equal(2,g.Values[b.Id].AsNumber());}
    [Fact]public void NoDirectDerivedEdits(){var a=N(2,ParameterNodeOperation.Length);var c=N(0,ParameterNodeOperation.DiameterFromRadius,a.Id);var g=new VisualParameterGraph(Guid.NewGuid(),new[]{a,c});Assert.Throws<DomainValidationException>(()=>g.UpdateInput(c.Id,5,LengthUnit.Millimeters));}
}
