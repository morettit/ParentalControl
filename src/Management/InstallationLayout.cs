using ParentalControl.Configuration;

namespace ParentalControl.Management;

// Where the application, its settings and its data live on each operating system.
public sealed record InstallationLayout(
    string ApplicationDirectory,
    string SettingsDirectory,
    string StateDirectory,
    string DataDirectory,
    string BackupDirectory,
    string CacheDirectory,
    string HostsPath,
    string CliExecutableName,
    string? InterfaceExecutableName)
{
    // The native libraries that a release of Linux or macOS keeps next to its single-file
    // executable, such as SQLite for the history; on Windows they are inside the executable.
    public string? NativeLibraryPattern { get; init; }

    // The Filesystem Hierarchy Standard: programs in /opt, settings in /etc, data in /var/lib,
    // downloads that can be fetched again in /var/cache.
    public static InstallationLayout Linux { get; } = new(
        "/opt/parentalcontrol",
        "/etc/parentalcontrol",
        PlatformDefaults.LinuxDataRoot,
        PlatformDefaults.LinuxDataRoot + "/data",
        PlatformDefaults.LinuxDataRoot + "/backups",
        "/var/cache/parentalcontrol/lists",
        "/etc/hosts",
        "ParentalControl",
        "ParentalControl.UI")
    {
        NativeLibraryPattern = "lib*.so"
    };

    // The interface is an application bundle in /Applications: only the CLI is installed here.
    // The downloaded lists stay in the folder of the protection, as on Windows: administrators
    // can write to /Library/Caches, root alone to this folder.
    public static InstallationLayout MacOS { get; } = new(
        PlatformDefaults.MacOSDataRoot,
        PlatformDefaults.MacOSDataRoot,
        PlatformDefaults.MacOSDataRoot,
        PlatformDefaults.MacOSDataRoot + "/data",
        PlatformDefaults.MacOSDataRoot + "/backups",
        PlatformDefaults.MacOSDataRoot + "/lists",
        "/etc/hosts",
        "ParentalControl",
        null)
    {
        NativeLibraryPattern = "lib*.dylib"
    };

    public static InstallationLayout Current { get; } = ForCurrentOS();

    public static InstallationLayout ForCurrentOS()
    {
        if (OperatingSystem.IsLinux())
        {
            return Linux;
        }

        return OperatingSystem.IsMacOS()
            ? MacOS
            : ForWindows(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.SystemDirectory);
    }

    // Program Files holds the application and its settings, ProgramData the history and the
    // downloaded lists.
    public static InstallationLayout ForWindows(
        string programFiles,
        string commonApplicationData,
        string systemDirectory)
    {
        var programs = Path.Combine(programFiles, "ParentalControl");
        var data = PlatformDefaults.WindowsDataRoot(commonApplicationData);
        return new InstallationLayout(
            programs,
            programs,
            programs,
            Path.Combine(data, "data"),
            Path.Combine(data, "backups"),
            Path.Combine(data, "lists"),
            Path.Combine(systemDirectory, "drivers", "etc", "hosts"),
            "ParentalControl.exe",
            "ParentalControl.UI.WPF.exe");
    }
}