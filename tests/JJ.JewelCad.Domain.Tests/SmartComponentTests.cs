using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class SmartComponentTests
{
    [Fact] public void StandardDefinitionsHaveUniqueExactIds()
    {
        var c=SmartComponentCatalogue.Standard();Assert.NotEmpty(c.Components);Assert.Equal(c.Components.Count,c.Components.Select(d=>d.ComponentId).Distinct().Count());
        Assert.All(c.Components,d=>{Assert.Same(d,c.Resolve(d.ComponentId,d.Version));Assert.Equal(1,d.SchemaVersion);});
    }
    [Fact] public void UnknownVersionDoesNotSubstitute()
    {
        var c=SmartComponentCatalogue.Standard();var first=c.Components.First();Assert.Throws<DomainValidationException>(()=>c.Resolve(first.ComponentId,first.Version+100));
    }
    [Fact] public void DuplicateDefinitionsRejected()
    {
        var d=SmartComponentCatalogue.Standard().Components.First();Assert.Throws<DomainValidationException>(()=>new SmartComponentCatalogue(new[]{d,d}));
    }
    [Fact] public void AllExposedNumericDefinitionsBuildPositiveMeshesAtDefaults()
    {
        foreach(var d in SmartComponentCatalogue.Standard().Components.Where(c=>c.SupportsNumericEditing))
        {var m=d.Generate(d.DefaultValues);Assert.True(m.IsClosedManifold());Assert.True(m.HasNoDegenerateTriangles());Assert.True(m.VolumeCubicMillimeters()>0);}
    }
    [Fact] public void UnknownAndMissingParametersRefused()
    {
        var d=SmartComponentCatalogue.Standard().Components.First(c=>c.ParameterSchema.Count>0&&c.SupportsNumericEditing);
        Assert.Throws<DomainValidationException>(()=>d.Generate(new Dictionary<string,double>()));
        var bad=d.DefaultValues.ToDictionary(p=>p.Key,p=>p.Value);bad.Add("script",1);Assert.Throws<DomainValidationException>(()=>d.Generate(bad));
    }
    [Fact] public void EditedProngUsesOriginalEngine()
    {
        var d=SmartComponentCatalogue.Standard().Resolve("prong-round",1);var values=d.DefaultValues.ToDictionary(p=>p.Key,p=>p.Value);
        var old=d.Generate(values).VolumeCubicMillimeters();values["length"]+=1;Assert.NotEqual(old,d.Generate(values).VolumeCubicMillimeters());
    }
    [Fact] public void ConfigurationRejectsSelfDependencies()
    {
        var c=SmartComponentCatalogue.Standard();var d=c.Components.First();var id=Guid.NewGuid();
        Assert.Throws<DomainValidationException>(()=>new SmartComponentConfiguration(1,id,d.ComponentId,d.Version,d.DefaultValues.ToDictionary(p=>p.Key,p=>p.Value),0,0,0,0,new[]{id}).Validate(c));
    }
}
