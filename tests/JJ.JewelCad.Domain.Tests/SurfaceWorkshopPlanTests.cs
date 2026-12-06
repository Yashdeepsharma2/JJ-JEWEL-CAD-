using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class SurfaceWorkshopPlanTests
{
    private static SurfacePoint3[] Points()=>new[]{new SurfacePoint3(0,0,0),new SurfacePoint3(1,1,0),new SurfacePoint3(2,1,0),new SurfacePoint3(3,0,0)};
    private static SurfaceWorkshopPlan Plan(SurfaceWorkshopOperation op,Guid[]? ids=null,double amount=10,double start=.5,int degree=3)=>new(op,Points(),ids??Array.Empty<Guid>(),degree,amount,start,1);
    [Fact]public void ExplicitControlPointsPreserved(){var p=Plan(SurfaceWorkshopOperation.ControlPointCurve);Assert.Equal(4,p.Points.Count);Assert.Equal(3,p.Degree);}
    [Fact]public void PointParserUsesExplicitCoordinates(){var points=SurfaceWorkshopPlan.ParsePoints("1,2,3;4 5 6");Assert.Equal(2,points.Count);Assert.Equal(6,points[1].Z);}
    [Theory][InlineData("1,2")][InlineData("1,2,3,4")][InlineData("NaN,0,0")][InlineData("1001,0,0")]
    public void InvalidPointTextRefused(string text)=>Assert.ThrowsAny<Exception>(()=>SurfaceWorkshopPlan.ParsePoints(text));
    [Fact]public void UnimplementedEnumRefused()=>Assert.Throws<DomainValidationException>(()=>Plan((SurfaceWorkshopOperation)999));
    [Fact]public void CreationCannotConsumeSelection()=>Assert.Throws<DomainValidationException>(()=>Plan(SurfaceWorkshopOperation.ControlPointCurve,new[]{Guid.NewGuid()}));
    [Fact]public void LoftNeedsMultipleCurves()=>Assert.Throws<DomainValidationException>(()=>Plan(SurfaceWorkshopOperation.Loft,new[]{Guid.NewGuid()}));
    [Fact]public void LoftRetainsExplicitOrder(){var ids=new[]{Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid()};var p=Plan(SurfaceWorkshopOperation.Loft,ids);Assert.Equal(ids,p.OrderedTargets);}
    [Fact]public void DuplicateTargetsRefused(){var id=Guid.NewGuid();Assert.Throws<DomainValidationException>(()=>Plan(SurfaceWorkshopOperation.JoinCurves,new[]{id,id}));}
    [Fact]public void SweepTwoNeedsThreeTargets()=>Assert.Throws<DomainValidationException>(()=>Plan(SurfaceWorkshopOperation.SweepTwoRails,new[]{Guid.NewGuid(),Guid.NewGuid()}));
    [Fact]public void EdgeSurfaceBudget()=>Assert.Throws<DomainValidationException>(()=>Plan(SurfaceWorkshopOperation.EdgeSurface,Enumerable.Range(0,5).Select(_=>Guid.NewGuid()).ToArray()));
    [Fact]public void NonfiniteAmountRefused()=>Assert.Throws<DomainValidationException>(()=>Plan(SurfaceWorkshopOperation.LeafOutline,amount:double.NaN));
    [Fact]public void LeafRequiresPositiveExplicitSize()=>Assert.Throws<DomainValidationException>(()=>Plan(SurfaceWorkshopOperation.LeafOutline,amount:0));
    [Fact]public void DegreeBounded()=>Assert.Throws<DomainValidationException>(()=>Plan(SurfaceWorkshopOperation.ControlPointCurve,degree:9));
    [Fact]public void SplitCannotUseEndpoint()=>Assert.Throws<DomainValidationException>(()=>Plan(SurfaceWorkshopOperation.SplitCurve,new[]{Guid.NewGuid()},start:0));
    [Fact]public void PreviewPlanCopiesInputs(){var points=Points();var p=new SurfaceWorkshopPlan(SurfaceWorkshopOperation.Polyline,points,Array.Empty<Guid>(),1,0,.5,1);points[0]=new SurfacePoint3(99,99,99);Assert.Equal(0,p.Points[0].X);}
    [Fact]public void SubdUsesExistingQuadCage(){var cage=SubdPrimitives.Build(new SubdConfiguration(SubdPrimitive.Box,10));Assert.Equal(6,cage.Faces.Count);Assert.All(cage.Faces,f=>Assert.NotEqual(f.C,f.D));}
}
