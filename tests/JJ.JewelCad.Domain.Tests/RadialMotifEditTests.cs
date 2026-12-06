using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class RadialMotifEditTests
{
    private static RadialMotifParameters Baseline()=>new(1,10,2,1,1,6,96,0);
    [Theory][InlineData("decrease thickness by 0.2 mm")][InlineData("make the motif thinner by 0.2 mm")][InlineData("thickness 0.2 mm kam karo")]
    public void ExplicitRelativeEditPreservesEveryOtherField(string prompt)
    {var before=Baseline();var after=RadialMotifEdit.Apply(before,RadialMotifEdit.Parse(prompt));Assert.Equal(0.8,after.ThicknessMm,9);Assert.Equal(before,after with{ThicknessMm=before.ThicknessMm});}
    [Theory][InlineData("make it slightly thinner")][InlineData("decrease thickness by 2")][InlineData("set radius to 12 inches")][InlineData("set radius to 12 mm and thickness to 2 mm")][InlineData("run a script")][InlineData("decrease thickness by -1 mm")]
    public void AmbiguousOrUnsupportedChangesRequireClarification(string prompt)=>Assert.Throws<DomainValidationException>(()=>RadialMotifEdit.Parse(prompt));
    [Fact]public void ExplicitZeroAmplitudeAllowed()
    {var after=RadialMotifEdit.Apply(Baseline(),RadialMotifEdit.Parse("set wave amplitude to 0 mm"));Assert.Equal(0,after.WaveAmplitudeMm);}
    [Fact]public void BoundsStillEnforced()=>Assert.Throws<DomainValidationException>(()=>RadialMotifEdit.Apply(Baseline(),RadialMotifEdit.Parse("decrease thickness by 0.9 mm")));
    [Fact]public void NoOpRefused()=>Assert.Throws<DomainValidationException>(()=>RadialMotifEdit.Apply(Baseline(),RadialMotifEdit.Parse("set thickness to 1 mm")));
    [Fact]public void ForgedEnumRefused()=>Assert.Throws<DomainValidationException>(()=>RadialMotifEdit.Apply(Baseline(),new((MotifEditField)99,MotifEditMode.Set,1)));
    [Fact]public void NonfiniteRefused()=>Assert.Throws<DomainValidationException>(()=>RadialMotifEdit.Apply(Baseline(),new(MotifEditField.Thickness,MotifEditMode.Set,double.NaN)));
}
