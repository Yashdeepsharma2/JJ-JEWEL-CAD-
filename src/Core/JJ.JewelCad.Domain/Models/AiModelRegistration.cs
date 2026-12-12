namespace JJ.JewelCad.Domain.Models;

[Flags]
public enum ModelCapabilities { Unknown = 0, Text = 1, Vision = 2, Reasoning = 4, Planning = 8, Coding = 16, TextTo3D = 32, ImageTo3D = 64, StructuredOutput = 128 }
public enum ModelAvailability { Unknown, Available, Unavailable }
public enum ModelCostStatus { Unknown, Free, Paid }
public enum ModelTask { Vision, Reasoning, Planning, Coding, TextTo3D, ImageTo3D }

/// <summary>Operator-reviewed metadata, not credentials, provider health or a commercial-use certificate.</summary>
public sealed record AiModelRegistration(int SchemaVersion, string ProviderId, string ModelId, string DisplayName, string? Version,
    ModelCapabilities Capabilities, int? ContextTokens, ModelCostStatus Cost, bool? CommercialUseAllowed,
    string? LicenceName, string? LicenceUrl, string? MetadataSourceUrl, DateTimeOffset? VerifiedAt,
    ModelAvailability Availability, DateTimeOffset? ObservedAt, bool ApprovedForRequests)
{
    public FreeAccessReview? FreeAccess { get; init; }
    public bool HasCurrentFreeHostedAccess(DateTimeOffset now, TimeSpan maximumAge) =>
        Cost == ModelCostStatus.Free && !IsStale(now, maximumAge) && FreeAccess?.IsEligible(now, maximumAge) == true;
    public void Validate()
    {
        FreeAccess?.Validate();
        if (SchemaVersion != 1 || !Bounded(ProviderId, 120) || !Bounded(ModelId, 160) || !Bounded(DisplayName, 160) || Version is { Length: > 160 } ||
            ((int)Capabilities & ~255) != 0 || ContextTokens is < 1 or > 2_000_000 || !Enum.IsDefined(typeof(ModelCostStatus), Cost) ||
            !Enum.IsDefined(typeof(ModelAvailability), Availability)) throw new DomainValidationException("Unsupported model registry identity/schema/metadata.");
        if ((Capabilities != ModelCapabilities.Unknown || ContextTokens.HasValue || Cost != ModelCostStatus.Unknown || ApprovedForRequests) &&
            (!Https(MetadataSourceUrl) || VerifiedAt is null)) throw new DomainValidationException("Model capability/cost/approval claims require a dated source, not model-name inference.");
        if (CommercialUseAllowed.HasValue && (!Https(LicenceUrl) || !Bounded(LicenceName, 200) || VerifiedAt is null))
            throw new DomainValidationException("Commercial-use declarations require exact licence/source and review date.");
        if (Availability != ModelAvailability.Unknown && ObservedAt is null) throw new DomainValidationException("Availability requires its observation timestamp.");
        if (MetadataSourceUrl is { Length: > 2000 } || LicenceUrl is { Length: > 2000 }) throw new DomainValidationException("Model source URLs exceed supported limits.");
    }
    public bool IsStale(DateTimeOffset now, TimeSpan maximumAge) => maximumAge <= TimeSpan.Zero || !VerifiedAt.HasValue ||
        VerifiedAt.Value > now || now - VerifiedAt.Value > maximumAge;
    private static bool Bounded(string? text, int max) => !string.IsNullOrWhiteSpace(text) && text!.Length <= max && !text.Any(char.IsControl) && text == text.Trim();
    private static bool Https(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;
}
