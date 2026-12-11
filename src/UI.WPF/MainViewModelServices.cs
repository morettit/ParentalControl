using System.IO;
using ParentalControl.Configuration;
using ParentalControl.Management;

namespace ParentalControl.UI.WPF;

// Everything the view model needs from the outside world. The application wires the real
// implementations (see Desktop/DesktopComposition.cs); tests replace each of them, so no test
// opens a dialog, starts an elevated process or touches the installed protection.
public sealed class MainViewModelServices
{
    public required Func<string> ResolveSettingsPath { get; init; }

    // The settings shipped with the interface, built into it: predefined categories that an
    // older installed settings file does not list yet are offered from here.
    public Func<Stream?> OpenDefaultSettings { get; init; } = () => null;

    public required ITaskSchedulerService TaskScheduler { get; init; }

    public required IUserDialogs Dialogs { get; init; }

    public required IDesktopSession Session { get; init; }

    public required IUserAccounts Accounts { get; init; }

    public required UserPreferences Preferences { get; init; }

    public required IThemeService Theme { get; init; }

    public IDnsProbe DnsProbe { get; init; } = new DnsProbe();

    // Language requested on the command line, used when restarting as administrator.
    public string? StartupLanguage { get; init; }

    // Theme requested on the command line, as for the language.
    public string? StartupTheme { get; init; }

    public Func<string, bool> CanModifySettings { get; init; } = InstallationPaths.CanModifySettings;

    public Func<TrackingOptions, ITrackingMaintenanceService> CreateMaintenance { get; init; } =
        options => new TrackingMaintenanceService(options);

    public Func<TrackingOptions, ITrackingQueryService> CreateHistory { get; init; } =
        options => new TrackingQueryService(options);

    public Func<DateTimeOffset> UtcNow { get; init; } = () => DateTimeOffset.UtcNow;

    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;
}
