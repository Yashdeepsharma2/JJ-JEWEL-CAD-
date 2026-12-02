using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IUserSessionService
{
    Task<UserIdentity> SignInAsync(string email, string password, CancellationToken cancellationToken);
    Task<UserIdentity?> RefreshAsync(CancellationToken cancellationToken);
    Task SignOutAsync(CancellationToken cancellationToken);
}
