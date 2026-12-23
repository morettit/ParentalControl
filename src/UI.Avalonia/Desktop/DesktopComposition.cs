using ParentalControl.Management;

namespace ParentalControl.UI.Avalonia.Desktop;

// Wires the view model to the real computer: the settings next to the application, the
// protection CLI started with the rights of an administrator, the dialogs of Avalonia and the
// accounts of the system. On Linux and macOS the installed settings and the history belong to
// root: saving them and maintaining the history go through the elevated CLI.
public static class DesktopComposition
{
    public static MainViewModelServices CreateServices(string? language, string? theme, bool followSystemTheme)
    {
        // Only the CLI may run elevated: never the interface itself.
        var cli = Path.Combine(AppContext.BaseDirectory, InstallationLayout.Current.CliExecutableName);
        var macOS = OperatingSystem.IsMacOS();
        IElevatedCli? elevated = OperatingSystem.IsWindows()
            ? null
            : new UnixElevatedCli(cli, SystemCommandRunner.Instance, macOS);
        return new MainViewModelServices
        {
            ResolveSettingsPath = () => InstallationPaths.ResolveSettingsPath(AppContext.BaseDirectory),
            OpenDefaultSettings = ShippedSettings.Open,
            TaskScheduler = CreateInstaller(cli, elevated, macOS),
            Dialogs = new AvaloniaUserDialogs(),
            Session = new AvaloniaDesktopSession(),
            Accounts = CreateAccounts(macOS),
            Preferences = new UserPreferences(UserPreferences.DefaultPath),
            Theme = new AvaloniaThemeService(followSystemTheme),
            StartupLanguage = language,
            StartupTheme = theme,
            SettingsWriter = elevated is null
                ? DirectSettingsWriter.Instance
                : new UnixSettingsWriter(new ElevatedSettingsWriter(elevated), InstallationPaths.CanModifySettings),
            CreateMaintenance = elevated is null
                ? options => new TrackingMaintenanceService(options)
                : _ => new ElevatedMaintenanceService(elevated)
        };
    }

    private static ITaskSchedulerService CreateInstaller(string cli, IElevatedCli? elevated, bool macOS)
    {
        // Windows ships the WPF interface: this one runs there only while it is developed.
        if (OperatingSystem.IsWindows())
        {
            return new TaskSchedulerService(cli);
        }
        return new UnixProtectionInstaller(elevated!, SystemCommandRunner.Instance, macOS);
    }

    private static IUserAccounts CreateAccounts(bool macOS)
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsCurrentAccount();
        }
        return new UnixUserAccounts(SystemCommandRunner.Instance, macOS, Environment.UserName);
    }
}
