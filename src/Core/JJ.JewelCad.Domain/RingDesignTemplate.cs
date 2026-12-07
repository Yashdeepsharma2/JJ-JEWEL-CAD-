namespace JJ.JewelCad.Domain;

/// <summary>
/// Immutable, versioned advanced-ring design template. Stable identifier, bounded metadata, full
/// validated parameter closure and an explicit parameter version for migration. Templates never
/// reference external artwork; preview metadata is free-text only.
/// </summary>
public sealed class RingDesignTemplate
{
    public const int CurrentVersion = 1;

    public RingDesignTemplate(
        string templateId,
        string name,
        string category,
        int version,
        DateTimeOffset createdUtc,
        DateTimeOffset updatedUtc,
        string? previewNote,
        RingDesignParameters parameters)
    {
        TemplateId = Guard.Required(templateId, nameof(templateId), 40);
        if (!Guid.TryParse(templateId, out _))
            throw new DomainValidationException("A template identifier must be a GUID.", nameof(templateId));
        Name = Guard.Required(name, nameof(name), 120);
        Category = Guard.Required(category, nameof(category), 80);
        if (version < 1)
            throw new DomainValidationException("Template version must be positive.", nameof(version));
        Version = version;
        CreatedUtc = createdUtc.ToUniversalTime();
        UpdatedUtc = updatedUtc.ToUniversalTime();
        PreviewNote = (previewNote is null || string.IsNullOrWhiteSpace(previewNote)) ? null : Guard.Required(previewNote, nameof(previewNote), 512);
        Parameters = parameters ?? throw new ArgumentNullException(nameof(parameters));
    }

    public string TemplateId { get; }
    public string Name { get; }
    public string Category { get; }
    public int Version { get; }
    public DateTimeOffset CreatedUtc { get; }
    public DateTimeOffset UpdatedUtc { get; }
    public string? PreviewNote { get; }
    public RingDesignParameters Parameters { get; }

    public string FingerprintSource =>
        TemplateId + "|" + Version.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + Parameters.DisplayName;

    public GeometryValidationResult Validate(ModellingPrecision precision)
    {
        if (precision is null) throw new ArgumentNullException(nameof(precision));
        var issues = new List<GeometryValidationIssue>();
        issues.AddRange(Parameters.Validate(precision).Issues);
        if (UpdatedUtc < CreatedUtc)
            issues.Add(new GeometryValidationIssue("template.timestamps.inverted", "Template update time precedes its creation time.", GeometryValidationSeverity.Error, nameof(UpdatedUtc)));
        return new GeometryValidationResult(issues);
    }

    public RingDesignTemplate WithParameters(RingDesignParameters parameters) =>
        new(TemplateId, Name, Category, Version + 1, CreatedUtc, DateTimeOffset.UtcNow, PreviewNote, parameters);

    public RingDesignTemplate Renamed(string name, string? previewNote) =>
        new(TemplateId, Guard.Required(name, nameof(name), 120), Category, Version + 1, CreatedUtc, DateTimeOffset.UtcNow, previewNote ?? PreviewNote, Parameters);

    public RingDesignTemplate DuplicatedAs(string newTemplateId, string name) =>
        new(newTemplateId, name, Category, 1, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, PreviewNote, Parameters);

    /// <summary>Validated import path for persisted/external template data. Older versions migrate forward here; anything unrecognized fails closed.</summary>
    public static RingDesignTemplate Import(
        string templateId,
        string name,
        string category,
        int version,
        DateTimeOffset createdUtc,
        DateTimeOffset updatedUtc,
        string? previewNote,
        RingDesignParameters parameters)
    {
        if (version is < 1)
            throw new DomainValidationException("Template version must be positive.", nameof(version));
        if (version > CurrentVersion)
            throw new DomainValidationException("The template was written by a newer version of JJ-JEWEL-CAD and cannot be migrated forward safely.", nameof(version));
        // v1 is the current version; no migrations are required yet. Future migrations chain here.
        return new RingDesignTemplate(templateId, name, category, version, createdUtc, updatedUtc, previewNote, parameters);
    }
}
