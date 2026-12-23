using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ParentalControl.UI.Avalonia.Desktop;
using static ParentalControl.UI.StartupOptions;

namespace ParentalControl.UI.Avalonia;

// The documentation screenshots, drawn without a screen by Avalonia.Headless with Skia: the same
// options and sample data as the WPF interface, so that any computer, a Linux runner of the CI
// included, captures the same images.
internal static class Capture
{
    public static bool IsRequested(IReadOnlyList<string> args)
    {
        return args.Any(argument => argument.Equals("--capture-ui", StringComparison.OrdinalIgnoreCase));
    }

    public static int Run(IReadOnlyList<string> args)
    {
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = Program.FontFamily })
            .SetupWithoutStarting();

        var tab = ResolveCaptureTab(ReadOption(args, "--capture-tab"));
        var outputPath = ReadOption(args, "--capture-output")
                         ?? Path.Combine(AppContext.BaseDirectory, "ui-main.png");
        // The screenshots ignore the style of the computer that captures them: they are light
        // unless another theme is requested.
        var viewModel = new MainViewModel(DesktopComposition.CreateServices(
            ReadOption(args, "--ui-language"),
            ReadOption(args, "--ui-theme") ?? nameof(ThemeChoice.System),
            followSystemTheme: false));
        viewModel.EnterCaptureMode(
            ResolveCaptureTabIndex(tab),
            expandAdvanced: tab == "impostazioni",
            withPendingChange: tab == "protezione");

        var window = new MainWindow(viewModel);
        // Grey edges on the letters, as in the screenshots of WPF: coloured ones would show
        // wherever the image is scaled.
        TextOptions.SetTextRenderingMode(window, TextRenderingMode.Antialias);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        if (tab == "manutenzione")
        {
            window.ScrollToMaintenance();
        }
        else if (tab == "utenti")
        {
            window.ScrollToBrowserLock();
        }
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();

        using var frame = window.CaptureRenderedFrame()
                          ?? throw new InvalidOperationException("The window was not drawn.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        frame.Save(outputPath, PngBitmapEncoderOptions.Default);
        window.Close();
        return 0;
    }
}
