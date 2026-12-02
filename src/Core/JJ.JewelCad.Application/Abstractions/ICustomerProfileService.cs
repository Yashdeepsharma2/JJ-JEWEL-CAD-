using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface ICustomerProfileService
{
    Task<CustomerProfile?> GetAsync(string userId, CancellationToken cancellationToken);
    Task<CustomerProfile> SaveAsync(CustomerProfile profile, CancellationToken cancellationToken);
}
