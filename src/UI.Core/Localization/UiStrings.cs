using System.Globalization;
using System.Text.Json;
using ParentalControl.Management;

namespace ParentalControl.UI.Localization;

public static class UiStrings
{
    private static readonly Dictionary<string, Dictionary<string, string>>
        Translations = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, LanguageDefinition>
        LanguageDefinitions = new(StringComparer.OrdinalIgnoreCase);

    private static readonly LanguageDefinition[] BuiltInLanguages =
    [
        new("it-IT", "Italiano", "it.png"),
        new("en-GB", "English", "gb.png"),
        new("es-ES", "Español", "es.png"),
        new("fr-FR", "Français", "fr.png")
    ];

    // Codes changed by an update. The settings and preferences of older versions, which
    // updates never overwrite, keep using the previous code.
    private static readonly Dictionary<string, string> RenamedCultures =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["en-US"] = "en-GB"
        };

    static UiStrings()
    {
        LoadConfiguration();
    }

    public sealed record LanguageDefinition(
        string Culture,
        string Name,
        string Flag)
    {
        // Screen readers read the selected entry of a ComboBox through ToString().
        public override string ToString() => Name;
    }

    // Each interface publishes the texts as resources of its own framework, WPF or Avalonia, so
    // that its XAML reaches them through DynamicResource.
    public static Action<IReadOnlyDictionary<string, string>>? Publisher { get; set; }

    // The system whose variants of the texts apply: null on Windows, whose texts have no suffix.
    public static string? CurrentSystem { get; } =
        OperatingSystem.IsLinux() ? "linux" : OperatingSystem.IsMacOS() ? "macos" : null;

    public static IReadOnlyCollection<string> SupportedCultures =>
        LanguageDefinitions.Keys.ToArray();

    public static LanguageDefinition? GetLanguageDefinition(string? culture)
    {
        var normalized = NormalizeCulture(culture);
        return LanguageDefinitions.GetValueOrDefault(normalized);
    }

    public static string NormalizeCulture(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture))
        {
            return "it-IT";
        }
        var requested = culture.Trim();
        if (!LanguageDefinitions.ContainsKey(requested)
            && RenamedCultures.TryGetValue(requested, out var renamed))
        {
            requested = renamed;
        }
        return SupportedCultures.FirstOrDefault(
            supported => supported.Equals(requested, StringComparison.OrdinalIgnoreCase))
            ?? "it-IT";
    }

    // A language that a list saved by an older version names with a code changed since then
    // takes the current code and flag, unless the list also names the current code.
    public static IReadOnlyList<LanguageDefinition> MigrateRenamedCultures(
        IReadOnlyList<LanguageDefinition> configured)
    {
        var listed = configured
            .Select(definition => definition.Culture)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return configured
            .Select(definition =>
                RenamedCultures.TryGetValue(definition.Culture, out var current)
                && !listed.Contains(current)
                    ? BuiltInLanguages.First(language => language.Culture == current)
                    : definition)
            .ToArray();
    }

    public static void Apply(string culture)
    {
        var normalized = NormalizeCulture(culture);
        UseCulture(normalized);
        Publisher?.Invoke(Translations.GetValueOrDefault(normalized, Translations["it-IT"]));
    }

    // Sets only the culture of the current flow, used to format texts and dates; Apply also
    // updates the texts shown through DynamicResource.
    public static void UseCulture(string culture)
    {
        var cultureInfo = CultureInfo.GetCultureInfo(NormalizeCulture(culture));
        CultureInfo.CurrentCulture = cultureInfo;
        CultureInfo.CurrentUICulture = cultureInfo;
    }

    public static string Get(string key)
    {
        var culture = NormalizeCulture(CultureInfo.CurrentUICulture.Name);
        var translations = Translations.GetValueOrDefault(culture)
                           ?? Translations["it-IT"];
        return translations.TryGetValue(key, out var value)
            ? value
            : key;
    }

    private static void LoadConfiguration()
    {
        AddDefaultLanguages();
        LoadAppSettings();
        LoadLocaleFiles();
        // Guarantees a usable dictionary even when the Locales folder was not deployed.
        Translations.TryAdd("it-IT", CreateItalianFallback());
    }

    private static void AddDefaultLanguages()
    {
        foreach (var definition in BuiltInLanguages)
        {
            LanguageDefinitions[definition.Culture] = definition;
        }
    }

    private static void LoadAppSettings()
    {
        var path = InstallationPaths.ResolveSettingsPath(AppContext.BaseDirectory);
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            if (!root.TryGetProperty("ParentalControl", out var parental)
                || !parental.TryGetProperty("Ui", out var ui)
                || !ui.TryGetProperty("Languages", out var languages))
            {
                return;
            }

            var configured = new Dictionary<string, LanguageDefinition>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var language in languages.EnumerateArray())
            {
                var culture = language.GetProperty("Culture").GetString();
                var name = language.TryGetProperty("Name", out var nameElement)
                    ? nameElement.GetString()
                    : null;
                var flag = language.TryGetProperty("Flag", out var flagElement)
                    ? flagElement.GetString()
                    : null;
                if (!string.IsNullOrWhiteSpace(culture)
                    && !string.IsNullOrWhiteSpace(name))
                {
                    configured[culture] = new LanguageDefinition(
                        culture,
                        name,
                        string.IsNullOrWhiteSpace(flag)
                            ? "global.png"
                            : flag);
                }
            }

            if (configured.Count > 0)
            {
                LanguageDefinitions.Clear();
                foreach (var definition in MigrateRenamedCultures(configured.Values.ToArray()))
                {
                    LanguageDefinitions[definition.Culture] = definition;
                }
            }
        }
        catch (JsonException)
        {
            // Invalid optional language configuration: keep compiled defaults.
        }
    }

    private static void LoadLocaleFiles()
    {
        var localesDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Localization",
            "Locales");
        if (!Directory.Exists(localesDirectory))
        {
            return;
        }

        foreach (var culture in LanguageDefinitions.Keys.ToArray())
        {
            var path = Path.Combine(localesDirectory, $"{culture}.json");
            if (!File.Exists(path))
            {
                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                var values = new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase);
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.String)
                    {
                        values[property.Name] =
                            property.Value.GetString() ?? "";
                    }
                }

                var existing = LanguageDefinitions.GetValueOrDefault(culture);
                var localeName = values.TryGetValue("Name", out var configuredName)
                    ? configuredName
                    : existing?.Name;
                var localeFlag = values.TryGetValue("Flag", out var configuredFlag)
                    ? configuredFlag
                    : existing?.Flag;
                if (!string.IsNullOrWhiteSpace(localeName))
                {
                    LanguageDefinitions[culture] = new LanguageDefinition(
                        culture,
                        localeName,
                        string.IsNullOrWhiteSpace(localeFlag)
                            ? "global.png"
                            : localeFlag);
                }

                values.Remove("Name");
                values.Remove("Flag");
                ApplySystemVariants(values, CurrentSystem);
                Translations[culture] = values;
            }
            catch (JsonException)
            {
                // Invalid optional locale: fall back to the Italian locale.
            }
        }
    }

    // A text that names something of Windows has variants for the other systems: "<key>@linux"
    // and "<key>@macos" replace it on their system, "<key>@unix" on both, the specific one first.
    // The variants then leave the dictionary, so the interfaces see only the keys they use.
    public static void ApplySystemVariants(Dictionary<string, string> texts, string? system)
    {
        var variants = texts.Keys.Where(key => key.Contains(VariantSeparator)).ToArray();
        foreach (var suffix in system is null ? [] : new[] { "unix", system })
        {
            foreach (var key in variants.Where(key => key.EndsWith(VariantSeparator + suffix, StringComparison.OrdinalIgnoreCase)))
            {
                texts[key[..key.LastIndexOf(VariantSeparator)]] = texts[key];
            }
        }
        foreach (var key in variants)
        {
            texts.Remove(key);
        }
    }

    private const char VariantSeparator = '@';

    private static Dictionary<string, string> CreateItalianFallback()
    {
        return new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase)
        {
            ["AppTitle"] = "ParentalControl",
            ["Refresh"] = "Aggiorna",
            ["Language"] = "Lingua",
            ["Ready"] = "Pronto",
            ["ToVerify"] = "Da verificare",
            ["Navigation"] = "Navigazione"
        };
    }
}
