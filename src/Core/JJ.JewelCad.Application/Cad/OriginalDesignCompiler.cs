using JJ.JewelCad.Domain;
namespace JJ.JewelCad.Application.Cad;

public enum OriginalDesignOperation { SamplePolarBoundary, BuildAnnularExtrusion, ValidateClosedOutwardMesh }
public sealed record OriginalMotifCompilation(int SchemaVersion,RadialMotifParameters Specification,SettingMesh Geometry,
    IReadOnlyList<OriginalDesignOperation> Operations,IReadOnlyList<string> Warnings);
/// <summary>One allowlisted original engine. A mesh compilation is not Rhino execution or approval.</summary>
public static class OriginalDesignCompiler
{
    public static OriginalMotifCompilation Compile(RadialMotifParameters specification)
    {
        if(specification is null)throw new DomainValidationException("Original motif specification required.");
        var geometry=RadialMotifDesign.Generate(specification);
        return new(1,specification,geometry,Array.AsReadOnly(new[]{OriginalDesignOperation.SamplePolarBoundary,
            OriginalDesignOperation.BuildAnnularExtrusion,OriginalDesignOperation.ValidateClosedOutwardMesh}),
            Array.AsReadOnly(new[]{"Faceted polar annulus in world XY; sample count controls tessellation, not smooth surfaces.",
                "No bail, gemstone, fit, alloy, manufacturing tolerance or physical readiness is inferred.",
                "Only the managed selected motif may be wholly regenerated. No subfeature, arbitrary surface or SubD edit support."}));
    }
}
