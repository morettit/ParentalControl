namespace ParentalControl.Configuration;

// Defaults of the paths that depend on the operating system. A value written in appsettings.json
// always wins, so the installations of earlier versions keep their paths.
public static class PlatformDefaults
{
    public const string LinuxDataRoot = "/var/lib/parentalcontrol";
    public const string MacOSDataRoot = "/Library/Application Support/ParentalControl";

    public static string DataRoot { get; } = OperatingSystem.IsLinux()
        ? LinuxDataRoot
        : OperatingSystem.IsMacOS()
            ? MacOSDataRoot
            : WindowsDataRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));

    public static string DatabasePath { get; } = Path.Combine(DataRoot, "data", "tracking.db");

    public static string BackupDirectory { get; } = Path.Combine(DataRoot, "backups");

    public static string WindowsDataRoot(string commonApplicationData)
    {
        return Path.Combine(commonApplicationData, "ParentalControl");
    }
}
