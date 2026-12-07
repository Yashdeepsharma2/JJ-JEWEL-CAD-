namespace JJ.JewelCad.Application.Abstractions;

public interface IUserInteractionService
{
    public Task<bool> ConfirmAsync(string title, string message, CancellationToken cancellationToken);
}
