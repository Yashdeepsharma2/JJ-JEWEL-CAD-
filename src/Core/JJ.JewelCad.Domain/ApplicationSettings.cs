namespace JJ.JewelCad.Domain;

public sealed class ApplicationSettings
{
    public const int CurrentSchemaVersion = 1;

    public ApplicationSettings(int schemaVersion, string theme, string measurementUnit, string? preferredProviderId)
    {
        if (schemaVersion is < 1 or > CurrentSchemaVersion)
        {
            throw new DomainValidationException("Settings schema version is unsupported.", nameof(schemaVersion));
        }

        Theme = Guard.Required(theme, nameof(theme), 32);
        MeasurementUnit = Guard.Required(measurementUnit, nameof(measurementUnit), 32);
        PreferredProviderId = (preferredProviderId is null || string.IsNullOrWhiteSpace(preferredProviderId))
            ? null
            : Guard.Required(preferredProviderId, nameof(preferredProviderId), 120);
        SchemaVersion = schemaVersion;
    }

    public int SchemaVersion { get; }
    public string Theme { get; }
    public string MeasurementUnit { get; }
    public string? PreferredProviderId { get; }
}
