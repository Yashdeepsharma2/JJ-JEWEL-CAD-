namespace JJ.JewelCad.Domain;

public sealed class UserIdentity
{
    public UserIdentity(string subject, string email, bool emailVerified)
    {
        Subject = Guard.Required(subject, nameof(subject), 200);
        Email = Guard.Required(email, nameof(email), 320);
        if (Email.IndexOf("@", StringComparison.Ordinal) < 0 || Email.StartsWith("@", StringComparison.Ordinal))
        {
            throw new DomainValidationException("Email address is not valid.", nameof(email));
        }

        EmailVerified = emailVerified;
    }

    public string Subject { get; }
    public string Email { get; }
    public bool EmailVerified { get; }
}
