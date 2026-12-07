using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IUserSessionService
{
    public Task<UserIdentity> SignInAsync(string email, string password, CancellationToken cancellationToken);
    public Task<UserIdentity?> RefreshAsync(CancellationToken cancellationToken);
    public Task SignOutAsync(CancellationToken cancellationToken);
}
