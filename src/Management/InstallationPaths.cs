namespace ParentalControl.Management;

public static class InstallationPaths
{
    public const string SettingsFileName = "appsettings.json";

    // Written by the service next to the settings it reads, so the UI can tell when saved
    // settings have been applied and when the block lists were last updated.
    public const string StatusFileName = "status.json";

    public const string ServiceName = "ParentalControl";
    public const string TaskName = "ParentalControl Startup";

    // The installer copies the application here and restricts writes to administrators.
    public static string ProtectedDirectory => InstallationLayout.Current.ApplicationDirectory;

    // Linux file systems tell upper from lower case; Windows and macOS (APFS by default) do not.
    public static StringComparison PathComparison { get; } =
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static bool IsSamePath(string first, string second)
    {
        return string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(first)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)),
            PathComparison);
    }

    // Once the protection is installed the service reads the protected copy, so the UI must
    // edit that file wherever the UI itself was started from.
    public static string ResolveSettingsPath(
        string applicationDirectory,
        string? protectedDirectory = null)
    {
        var installed = Path.Combine(
            protectedDirectory ?? InstallationLayout.Current.SettingsDirectory,
            SettingsFileName);
        return File.Exists(installed)
            ? installed
            : Path.Combine(applicationDirectory, SettingsFileName);
    }

    // The protection reads the settings next to its program, except where the system keeps them
    // apart: the CLI installed in /opt reads the settings in /etc.
    public static string ResolveSettingsDirectory(
        string applicationDirectory,
        InstallationLayout? layout = null)
    {
        layout ??= InstallationLayout.Current;
        return IsSamePath(applicationDirectory, layout.ApplicationDirectory)
            ? layout.SettingsDirectory
            : applicationDirectory;
    }

    // The status is written next to the settings, except for the installed settings of a system
    // that keeps the data of its programs elsewhere (/var/lib on Linux).
    public static string ResolveStatusPath(string settingsPath, InstallationLayout? layout = null)
    {
        layout ??= InstallationLayout.Current;
        var directory = Path.GetDirectoryName(Path.GetFullPath(settingsPath)) ?? "";
        if (IsSamePath(directory, layout.SettingsDirectory))
        {
            directory = layout.StateDirectory;
        }
        return Path.Combine(directory, StatusFileName);
    }

    // The settings are replaced atomically through a temporary file, so saving requires
    // creating files in their directory: a probe file tells whether this user can do it.
    public static bool CanModifySettings(string settingsPath)
    {
        var fullPath = Path.GetFullPath(settingsPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(directory) ||
            !Directory.Exists(directory) ||
            (File.Exists(fullPath) &&
             File.GetAttributes(fullPath).HasFlag(FileAttributes.ReadOnly)))
        {
            return false;
        }

        try
        {
            using var probe = new FileStream(
                Path.Combine(directory, $".write-test-{Guid.NewGuid():N}.tmp"),
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                1,
                FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception exception) when (
            exception is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}