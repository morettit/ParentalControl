using System.IO;
using ParentalControl.Management;

namespace ParentalControl.UI.WPF.Desktop;

// Wires the view model to the real computer: the settings next to the application, the
// protection CLI, WPF dialogs and the current Windows session.
public static class DesktopComposition
{
    public static MainViewModelServices CreateServices(string? language, string? theme, bool followWindowsTheme)
    {
        return new MainViewModelServices
        {
            ResolveSettingsPath = () => InstallationPaths.ResolveSettingsPath(AppContext.BaseDirectory),
            OpenDefaultSettings = ShippedSettings.Open,
            // Only the CLI may be scheduled: never fall back to the UI executable itself.
            TaskScheduler = new TaskSchedulerService(
                Path.Combine(AppContext.BaseDirectory, TaskSchedulerService.CliExecutableName)),
            Dialogs = new WpfUserDialogs(),
            Session = new WindowsDesktopSession(),
            Accounts = new WindowsUserAccounts(),
            Preferences = new UserPreferences(UserPreferences.DefaultPath),
            Theme = new WindowsThemeService(followWindowsTheme),
            StartupLanguage = language,
            StartupTheme = theme
        };
    }
}