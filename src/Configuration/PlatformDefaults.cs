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

    // Windows and macOS point the network at 127.0.0.1, which answers DNS on port 53. Linux
    // redirects port 53 to the filter with nftables, so the filter listens on a port of its own
    // that never collides with systemd-resolved, dnsmasq or another local resolver.
    public const int LinuxDnsPort = 5300;

    public static int DnsPort { get; } = OperatingSystem.IsLinux() ? LinuxDnsPort : 53;

    public static string WindowsDataRoot(string commonApplicationData)
    {
        return Path.Combine(commonApplicationData, "ParentalControl");
    }
}
