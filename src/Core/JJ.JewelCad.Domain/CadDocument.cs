namespace JJ.JewelCad.Domain;

public sealed class CadDocument
{
    public CadDocument(
        string documentId,
        string name,
        string revision,
        string? fileName,
        DateTimeOffset modifiedAt,
        bool isModified = false,
        string? units = null,
        double? absoluteTolerance = null,
        bool isActive = false)
    {
        DocumentId = Guard.Required(documentId, nameof(documentId), 200);
        Name = Guard.Required(name, nameof(name), 240);
        Revision = Guard.Required(revision, nameof(revision), 120);
        FileName = (fileName is null || string.IsNullOrWhiteSpace(fileName)) ? null : Guard.Required(fileName, nameof(fileName), 260);
        ModifiedAt = modifiedAt.ToUniversalTime();
        IsModified = isModified;
        Units = (units is null || string.IsNullOrWhiteSpace(units)) ? null : Guard.Required(units, nameof(units), 80);
        if (absoluteTolerance.HasValue && (double.IsNaN(absoluteTolerance.Value) || double.IsInfinity(absoluteTolerance.Value) || absoluteTolerance.Value <= 0))
            throw new DomainValidationException("Document absolute tolerance must be finite and positive.", nameof(absoluteTolerance));
        AbsoluteTolerance = absoluteTolerance;
        IsActive = isActive;
    }

    public string DocumentId { get; }
    public string Name { get; }
    public string Revision { get; }
    public string? FileName { get; }
    /// <summary>Observation timestamp from the companion, not a claimed file-save timestamp.</summary>
    public DateTimeOffset ModifiedAt { get; }
    public bool IsModified { get; }
    public string? Units { get; }
    public double? AbsoluteTolerance { get; }
    public bool IsActive { get; }
}
