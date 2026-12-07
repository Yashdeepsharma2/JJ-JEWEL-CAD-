using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Constraints;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class CircleConstraintEvaluationTests
{
    private static MeasuredCircle C(double x=0,double radius=2)=>new(Guid.NewGuid(),x,0,0,radius,0,0,1);
    private static CircleConstraint Rule(CircleConstraintKind kind,double target=0)=>new(Guid.NewGuid(),kind,Length.From(target,LengthUnit.Millimeters),Length.From(.001,LengthUnit.Millimeters),.001);
    [Fact]public void ConcentricPasses(){var r=Assert.Single(CircleConstraintEvaluation.Evaluate(C(),C(radius:3),new[]{Rule(CircleConstraintKind.Concentric)}));Assert.Equal(CircleConstraintStatus.Satisfied,r.Status);Assert.Equal(0,r.LinearResidualMm);}
    [Fact]public void DisplacedCentersFailConcentric()=>Assert.Equal(CircleConstraintStatus.Violated,Assert.Single(CircleConstraintEvaluation.Evaluate(C(),C(1),new[]{Rule(CircleConstraintKind.Concentric)})).Status);
    [Fact]public void OppositeNormalsSameAxis(){var b=C() with{AxisZ=-1};Assert.Equal(CircleConstraintStatus.Satisfied,Assert.Single(CircleConstraintEvaluation.Evaluate(C(),b,new[]{Rule(CircleConstraintKind.Concentric)})).Status);}
    [Fact]public void PerpendicularCirclesNotConcentric(){var b=C() with{AxisX=1,AxisZ=0};Assert.Equal(CircleConstraintStatus.Violated,Assert.Single(CircleConstraintEvaluation.Evaluate(C(),b,new[]{Rule(CircleConstraintKind.Concentric)})).Status);}
    [Fact]public void EqualRadiusDoesNotRequireCoincidentCenter()=>Assert.Equal(CircleConstraintStatus.Satisfied,Assert.Single(CircleConstraintEvaluation.Evaluate(C(),C(10),new[]{Rule(CircleConstraintKind.EqualRadius)})).Status);
    [Fact]public void RadiusResidualMeasured()=>Assert.Equal(1,Assert.Single(CircleConstraintEvaluation.Evaluate(C(),C(radius:3),new[]{Rule(CircleConstraintKind.EqualRadius)})).LinearResidualMm);
    [Fact]public void CenterDistanceTarget()=>Assert.Equal(CircleConstraintStatus.Satisfied,Assert.Single(CircleConstraintEvaluation.Evaluate(C(),C(5),new[]{Rule(CircleConstraintKind.CenterDistance,5)})).Status);
    [Fact]public void ConflictingTargetsNotSolved(){var rows=CircleConstraintEvaluation.Evaluate(C(),C(1),new[]{Rule(CircleConstraintKind.Concentric),Rule(CircleConstraintKind.CenterDistance,1)});Assert.All(rows,r=>Assert.Equal(CircleConstraintStatus.Conflicting,r.Status));}
    [Fact]public void InvalidAxisRefused()=>Assert.Throws<DomainValidationException>(()=>CircleConstraintEvaluation.Evaluate(C(),C() with{AxisZ=0},new[]{Rule(CircleConstraintKind.Concentric)}));
    [Fact]public void SameObjectRefused(){var a=C();Assert.Throws<DomainValidationException>(()=>CircleConstraintEvaluation.Evaluate(a,a,new[]{Rule(CircleConstraintKind.EqualRadius)}));}
    [Fact]public void ZeroToleranceRefused()=>Assert.Throws<DomainValidationException>(()=>CircleConstraintEvaluation.Evaluate(C(),C(),new[]{Rule(CircleConstraintKind.Concentric) with{LinearTolerance=Length.Zero}}));
    [Fact]public void CancellationStopsEvaluation()=>Assert.Throws<OperationCanceledException>(()=>CircleConstraintEvaluation.Evaluate(C(),C(),new[]{Rule(CircleConstraintKind.Concentric)},new CancellationToken(true)));
}
