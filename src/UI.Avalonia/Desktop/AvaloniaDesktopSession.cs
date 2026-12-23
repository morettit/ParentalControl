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

    public void Shutdown()
    {
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
