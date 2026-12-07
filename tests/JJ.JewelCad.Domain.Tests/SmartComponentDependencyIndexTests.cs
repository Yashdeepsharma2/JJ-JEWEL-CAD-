using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class SmartComponentDependencyIndexTests
{
    private static readonly SmartComponentCatalogue Catalogue=SmartComponentCatalogue.Standard();
    private static SmartComponentConfiguration Instance(params Guid[] dependencies)
    {
        var d=Catalogue.Components.First(c=>c.SupportsNumericEditing);
        return new(1,Guid.NewGuid(),d.ComponentId,d.Version,d.DefaultValues.ToDictionary(p=>p.Key,p=>p.Value),0,0,0,0,dependencies);
    }
    [Fact]public void EmptyIndexIsNotAnAssembly(){var index=new SmartComponentDependencyIndex(Array.Empty<SmartComponentConfiguration>(),Catalogue);Assert.Empty(index.DependencyOrder);}
    [Fact]public void Ordering(){var a=Instance();var b=Instance(a.InstanceId);var c=Instance(b.InstanceId);var i=new SmartComponentDependencyIndex(new[]{c,b,a},Catalogue);Assert.Equal(new[]{a.InstanceId,b.InstanceId,c.InstanceId},i.DependencyOrder);}
    [Fact]public void AffectedExcludesUnrelated(){var a=Instance();var b=Instance(a.InstanceId);var other=Instance();var i=new SmartComponentDependencyIndex(new[]{a,b,other},Catalogue);Assert.Equal(new[]{a.InstanceId,b.InstanceId},i.Affected(a.InstanceId));}
    [Fact]public void LeafScopeIncludesOnlySelf(){var a=Instance();var b=Instance(a.InstanceId);var i=new SmartComponentDependencyIndex(new[]{a,b},Catalogue);Assert.Equal(new[]{b.InstanceId},i.Affected(b.InstanceId));}
    [Fact]public void DuplicateIdentityRefused(){var a=Instance();Assert.Throws<DomainValidationException>(()=>new SmartComponentDependencyIndex(new[]{a,a},Catalogue));}
    [Fact]public void MissingReferenceRefused()=>Assert.Throws<DomainValidationException>(()=>new SmartComponentDependencyIndex(new[]{Instance(Guid.NewGuid())},Catalogue));
    [Fact]public void CycleRefused(){var a=Instance();var b=Instance(a.InstanceId);a=a with{Dependencies=new[]{b.InstanceId}};Assert.Throws<DomainValidationException>(()=>new SmartComponentDependencyIndex(new[]{a,b},Catalogue));}
    [Fact]public void SelfDependencyRefused(){var a=Instance();a=a with{Dependencies=new[]{a.InstanceId}};Assert.Throws<DomainValidationException>(()=>new SmartComponentDependencyIndex(new[]{a},Catalogue));}
    [Fact]public void UnknownChangedInstanceRefused(){var i=new SmartComponentDependencyIndex(new[]{Instance()},Catalogue);Assert.Throws<DomainValidationException>(()=>i.Affected(Guid.NewGuid()));}
    [Fact]public void UnknownVersionRefused(){var a=Instance() with{DefinitionVersion=int.MaxValue};Assert.Throws<DomainValidationException>(()=>new SmartComponentDependencyIndex(new[]{a},Catalogue));}
    [Fact]public void DiamondHasNoDuplicateAffectedInstances(){var a=Instance();var b=Instance(a.InstanceId);var c=Instance(a.InstanceId);var d=Instance(b.InstanceId,c.InstanceId);var i=new SmartComponentDependencyIndex(new[]{d,c,b,a},Catalogue);var affected=i.Affected(a.InstanceId);Assert.Equal(4,affected.Count);Assert.Equal(4,affected.Distinct().Count());Assert.Equal(d.InstanceId,affected.Last());}
    [Fact]public void BudgetRefused()=>Assert.Throws<DomainValidationException>(()=>new SmartComponentDependencyIndex(Enumerable.Repeat(Instance(),2001),Catalogue));
}
