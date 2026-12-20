namespace ParentalControl.Application;

// The text of --help, which names the program, the service and the settings of each system.
public static class CliHelp
{
    public static string ForCurrentOS()
    {
        if (OperatingSystem.IsWindows())
        {
            return Windows;
        }
        return OperatingSystem.IsMacOS()
            ? Unix("launchd daemon", "/Library/Application Support/ParentalControl/appsettings.json")
            : Unix("systemd service", "/etc/parentalcontrol/appsettings.json");
    }

    public const string Windows = """
        ParentalControl

        Usage:
          ParentalControl.exe --run              Run interactively or as a Windows service
          ParentalControl.exe --block-now       Apply the configured blocks once
          ParentalControl.exe --unblock-now     Remove rules and hosts entries created by this app
          ParentalControl.exe --status           Show protection and database status
          ParentalControl.exe --integrity-check  Verify tracking SQLite integrity
          ParentalControl.exe --backup-db        Create a tracking SQLite backup
          ParentalControl.exe --repair-db        Repair tracking SQLite or restore its backup
          ParentalControl.exe --reset-db --yes   Recreate tracking SQLite
          ParentalControl.exe --save-settings <file> --expected-sha256 <hash>
                                                 Replace the settings with a checked file (Admin)
          ParentalControl.exe --install-service Install as an automatic Windows service (Admin)
          ParentalControl.exe --uninstall-service
          ParentalControl.exe --install-task    Install as a task launched at Windows startup (Admin)
          ParentalControl.exe --uninstall-task

        Edit appsettings.json in the application directory (C:\Program Files\ParentalControl
        once installed) to change blocked domains: the running protection applies saved
        changes within a few seconds.
        """;

    // Linux and macOS have only the service: the task commands do the same.
    public static string Unix(string service, string installedSettings)
    {
        return $"""
            ParentalControl

            Usage:
              parentalcontrol --run              Run interactively or as a {service}
              parentalcontrol --block-now       Apply the configured blocks once
              parentalcontrol --unblock-now     Remove the hosts entries created by this app
              parentalcontrol --status           Show protection and database status
              parentalcontrol --integrity-check  Verify tracking SQLite integrity
              parentalcontrol --backup-db        Create a tracking SQLite backup
              parentalcontrol --repair-db        Repair tracking SQLite or restore its backup (root)
              parentalcontrol --reset-db --yes   Recreate tracking SQLite (root)
              parentalcontrol --save-settings <file> --expected-sha256 <hash>
                                                 Replace the settings with a checked file (root)
              parentalcontrol --install-service Install as a {service} started with the computer (root)
              parentalcontrol --uninstall-service
              parentalcontrol --install-task    The same as --install-service
              parentalcontrol --uninstall-task  The same as --uninstall-service

            Edit {installedSettings} once installed, or appsettings.json next to the program
            before, to change blocked domains: the running protection applies saved changes within
            a few seconds. The commands marked root need sudo.
            """;
    }
}
