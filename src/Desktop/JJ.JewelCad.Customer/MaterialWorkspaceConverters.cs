using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace JJ.JewelCad.Customer;

/// <summary>
/// Binds a group of radio buttons to one enum property.
///
/// <para>Each button passes its own value as the converter parameter and is checked when the property equals it. Convert back
/// answers <see cref="DependencyProperty.UnsetValue"/> for every button that is not the one being checked, which is what stops
/// WPF from clearing the shared property as each button in the group is un-checked.</para>
/// </summary>
public sealed class MaterialCategoryFilterConverter : IValueConverter
{
    public static MaterialCategoryFilterConverter Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is MaterialCategoryFilter filter &&
        parameter is string name &&
        Enum.TryParse<MaterialCategoryFilter>(name, ignoreCase: true, out var expected) &&
        filter == expected;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        // Only the button being checked writes back. Answering UnsetValue for the un-checked ones is what keeps the group's
        // binding stable.
        if (value is not true) return DependencyProperty.UnsetValue;
        if (parameter is string name && Enum.TryParse<MaterialCategoryFilter>(name, ignoreCase: true, out var expected))
            return expected;

        return DependencyProperty.UnsetValue;
    }
}

/// <summary>
/// Visible when a count is zero, collapsed otherwise.
///
/// The empty-state message has to appear when the list is empty and vanish when it fills. Doing that with a count converter
/// rather than a bound boolean keeps the view model from carrying a property that exists only for the view.
/// </summary>
public sealed class ZeroToVisibleConverter : IValueConverter
{
    public static ZeroToVisibleConverter Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int count && count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException("The empty-state converter is one-way.");
}

/// <summary>
/// Visible when true, collapsed when false — or the reverse when the parameter is "Invert".
///
/// WPF's built-in <see cref="BooleanToVisibilityConverter"/> cannot invert, and "show this panel when there is no result" is
/// half the empty states in a workspace. This exists so that a value-to-visibility binding never needs a second property on the
/// view model purely to be negated.
/// </summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public static BoolToVisibilityConverter Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var flag = value is true;
        if (parameter is string text && text.Equals("Invert", StringComparison.OrdinalIgnoreCase)) flag = !flag;

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException("Visibility is one-way.");
}
