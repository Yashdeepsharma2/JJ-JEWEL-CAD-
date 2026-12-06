using JJ.JewelCad.Domain.Projects;

namespace JJ.JewelCad.Domain.Business;

/// <summary>Immutable enquiry/order linked to a real project ID when a design exists. Null means unlinked, not verified.</summary>
public sealed class JewelleryOrder
{
    public JewelleryOrder(Guid id, CustomerRecord customer, string number, JewelleryCategory category,
        string description, int quantity, DateTimeOffset createdAt, DateTimeOffset modifiedAt,
        DateTimeOffset? deliveryDueAt = null, CadProject? project = null)
    {
        if (customer is null) throw new ArgumentNullException(nameof(customer));
        if (id == Guid.Empty || quantity < 1 || quantity > 100000 || createdAt == default || modifiedAt < createdAt ||
            !Enum.IsDefined(typeof(JewelleryCategory), category))
            throw new DomainValidationException("Invalid order fields.", nameof(id));
        // Explicit customer-project link avoids silently attaching an unrelated customer's design.
        if (project is not null && !customer.ProjectIds.Contains(project.Id))
            throw new DomainValidationException("Project is not associated with this customer.", nameof(project));
        Id = id; BusinessId = customer.BusinessId; CustomerId = customer.Id; ProjectId = project?.Id;
        Number = Guard.Required(number, nameof(number), 80); Category = category;
        Description = Guard.Required(description, nameof(description), 4000); Quantity = quantity;
        CreatedAt = createdAt.ToUniversalTime(); ModifiedAt = modifiedAt.ToUniversalTime();
        DeliveryDueAt = deliveryDueAt?.ToUniversalTime();
    }
    public Guid Id { get; }
    public Guid BusinessId { get; }
    public Guid CustomerId { get; }
    public Guid? ProjectId { get; }
    public string Number { get; }
    public JewelleryCategory Category { get; }
    public string Description { get; }
    public int Quantity { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset ModifiedAt { get; }
    public DateTimeOffset? DeliveryDueAt { get; }
}
