using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ParentalControl.UI.WPF;

// Interface preferences of the current Windows user. They live in the user profile, so
// changing them never requires administrator rights and never touches the protection
// settings shared by the whole computer.
public sealed class UserPreferences(string path)
{
    public static string DefaultPath { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ParentalControl",
        "ui-preferences.json");

    public string Path { get; } = System.IO.Path.GetFullPath(path);

    public string? ReadLanguage()
    {
        return ReadText("Language");
    }

    public void SaveLanguage(string culture)
    {
        SaveText("Language", culture);
    }

    public string? ReadTheme()
    {
        return ReadText("Theme");
    }

    public void SaveTheme(string theme)
    {
        SaveText("Theme", theme);
    }

    private string? ReadText(string name)
    {
        return ReadAll()?[name] is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;
    }

    // Each preference is saved on its own: the others in the file are kept.
    private void SaveText(string name, string value)
    {
        var preferences = ReadAll() ?? new JsonObject();
        preferences[name] = value;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var temporaryPath = Path + ".tmp";
        File.WriteAllText(temporaryPath, preferences.ToJsonString());
        File.Move(temporaryPath, Path, overwrite: true);
    }

    // Null when the file is missing, unreadable or not a JSON object. Duplicate names count as
    // damage: a JSON object would otherwise reject them only when first read.
    private JsonObject? ReadAll()
    {
        try
        {
            return File.Exists(Path)
                ? JsonNode.Parse(
                    File.ReadAllText(Path),
                    documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject
                : null;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
