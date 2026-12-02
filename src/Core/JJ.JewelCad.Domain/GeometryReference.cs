namespace JJ.JewelCad.Domain;

/// <summary>Stable application link to an actual Rhino object; it contains no RhinoCommon geometry instance.</summary>
public sealed class GeometryReference
{
    public GeometryReference(string documentId, string rhinoObjectId, GeometryRepresentationKind kind, string componentId, DateTimeOffset createdAt)
    {
        DocumentId = Guard.Required(documentId, nameof(documentId), 200);
        RhinoObjectId = Guard.Required(rhinoObjectId, nameof(rhinoObjectId), 80);
        if (!Enum.IsDefined(typeof(GeometryRepresentationKind), kind))
            throw new DomainValidationException("Geometry representation kind is unsupported.", nameof(kind));
        Kind = kind;
        ComponentId = Guard.Required(componentId, nameof(componentId), 80);
        CreatedAt = createdAt.ToUniversalTime();
    }

    public string DocumentId { get; }
    public string RhinoObjectId { get; }
    public GeometryRepresentationKind Kind { get; }
    public string ComponentId { get; }
    public DateTimeOffset CreatedAt { get; }
}
