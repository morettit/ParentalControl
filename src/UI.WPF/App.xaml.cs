using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ParentalControl.UI.Localization;
using ParentalControl.UI.WPF.Desktop;
using static ParentalControl.UI.StartupOptions;

namespace ParentalControl.UI.WPF;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // The texts reach the XAML as resources of the application, through DynamicResource.
        UiStrings.Publisher = strings =>
        {
            foreach (var (key, value) in strings)
            {
                Resources[key] = value;
            }
        };
        var args = e.Args;
        var capture = args.Any(argument => argument.Equals("--capture-ui", StringComparison.OrdinalIgnoreCase));
        // The documentation screenshots ignore the preferences and the Windows theme of the
        // computer that captures them: they are light unless another theme is requested.
        var viewModel = new MainViewModel(DesktopComposition.CreateServices(
            ReadOption(args, "--ui-language"),
            ReadOption(args, "--ui-theme") ?? (capture ? nameof(ThemeChoice.System) : null),
            followWindowsTheme: !capture));
        var window = new MainWindow(viewModel);
        MainWindow = window;

        if (!capture)
        {
            window.Show();
            return;
        }

        // Documentation screenshots: sample data, one page, then exit.
        var tab = ResolveCaptureTab(ReadOption(args, "--capture-tab"));
        var outputPath = ReadOption(args, "--capture-output")
                         ?? Path.Combine(AppContext.BaseDirectory, "ui-main.png");
        viewModel.EnterCaptureMode(
            ResolveCaptureTabIndex(tab),
            expandAdvanced: tab == "impostazioni",
            withPendingChange: tab == "protezione");
        window.Show();
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            if (tab == "manutenzione")
            {
                window.ScrollToMaintenance();
            }
            else if (tab == "utenti")
            {
                window.ScrollToBrowserLock();
            }
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
            {
                Capture(window, outputPath);
                window.Close();
                Shutdown();
            });
        });
    }

    private static void Capture(Window window, string outputPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        var content = (FrameworkElement)window.Content;
        content.UpdateLayout();

        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(content.ActualWidth),
            (int)Math.Ceiling(content.ActualHeight),
            96,
            96,
            PixelFormats.Pbgra32);
        bitmap.Render(content);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(outputPath);
        encoder.Save(stream);
    }
}