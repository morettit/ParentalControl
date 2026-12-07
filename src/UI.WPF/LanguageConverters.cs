using System.Globalization;
using System.Windows.Data;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF;

public sealed class LanguageFlagConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            "it-IT" => "🇮🇹",
            "en-US" => "🇺🇸",
            "es-ES" => "🇪🇸",
            "fr-FR" => "🇫🇷",
            _ => "🌐"
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public sealed class LanguageFlagSourceConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var definition = UiStrings.GetLanguageDefinition(
            value?.ToString());
        var fileName = definition?.Flag ?? "global.png";
        return fileName.StartsWith(
            "pack://",
            StringComparison.OrdinalIgnoreCase)
            ? fileName
            : $"pack://application:,,,/Assets/Flags/{fileName}";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public sealed class LanguageNameConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var definition = UiStrings.GetLanguageDefinition(
            value?.ToString());
        return definition?.Name
               ?? value?.ToString()
               ?? "";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
