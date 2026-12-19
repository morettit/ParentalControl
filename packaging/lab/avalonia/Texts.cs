using System.Globalization;
using System.Text.Json;
using Avalonia;

namespace PcLab.Panoramica;

// Screen readers read the selected item of a ComboBox through ToString(): Orca said
// "LanguageOption { Code = it-IT, Name = Italiano }" before this override.
public sealed record LanguageOption(string Code, string Name)
{
    public override string ToString() => Name;
}

// The texts of the real interface (Locales/<language>.json), published as application resources so
// that the XAML reaches them through DynamicResource, as UiStrings does for WPF.
public static class Texts
{
    public const string DefaultLanguage = "it-IT";
    private static readonly string[] Codes = ["it-IT", "en-GB", "es-ES", "fr-FR"];
    private static Dictionary<string, string> _strings = [];

    public static string Language { get; private set; } = DefaultLanguage;

    public static IReadOnlyList<LanguageOption> Languages { get; } =
        [.. Codes.Select(code => new LanguageOption(code, Read(code).GetValueOrDefault("Name", code)))];

    public static event Action? Changed;

    public static void Load(string language)
    {
        _strings = Read(language);
        Language = language;
        if (Application.Current is { } application)
        {
            foreach (var (key, value) in _strings)
            {
                application.Resources[key] = value;
            }
        }
        Changed?.Invoke();
    }

    public static string Get(string key) => _strings.TryGetValue(key, out var value) ? value : key;

    public static string Format(string key, params object[] arguments) =>
        string.Format(CultureInfo.GetCultureInfo(Language), Get(key), arguments);

    private static Dictionary<string, string> Read(string language)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Locales", language + ".json");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [];
    }
}
