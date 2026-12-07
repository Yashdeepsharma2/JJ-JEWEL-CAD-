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

}
