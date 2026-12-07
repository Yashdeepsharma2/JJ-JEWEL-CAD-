using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Constraints;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class DimensionalConstraintReviewTests
{
    private static Length Mm(double n)=>Length.From(n,LengthUnit.Millimeters);
    private static readonly ModellingPrecision Precision=new(Mm(0.001),3,LengthUnit.Millimeters);
    private static Dictionary<string,ParametricParameterValue> Values()=>new(){{"diameter",ParametricParameterValue.FromLength(Mm(20))},{"radius",ParametricParameterValue.FromLength(Mm(10))}};
    [Fact]public void EquivalentUnits(){var r=new DimensionRule("fixed",DimensionRuleKind.Fixed,"diameter",Length.From(2,LengthUnit.Centimeters));Assert.True(DimensionalConstraintReview.Evaluate(Values(),new[]{r},Precision).ScalarRulesSatisfied);}
    [Fact]public void ToleranceUsedNotDisplayRounding(){var r=new DimensionRule("fixed",DimensionRuleKind.Fixed,"diameter",Mm(20.0005));Assert.True(DimensionalConstraintReview.Evaluate(Values(),new[]{r},Precision).ScalarRulesSatisfied);}
    [Fact]public void ContradictoryFixedValues(){var rules=new[]{new DimensionRule("a",DimensionRuleKind.Fixed,"diameter",Mm(20)),new DimensionRule("b",DimensionRuleKind.Fixed,"diameter",Mm(21))};Assert.All(DimensionalConstraintReview.Evaluate(Values(),rules,Precision).Findings,f=>Assert.Equal(DimensionRuleStatus.Conflicting,f.Status));}
    [Fact]public void ImpossibleBounds(){var rules=new[]{new DimensionRule("a",DimensionRuleKind.Minimum,"radius",Mm(12)),new DimensionRule("b",DimensionRuleKind.Maximum,"radius",Mm(9))};Assert.All(DimensionalConstraintReview.Evaluate(Values(),rules,Precision).Findings,f=>Assert.Equal(DimensionRuleStatus.Conflicting,f.Status));}
    [Fact]public void MissingDimensionsNotInvented(){var r=new DimensionRule("a",DimensionRuleKind.Fixed,"depth",Mm(2));Assert.Equal(DimensionRuleStatus.Unresolved,Assert.Single(DimensionalConstraintReview.Evaluate(Values(),new[]{r},Precision).Findings).Status);}
    [Fact]public void RadiusRelationship(){var r=new DimensionRule("r",DimensionRuleKind.Proportional,"radius",Length.Zero,"diameter",0.5);Assert.True(DimensionalConstraintReview.Evaluate(Values(),new[]{r},Precision).ScalarRulesSatisfied);}
    [Fact]public void NoConstraintsReportFreeInputs(){var review=DimensionalConstraintReview.Evaluate(Values(),Array.Empty<DimensionRule>(),Precision);Assert.Equal(2,review.UnconstrainedParameters.Count);}
    [Fact]public void DuplicateRulesRefused(){var r=new DimensionRule("a",DimensionRuleKind.Fixed,"radius",Mm(10));Assert.Throws<DomainValidationException>(()=>DimensionalConstraintReview.Evaluate(Values(),new[]{r,r},Precision));}
    [Fact]public void Cancellation(){using var c=new CancellationTokenSource();c.Cancel();Assert.Throws<OperationCanceledException>(()=>DimensionalConstraintReview.Evaluate(Values(),new[]{new DimensionRule("a",DimensionRuleKind.Fixed,"radius",Mm(10))},Precision,c.Token));}
    private static ParametricDesignModel Model()=>new("design","component",1,new[]{new ParametricParameterDefinition("diameter",ParametricParameterKind.Length,ParametricParameterValue.FromLength(Mm(20))),new ParametricParameterDefinition("radius",ParametricParameterKind.Length,ParametricParameterValue.FromLength(Mm(10)),dependencies:new[]{"diameter"},formula:ParameterFormulaKind.RadiusFromDiameter)});
    [Fact]public void DerivationUsesExistingGraph(){var model=Model();var preview=DimensionalConstraintReview.PreviewUpdate(model,0,"diameter",ParametricParameterValue.FromLength(Mm(24)),Array.Empty<DimensionRule>(),Precision);Assert.Equal(12,preview.Candidate.GetValue("radius").Number);Assert.Equal(10,model.GetValue("radius").Number);Assert.Equal(0,model.Revision);}
    [Fact]public void ProtectedConstraintViolatesWithoutChangingOriginal(){var m=Model();var p=DimensionalConstraintReview.PreviewUpdate(m,0,"diameter",ParametricParameterValue.FromLength(Mm(24)),new[]{new DimensionRule("fixed",DimensionRuleKind.Fixed,"diameter",Mm(20))},Precision);Assert.False(p.Review.ScalarRulesSatisfied);Assert.Equal(20,m.GetValue("diameter").Number);}
    [Fact]public void StaleSourceRefused()=>Assert.Throws<DomainValidationException>(()=>DimensionalConstraintReview.PreviewUpdate(Model(),1,"diameter",ParametricParameterValue.FromLength(Mm(24)),Array.Empty<DimensionRule>(),Precision));
}
