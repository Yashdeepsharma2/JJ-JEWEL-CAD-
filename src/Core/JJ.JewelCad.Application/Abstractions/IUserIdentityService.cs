using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IUserIdentityService
{
    Task<UserIdentity?> GetCurrentAsync(CancellationToken cancellationToken);
    Task SignOutAsync(CancellationToken cancellationToken);
}
