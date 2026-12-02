using System.ComponentModel;
using System.Windows;

namespace JJ.JewelCad.Owner;

public partial class MainWindow : Window
{
    private readonly OwnerMainViewModel _viewModel;

    public MainWindow(OwnerMainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.InitializeAsync(CancellationToken.None);
        Closing += OnClosing;
    }

    private async void SignIn_Click(object sender, RoutedEventArgs e)
    {
        var password = PasswordBox.Password;
        PasswordBox.Clear();
        await _viewModel.SignInAsync(EmailBox.Text, password, CancellationToken.None);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => _viewModel.CancelPendingOperations();

    private void OnClosing(object? sender, CancelEventArgs e) => _viewModel.CancelPendingOperations();
}
