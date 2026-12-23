using Avalonia;
using Avalonia.Media;

namespace ParentalControl.UI.Avalonia;

internal static class Program
{
    // Inter, built into the program, everywhere: Segoe UI exists only on Windows.
    public const string FontFamily = "fonts:Inter#Inter";

    [STAThread]
    public static int Main(string[] args)
    {
        return Capture.IsRequested(args)
            ? Capture.Run(args)
            : BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // X11 or XWayland on Linux, without UseWayland: the Wayland backend exposes nothing to the
    // screen readers (AvaloniaUI/Avalonia#22696). On macOS the items that Avalonia adds to the
    // application menu, in English, give way to those of Desktop/MacApplicationMenu.cs.
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = FontFamily })
            .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true })
            .LogToTrace();
    }
}
