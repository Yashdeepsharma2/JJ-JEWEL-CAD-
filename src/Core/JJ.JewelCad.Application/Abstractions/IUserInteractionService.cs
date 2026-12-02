namespace JJ.JewelCad.Application.Abstractions;

public interface IUserInteractionService
{
    Task<bool> ConfirmAsync(string title, string message, CancellationToken cancellationToken);
}
