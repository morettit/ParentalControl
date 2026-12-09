namespace ParentalControl.Management;

public static class InstallationPaths
{
    public const string SettingsFileName = "appsettings.json";

    // The installer copies the application here and restricts writes to administrators.
    public static string ProtectedDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "ParentalControl");

    // Once the protection is installed the service reads the protected copy, so the UI must
    // edit that file wherever the UI itself was started from.
    public static string ResolveSettingsPath(
        string applicationDirectory,
        string? protectedDirectory = null)
    {
        var installed = Path.Combine(
            protectedDirectory ?? ProtectedDirectory,
            SettingsFileName);
        return File.Exists(installed)
            ? installed
            : Path.Combine(applicationDirectory, SettingsFileName);
    }
}
