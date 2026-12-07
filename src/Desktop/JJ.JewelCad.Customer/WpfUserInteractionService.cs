using System.Windows;
using JJ.JewelCad.Application.Abstractions;

namespace JJ.JewelCad.Customer;

public sealed class WpfUserInteractionService : IUserInteractionService
{
    public Task<bool> ConfirmAsync(string title, string message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var owner = System.Windows.Application.Current?.MainWindow;
        var result = owner is null
            ? MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            : MessageBox.Show(owner, message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(result == MessageBoxResult.Yes);
    }
}
