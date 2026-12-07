using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface ICustomerProfileService
{
    public Task<CustomerProfile?> GetAsync(string userId, CancellationToken cancellationToken);
    public Task<CustomerProfile> SaveAsync(CustomerProfile profile, CancellationToken cancellationToken);
}
