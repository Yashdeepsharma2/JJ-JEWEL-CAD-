namespace JJ.JewelCad.Domain.DesignExploration;

/// <summary>User-correctable descriptors, never historical authenticity or physical-strength categories.</summary>
public enum DesignStyleDescriptor { Unclassified, Minimalist, Classic, Traditional, Contemporary, ModernGeometric, VintageInspired, ArtDecoInspired, FloralOrganic, Ornamental, Sculptural, Architectural, NatureInspired }
public sealed record MotifDesignDna(int SchemaVersion,Guid SourceObjectId,string SourceRevision,
    RadialMotifParameters Source,DesignStyleDescriptor Style,string Evidence,
    double BandToRadiusRatio,double ThicknessToRadiusRatio)
{
    public MotifDesignDna CorrectStyle(DesignStyleDescriptor style)
    {
        if(!Enum.IsDefined(typeof(DesignStyleDescriptor),style))throw new DomainValidationException("Unsupported style descriptor.");
        return this with{Style=style};
    }
}
public sealed record MotifVariationProposal(Guid VariationId,Guid SourceObjectId,string SourceRevision,
    RadialMotifParameters Original,RadialMotifParameters Proposed,DesignStyleDescriptor Style,string Difference);

/// <summary>Recipe-evidence exploration for one supported motif family, NOT general AI style recognition.</summary>
public static class MotifDesignExploration
{
    public static MotifDesignDna Analyze(Guid sourceId,string revision,RadialMotifParameters source)
    {
        if(sourceId==Guid.Empty||(revision is null || string.IsNullOrWhiteSpace(revision))||revision.Length>256||revision.Any(char.IsControl))throw new DomainValidationException("Actual source identity and bounded revision required.");
        if(source is null)throw new DomainValidationException("Source recipe required.");source.Validate();
        return new(1,sourceId,revision,source,DesignStyleDescriptor.Unclassified,
            "Recipe-derived polar annulus, extruded along Z; rotational repetition. No gemstone/setting/bail, material or cultural style inferred. Geometry baseline verification must run in Rhino.",
            source.BandWidthMm/source.RadiusMm,source.ThicknessMm/source.RadiusMm);
    }
    public static IReadOnlyList<MotifVariationProposal> Propose(MotifDesignDna dna,MotifEditField allowedField,
        IReadOnlyList<double> explicitValues,bool preserveSilhouette,CancellationToken cancellationToken=default)
    {
        if(dna is null||dna.SchemaVersion!=1)throw new DomainValidationException("Supported Design DNA required.");
        _=Analyze(dna.SourceObjectId,dna.SourceRevision,dna.Source);
        if(!Enum.IsDefined(typeof(DesignStyleDescriptor),dna.Style)||!Enum.IsDefined(typeof(MotifEditField),allowedField))throw new DomainValidationException("Invalid descriptor or field.");
        if(preserveSilhouette&&allowedField!=MotifEditField.Thickness)throw new DomainValidationException("Protected XY silhouette permits thickness changes only.");
        if(explicitValues is null||explicitValues.Count<1||explicitValues.Count>5||explicitValues.Distinct().Count()!=explicitValues.Count)
            throw new DomainValidationException("Supply 1–5 distinct explicit dimension values; no automatic style dimensions.");
        var result=new List<MotifVariationProposal>();
        foreach(var value in explicitValues)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var proposed=RadialMotifEdit.Apply(dna.Source,new(allowedField,MotifEditMode.Set,value));
            // Zero amplitude has circular geometry; changing its phase/lobes is not offered as a creative variation.
            result.Add(new(Guid.NewGuid(),dna.SourceObjectId,dna.SourceRevision,dna.Source,proposed,dna.Style,
                allowedField+" changed to "+value.ToString("G17",System.Globalization.CultureInfo.InvariantCulture)+" mm. All other recipe fields preserved. Distinct parameters, not a numerical visual-diversity score."));
        }
        return Array.AsReadOnly(result.ToArray());
    }
}
