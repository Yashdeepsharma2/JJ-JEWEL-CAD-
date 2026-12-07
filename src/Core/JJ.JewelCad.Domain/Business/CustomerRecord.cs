using System.Net.Mail;

namespace JJ.JewelCad.Domain.Business;

/// <summary>Business customer, distinct from the application's signed-in CustomerProfile.</summary>
public sealed class CustomerRecord
{
    public CustomerRecord(Guid id, Guid businessId, string name, DateTimeOffset createdAt,
        DateTimeOffset modifiedAt, string? email = null, string? phone = null,
        string? address = null, string? category = null, string? notes = null,
        IEnumerable<Guid>? projectIds = null)
    {
        if (id == Guid.Empty || businessId == Guid.Empty || createdAt == default || modifiedAt < createdAt)
            throw new DomainValidationException("Customer identity or timestamps are invalid.", nameof(id));
        Id = id; BusinessId = businessId;
        Name = Guard.Required(name, nameof(name), 200);
        Email = Optional(email, 254);
        if (Email.Length > 0)
        {
            try { if (new MailAddress(Email).Address != Email) throw new FormatException(); }
            catch (FormatException) { throw new DomainValidationException("Invalid email address.", nameof(email)); }
        }
        Phone = Optional(phone, 40);
        if (Phone.Any(c => !char.IsDigit(c) && "+-(). ".IndexOf(c) < 0) ||
            (Phone.Length > 0 && Phone.Count(char.IsDigit) < 5))
            throw new DomainValidationException("Invalid contact phone number.", nameof(phone));
        Address = Optional(address, 2000); Category = Optional(category, 80); Notes = Optional(notes, 8000);
        var links = (projectIds ?? Array.Empty<Guid>()).Take(1001).ToArray();
        if (links.Length > 1000 || links.Contains(Guid.Empty))
            throw new DomainValidationException("Invalid customer project references.", nameof(projectIds));
        ProjectIds = Array.AsReadOnly(links.Distinct().ToArray());
        CreatedAt = createdAt.ToUniversalTime(); ModifiedAt = modifiedAt.ToUniversalTime();
    }
    public Guid Id { get; }
    public Guid BusinessId { get; }
    public string Name { get; }
    public string Email { get; }
    public string Phone { get; }
    public string Address { get; }
    public string Category { get; }
    public string Notes { get; }
    public IReadOnlyList<Guid> ProjectIds { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset ModifiedAt { get; }
    private static string Optional(string? text, int max) => (text is null || string.IsNullOrWhiteSpace(text))
        ? string.Empty : Guard.Required(text, nameof(text), max);
}
