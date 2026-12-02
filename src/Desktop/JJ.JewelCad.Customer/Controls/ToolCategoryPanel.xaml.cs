using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace JJ.JewelCad.Customer.Controls;

public partial class ToolCategoryPanel : UserControl
{
    public ToolCategoryPanel() => InitializeComponent();

    public void FocusSearchBox()
    {
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
        SearchBox.SelectAll();
    }

    private async void SignIn_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not CustomerMainViewModel viewModel) return;

        var password = PasswordBox.Password;
        PasswordBox.Clear();
        await viewModel.SignInAsync(viewModel.Email, password, CancellationToken.None);
    }
}
