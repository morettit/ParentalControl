using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ParentalControl.UI.WPF.Desktop;

// Windows draws the title bar itself: with the dark theme it is asked for its dark version.
public static class WindowTitleBar
{
    // DWMWA_USE_IMMERSIVE_DARK_MODE, and its number before Windows 10 version 20H1.
    private const int UseImmersiveDarkMode = 20;
    private const int UseImmersiveDarkModeBefore20H1 = 19;

    // Applies the theme as soon as the window has its handle.
    public static void Follow(Window window)
    {
        window.SourceInitialized += (_, _) => Apply(window);
    }

    public static void Apply(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }
        var dark = Application.Current?.TryFindResource("IsDarkTheme") is true ? 1 : 0;
        if (DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
        {
            DwmSetWindowAttribute(handle, UseImmersiveDarkModeBefore20H1, ref dark, sizeof(int));
        }
    }

    [DllImport("dwmapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
