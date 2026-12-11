using System.Globalization;
using System.IO;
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
            "en-GB" => "🇬🇧",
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
        if (fileName.StartsWith("pack://", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith("file://", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return fileName;
        }

        if (Path.IsPathFullyQualified(fileName))
        {
            return File.Exists(fileName)
                ? new Uri(fileName).AbsoluteUri
                : $"pack://application:,,,/Assets/Flags/global.png";
        }

        var localPath = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, fileName));
        if (File.Exists(localPath))
        {
            return new Uri(localPath).AbsoluteUri;
        }

        var assetsPath = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "Assets", "Flags", fileName));
        if (File.Exists(assetsPath))
        {
            return new Uri(assetsPath).AbsoluteUri;
        }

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
