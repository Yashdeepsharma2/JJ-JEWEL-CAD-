using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IUserIdentityService
{
    public Task<UserIdentity?> GetCurrentAsync(CancellationToken cancellationToken);
    public Task SignOutAsync(CancellationToken cancellationToken);
}
