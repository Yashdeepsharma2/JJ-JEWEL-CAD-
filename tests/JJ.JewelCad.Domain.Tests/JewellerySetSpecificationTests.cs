using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.DesignWorkspace;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class JewellerySetSpecificationTests
{
    private static JewellerySetSpecification Spec(params JewellerySetMember[] members)=>new(1,Guid.NewGuid(),"document","revision","Test set",members);
    [Fact]public void DuplicateObjectRefused(){var m=new JewellerySetMember(Guid.NewGuid(),null,"Ring");Assert.Throws<DomainValidationException>(()=>Spec(m,m));}
    [Fact]public void MissingParentRefused()=>Assert.Throws<DomainValidationException>(()=>Spec(new(Guid.NewGuid(),Guid.NewGuid(),"Stone")));
    [Fact]public void CycleRefused(){var a=Guid.NewGuid();var b=Guid.NewGuid();Assert.Throws<DomainValidationException>(()=>Spec(new(a,b,"A"),new(b,a,"B")));}
    [Fact]public void ContextMustMatch(){var s=Spec(new(Guid.NewGuid(),null,"Ring"));s.CheckContext("document","revision");Assert.Throws<DomainValidationException>(()=>s.CheckContext("other","revision"));Assert.Throws<DomainValidationException>(()=>s.CheckContext("document","stale"));}
    [Fact]public void MissingObjectsIdentified(){var a=Guid.NewGuid();var b=Guid.NewGuid();var s=Spec(new(a,null,"Ring"),new(b,null,"Pendant"));Assert.Equal(b,Assert.Single(s.MissingObjects(new[]{a})));}
    [Fact]public void ScopedHierarchyDoesNotAffectUnrelatedDesign(){var a=Guid.NewGuid();var b=Guid.NewGuid();var c=Guid.NewGuid();var s=Spec(new(a,null,"Ring"),new(b,a,"Stone"),new(c,null,"Pendant"));Assert.Equal(2,s.Descendants(a).Count);Assert.DoesNotContain(c,s.Descendants(a));}
    [Fact]public void EmptySetRefused()=>Assert.Throws<DomainValidationException>(()=>Spec());
    [Fact]public void BoundedSet()=>Assert.Throws<DomainValidationException>(()=>Spec(Enumerable.Range(0,257).Select(_=>new JewellerySetMember(Guid.NewGuid(),null,"Part")).ToArray()));
}
