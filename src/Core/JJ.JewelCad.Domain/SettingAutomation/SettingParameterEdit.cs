namespace JJ.JewelCad.Domain;

/// <summary>Single-value reviewed edits reuse existing family allowlists; no optimizer/search or guessed ranges.</summary>
public static class SettingParameterEdit
{
    public static SettingDefinition Apply(SettingDefinition original,string edits)
    {
        var axes=OptimizationAxisInput.Parse(edits);
        if(axes.Any(a=>a.Samples.Count!=1))throw new DomainValidationException("Direct edit requires exactly one explicit value per field, not search samples.");
        var candidate=SettingFamilyOptimization.Apply(original,axes.ToDictionary(a=>a.Name,a=>a.Samples[0],StringComparer.Ordinal));
        if(SettingPersistence.Serialize(SettingDefinition.Restore(original.Id,original.Name,original.Stone,candidate.Configuration,original.Seat,original.Dimensions,original.ParentComponentId,original.ComponentRole,original.IsTemplate,original.TemplateId,original.Revision,original.GeneratedRevision))==SettingPersistence.Serialize(original))
            throw new DomainValidationException("No setting parameter changed.");
        return candidate;
    }
}
