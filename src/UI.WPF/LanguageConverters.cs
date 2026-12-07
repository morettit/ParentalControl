using System.Globalization;
using System.Windows.Data;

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
        var fileName = value switch
        {
            "it-IT" => "it.png",
            "en-US" => "us.png",
            "es-ES" => "es.png",
            "fr-FR" => "fr.png",
            _ => "global.png"
        };
        return $"pack://application:,,,/Assets/Flags/{fileName}";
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
        return value switch
        {
            "it-IT" => "Italiano",
            "en-US" => "English",
            "es-ES" => "Español",
            "fr-FR" => "Français",
            _ => value?.ToString() ?? ""
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
