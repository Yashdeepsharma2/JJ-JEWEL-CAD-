namespace JJ.JewelCad.Domain.Briefs;

public enum ReferenceClaimKind { AiObservation, AiEstimate, UserAssertion, Unknown }
public sealed record ReferenceRegion(double X, double Y, double Width, double Height)
{
    public void Validate()
    {
        if (new[] { X, Y, Width, Height }.Any(v => !Guard.IsFiniteValue(v)) || X < 0 || Y < 0 || Width <= 0 || Height <= 0 || X + Width > 1 || Y + Height > 1)
            throw new DomainValidationException("Reference region must fit within normalized image coordinates; no physical scale inferred.");
    }
}
public sealed record ReferenceRequirement(string Id, string Text, ReferenceClaimKind Kind, string? ReferenceId,
    ReferenceRegion? Region, double? ReportedConfidence, bool UserReviewed)
{
    public void Validate(IReadOnlyCollection<string> suppliedReferenceIds)
    {
        if (string.IsNullOrWhiteSpace(Id) || Id.Length > 80 || Id.Any(char.IsControl) || string.IsNullOrWhiteSpace(Text) || Text.Length > 1000 ||
            Text.Any(c => char.IsControl(c) && c is not '\n' and not '\t') || !Enum.IsDefined(typeof(ReferenceClaimKind), Kind)) throw new DomainValidationException("Invalid reference finding.");
        if (suppliedReferenceIds is null || suppliedReferenceIds.Count > 10 || ReferenceId is not null && !suppliedReferenceIds.Contains(ReferenceId)) throw new DomainValidationException("Finding references an unsupplied image; no invented identity.");
        if (Region is not null) { if (ReferenceId is null) throw new DomainValidationException("Region needs a supplied reference identity."); Region.Validate(); }
        if (ReportedConfidence.HasValue && (!Guard.IsFiniteValue(ReportedConfidence.Value) || ReportedConfidence < 0 || ReportedConfidence > 1)) throw new DomainValidationException("Provider-reported confidence must be [0,1], not manufactured certainty.");
    }
}
