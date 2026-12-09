using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using Microsoft.Extensions.Configuration;
using ParentalControl.Configuration;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF;

public partial class App : Application
{
    public static string ResolveCaptureTab(string? tab)
    {
        return tab?.ToLowerInvariant() switch
        {
            "protezione" => "protezione",
            "impostazioni" => "impostazioni",
            "database" => "database",
            "cronologia" => "cronologia",
            _ => "dashboard"
        };
    }

    public static int ResolveCaptureTabIndex(string? tab)
    {
        return tab?.ToLowerInvariant() switch
        {
            "protezione" => 1,
            "impostazioni" => 2,
            "database" => 3,
            "cronologia" => 4,
            _ => 0
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var language = "it-IT";
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (File.Exists(path))
        {
            var builder = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false);
            var options = builder.Build()
                .GetSection(ProtectionOptions.SectionName)
                .Get<ProtectionOptions>();
            language = options?.Ui.Language ?? language;
        }
        UiStrings.Apply(language);
        var args = Environment.GetCommandLineArgs();
        var captureIndex = Array.FindIndex(
            args,
            argument => argument.Equals(
                "--capture-ui",
                StringComparison.OrdinalIgnoreCase));

        var window = new MainWindow();
        if (captureIndex >= 0)
        {
            var outputIndex = Array.FindIndex(
                args,
                argument => argument.Equals(
                    "--capture-output",
                    StringComparison.OrdinalIgnoreCase));
            var outputPath = outputIndex >= 0 && outputIndex + 1 < args.Length
                ? args[outputIndex + 1]
                : Path.Combine(
                    AppContext.BaseDirectory,
                    "ui-main.png");

            window.Show();
            window.UpdateLayout();
            var tabIndex = Array.FindIndex(
                args,
                argument => argument.Equals(
                    "--capture-tab",
                    StringComparison.OrdinalIgnoreCase));
            if (tabIndex >= 0 && tabIndex + 1 < args.Length)
            {
                window.MainTabs.SelectedIndex =
                    args[tabIndex + 1].ToLowerInvariant() switch
                    {
                        "protezione" => 1,
                        "impostazioni" => 2,
                        "database" => 3,
                        "cronologia" => 4,
                        _ => 0
                    };
            }
            if (window.DataContext is MainViewModel viewModel)
            {
                var tab = tabIndex >= 0 && tabIndex + 1 < args.Length
                    ? args[tabIndex + 1]
                    : "dashboard";
                viewModel.SetCaptureState(tab);
            }
            window.UpdateLayout();
            Capture(window, outputPath);
            window.Close();
            Shutdown();
            return;
        }

        window.Show();
    }

    private static void Capture(
        Window window,
        string outputPath)
    {
        Directory.CreateDirectory(
            Path.GetDirectoryName(Path.GetFullPath(outputPath))
            ?? AppContext.BaseDirectory);
        window.Height = 520;
        window.UpdateLayout();

        var bitmap = new RenderTargetBitmap(
            (int)window.ActualWidth,
            (int)window.ActualHeight,
            96,
            96,
            PixelFormats.Pbgra32);
        bitmap.Render(window);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(outputPath);
        encoder.Save(stream);
    }
}
