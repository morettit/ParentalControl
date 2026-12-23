using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace ParentalControl.UI.Avalonia.Desktop;

// Linux and macOS never restart an interface as root: what needs an administrator goes through
// the elevated CLI, which asks for the authentication itself (M19).
public sealed class AvaloniaDesktopSession : IDesktopSession
{
    public bool IsElevated => Environment.IsPrivilegedProcess;

    public bool RestartAsAdministrator(string language, string theme)
    {
        return false;
    }

    // xdg-open on Linux and open on macOS, through the launcher of Avalonia: the interface, and so
    // the browser, runs as the user.
    public async Task<bool> OpenInBrowserAsync(Uri address)
    {
        var window = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        return window is not null && await window.Launcher.LaunchUriAsync(address);
    }

    public void Shutdown()
    {
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
