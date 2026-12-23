using System.ComponentModel;
using System.Diagnostics;
using System.IO;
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

    // Explorer hands the address to the browser of the signed-in user: a browser started directly
    // by an interface restarted as administrator would run with its rights.
    public Task<bool> OpenInBrowserAsync(Uri address)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                ArgumentList = { address.AbsoluteUri },
                UseShellExecute = false
            });
            return Task.FromResult(process is not null);
        }
        catch (Win32Exception)
        {
            return Task.FromResult(false);
        }
    }

    public void Shutdown()
    {
        Application.Current?.Shutdown();
    }
}