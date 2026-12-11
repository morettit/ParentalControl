using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Windows;

namespace ParentalControl.UI.WPF.Desktop;

public sealed class WindowsDesktopSession : IDesktopSession
{
    private const int ErrorCancelled = 1223;

    public bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public bool RestartAsAdministrator(string language, string theme)
    {
        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("The path of the running application is unknown.");
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = executable,
                Arguments = $"--ui-language {language} --ui-theme {theme}",
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = true,
                Verb = "runas"
            });
            return true;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorCancelled)
        {
            // The user declined the UAC prompt.
            return false;
        }
    }

    public void Shutdown()
    {
        Application.Current?.Shutdown();
    }
}