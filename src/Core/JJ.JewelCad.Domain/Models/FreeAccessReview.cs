namespace JJ.JewelCad.Domain.Models;

public enum ModelAccessKind { Unknown, FreeHosted, TrialCredits, OpenWeights, SelfHosted, Paid }

/// <summary>Dated operator review, not a live quota check or a promise of zero cost.</summary>
public sealed record FreeAccessReview(ModelAccessKind Kind, string SourceUrl, DateTimeOffset VerifiedAt,
    bool ApiAccessIncluded, string Conditions)
{
    public void Validate()
    {
        if (!Enum.IsDefined(typeof(ModelAccessKind), Kind) || !Uri.TryCreate(SourceUrl, UriKind.Absolute, out var source) ||
            source.Scheme != "https" || source.UserInfo.Length != 0 || source.Query.Length != 0 || source.Fragment.Length != 0 ||
            SourceUrl.Length > 2000 || string.IsNullOrWhiteSpace(Conditions) || Conditions.Length > 1000 || Conditions.Any(char.IsControl))
            throw new DomainValidationException("Free-access classification requires bounded conditions and an HTTPS source without credentials/query/fragment.");
    }
    public bool IsEligible(DateTimeOffset now, TimeSpan maximumAge)
    {
        Validate();
        return Kind == ModelAccessKind.FreeHosted && ApiAccessIncluded && maximumAge > TimeSpan.Zero &&
            VerifiedAt <= now && now - VerifiedAt <= maximumAge;
    }
}
