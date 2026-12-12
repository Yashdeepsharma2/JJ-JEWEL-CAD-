namespace JJ.JewelCad.Domain;

/// <summary>
/// One persisted catalogue record. The parametric definition is embedded verbatim; catalogue metadata
/// (recorded carat, colour, transparency, RI, density provenance) is kept separately so a definition
/// is never polluted by what is known about ONE physical stone.
/// <see cref="IsVerifiedReferenceData"/> is true only for user-attested entries (e.g. a certificate);
/// built-in reference rows are always marked as published-range midpoints, never as certified facts.
/// </summary>
public sealed record GemstoneCatalogueEntry(
    string Id,
    int Version,
    GemstoneDefinition Definition,
    double? KnownCaratWeight,
    string? Colour,
    string? Transparency,
    double? RefractiveIndex,
    string? RefractiveIndexSource,
    double DensityGramsPerCubicCentimeter,
    string DensitySource,
    bool IsVerifiedReferenceData,
    string? CatalogueNotes,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc)
{
    public const int CurrentVersion = 1;

    public static GemstoneCatalogueEntry FromDefinition(
        GemstoneDefinition definition,
        double? knownCaratWeight = null,
        string? colour = null,
        string? transparency = null,
        double? refractiveIndex = null,
        string? refractiveIndexSource = null,
        double? densityGramsPerCubicCentimeter = null,
        string? densitySource = null,
        bool isVerifiedReferenceData = false,
        string? catalogueNotes = null)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        var validation = definition.Validate();
        if (!validation.IsValid)
            throw new DomainValidationException("The gemstone definition failed validation and cannot enter the catalogue.", nameof(definition));
        if (knownCaratWeight is { } carat && (!Guard.IsFiniteValue(carat) || carat <= 0d || carat > 300d))
            throw new DomainValidationException("A recorded carat weight must be finite and within (0, 300] ct.", nameof(knownCaratWeight));
        if (colour is { Length: > 80 })
            throw new DomainValidationException("A colour description may not exceed 80 characters.", nameof(colour));
        if (transparency is { Length: > 80 })
            throw new DomainValidationException("A transparency description may not exceed 80 characters.", nameof(transparency));
        if (refractiveIndex is { } ri && (!Guard.IsFiniteValue(ri) || ri <= 1d || ri > 4d))
            throw new DomainValidationException("Refractive index must be finite and within (1, 4].", nameof(refractiveIndex));
        if (refractiveIndex is not null && (refractiveIndexSource is null || string.IsNullOrWhiteSpace(refractiveIndexSource)))
            throw new DomainValidationException("A refractive index requires its source to be recorded.", nameof(refractiveIndexSource));

        var density = densityGramsPerCubicCentimeter;
        var source = densitySource;
        if (density is not null)
        {
            if (!Guard.IsFiniteValue(density.Value) || density.Value <= 0d || density.Value > 25d || string.IsNullOrWhiteSpace(source))
                throw new DomainValidationException("An explicit density requires a finite (0,25] value and its own recorded source; no reference-source substitution.");
        }
        else
        {
            if (definition.Category == GemstoneCategory.Other)
                throw new DomainValidationException("Other gemstone species requires explicit sourced density; no placeholder material density assumed.");
            var reference = GemstoneReferenceData.For(definition.Category);
            density = reference.DensityGramsPerCubicCentimeter;
            source = reference.DensitySource;
        }

        var now = DateTimeOffset.UtcNow;
        var entry = new GemstoneCatalogueEntry(
            Guid.NewGuid().ToString("D"),
            CurrentVersion,
            definition,
            knownCaratWeight,
            (colour is null || string.IsNullOrWhiteSpace(colour)) ? null : colour.Trim(),
            (transparency is null || string.IsNullOrWhiteSpace(transparency)) ? null : transparency.Trim(),
            refractiveIndex,
            (refractiveIndexSource is null || string.IsNullOrWhiteSpace(refractiveIndexSource)) ? null : refractiveIndexSource.Trim(),
            density.Value,
            source!.Trim(),
            isVerifiedReferenceData,
            (catalogueNotes is null || string.IsNullOrWhiteSpace(catalogueNotes)) ? null : catalogueNotes.Trim(),
            now,
            now);
        entry.ValidateForCatalogue();
        return entry;
    }

    /// <summary>Validation at persistence/use boundaries, including callers that bypass the factory.</summary>
    public void ValidateForCatalogue()
    {
        if (!Guid.TryParse(Id, out var id) || id == Guid.Empty || Version != CurrentVersion || Definition is null || !Definition.Validate().IsValid)
            throw new DomainValidationException("Catalogue identity/version/definition is invalid.");
        if (KnownCaratWeight is { } weight && (!Guard.IsFiniteValue(weight) || weight <= 0 || weight > 300))
            throw new DomainValidationException("Recorded carat weight is outside (0,300].");
        if (!Guard.IsFiniteValue(DensityGramsPerCubicCentimeter) || DensityGramsPerCubicCentimeter <= 0 || DensityGramsPerCubicCentimeter > 25 ||
            string.IsNullOrWhiteSpace(DensitySource) || DensitySource.Length > 2000)
            throw new DomainValidationException("Catalogue density requires a finite (0,25] value and bounded recorded source.");
        if (RefractiveIndex is { } ri && (!Guard.IsFiniteValue(ri) || ri <= 1 || ri > 4 || string.IsNullOrWhiteSpace(RefractiveIndexSource)))
            throw new DomainValidationException("Catalogue refractive index requires a finite (1,4] value and recorded source.");
        if (Colour is { Length: > 80 } || Transparency is { Length: > 80 } || RefractiveIndexSource is { Length: > 2000 } || CatalogueNotes is { Length: > 4000 })
            throw new DomainValidationException("Catalogue metadata exceeds its supported bounds.");
        if (CreatedUtc == default || UpdatedUtc == default || UpdatedUtc < CreatedUtc)
            throw new DomainValidationException("Catalogue timestamps are missing or out of order.");
    }

    public GemstoneCatalogueEntry Touch() => this with { UpdatedUtc = DateTimeOffset.UtcNow };

    public GemstoneCatalogueEntry WithDefinition(GemstoneDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (!definition.Validate().IsValid)
            throw new DomainValidationException("The gemstone definition failed validation.", nameof(definition));
        return this with { Definition = definition, UpdatedUtc = DateTimeOffset.UtcNow };
    }

    public string SearchableText =>
        $"{Definition.Name} {Definition.Category} {Definition.Shape} {Definition.Cut} {Colour} {CatalogueNotes}".ToLowerInvariant();
}
