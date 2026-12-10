using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ParentalControl.UI.WPF;

// Binds a navigation radio button, or the visibility of a page, to the selected page index.
public sealed class PageIndexConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var selected = value is int index && TryGetPage(parameter, out var page) && index == page;
        if (targetType == typeof(Visibility))
        {
            return selected ? Visibility.Visible : Visibility.Collapsed;
        }
        return selected;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // Unchecking a button never selects a page: the newly checked one does.
        return value is true && TryGetPage(parameter, out var page)
            ? page
            : Binding.DoNothing;
    }

    private static bool TryGetPage(object? parameter, out int page)
    {
        page = -1;
        return parameter is string text &&
               int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out page);
    }
}

// Shows an element when the bound value is set: true, a non-empty text or collection, or any
// other object. The "Invert" parameter shows it in the opposite case.
public sealed class VisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var visible = value switch
        {
            null => false,
            bool flag => flag,
            string text => text.Length > 0,
            int number => number > 0,
            ICollection collection => collection.Count > 0,
            _ => true
        };
        if (parameter is string mode &&
            mode.Equals("Invert", StringComparison.OrdinalIgnoreCase))
        {
            visible = !visible;
        }
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
