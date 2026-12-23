using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI.Avalonia;

// The languages of the interface for the language menu: each entry reads aloud as its name, and
// shows its flag as WPF does.
public static class Languages
{
    private const string Assets = "avares://ParentalControl.UI/Assets/Flags/";
    private static readonly Dictionary<string, Bitmap> Flags = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<UiStrings.LanguageDefinition> All { get; } =
        [.. MainViewModel.AvailableLanguages
            .Select(UiStrings.GetLanguageDefinition)
            .OfType<UiStrings.LanguageDefinition>()];

    public static IValueConverter Flag { get; } =
        new FuncValueConverter<string?, Bitmap?>(LoadFlag);

    // A flag of the program by its file name, or a file that the settings name by its full path;
    // the globe otherwise.
    private static Bitmap? LoadFlag(string? flag)
    {
        var name = string.IsNullOrWhiteSpace(flag) ? "global.png" : flag;
        if (Flags.TryGetValue(name, out var known))
        {
            return known;
        }

        Bitmap? bitmap = null;
        if (Path.IsPathFullyQualified(name) && File.Exists(name))
        {
            bitmap = new Bitmap(name);
        }
        else
        {
            var asset = new Uri(Assets + Path.GetFileName(name));
            bitmap = new Bitmap(AssetLoader.Exists(asset)
                ? AssetLoader.Open(asset)
                : AssetLoader.Open(new Uri(Assets + "global.png")));
        }
        Flags[name] = bitmap;
        return bitmap;
    }
}
