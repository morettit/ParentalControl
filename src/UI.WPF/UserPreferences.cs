using System.IO;
using System.Text.Json;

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
        try
        {
            if (!File.Exists(Path))
            {
                return null;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(Path));
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("Language", out var language) &&
                   language.ValueKind == JsonValueKind.String
                ? language.GetString()
                : null;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public void SaveLanguage(string culture)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var temporaryPath = Path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(new { Language = culture }));
        File.Move(temporaryPath, Path, overwrite: true);
    }
}
