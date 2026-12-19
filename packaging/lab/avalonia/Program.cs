using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;

namespace PcLab.Panoramica;

// Phase F0.4 prototype. Modes:
//   (none)                               the real window
//   --snapshot <file.png> [delay ms]     the real window renders itself to a file, then closes
//   --capture <directory>                headless images of every theme, language and state
//   --accessibility [language]           the automation tree that screen readers receive
internal static class Program
{
    private const string InterFamily = "fonts:Inter#Inter";

    [STAThread]
    public static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        switch (args)
        {
            case ["--capture", var directory, ..]:
                return Capture(directory);
            case ["--accessibility", .. var rest]:
                return DumpAccessibility(rest.FirstOrDefault() ?? Texts.DefaultLanguage);
            case ["--snapshot", var file, .. var rest]:
                return Snapshot(file, rest.Length > 0 ? int.Parse(rest[0]) : 2500, args);
            default:
                return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = InterFamily })
            .LogToTrace();

    private static void SetupHeadless() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = InterFamily })
            .SetupWithoutStarting();

    private static MainWindow ShowWindow(OverviewSample sample, ThemeVariant? theme = null)
    {
        var window = new MainWindow { DataContext = new OverviewViewModel(sample), Width = 1180, Height = 760 };
        if (theme is not null)
        {
            window.RequestedThemeVariant = theme;
        }
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Save(MainWindow window, string directory, string name)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame();
        var path = Path.Combine(directory, $"panoramica-{name}.png");
        frame!.Save(path, PngBitmapEncoderOptions.Default);
        Console.WriteLine($"captured {path} ({frame.PixelSize.Width}x{frame.PixelSize.Height}), theme {window.ActualThemeVariant}");
    }

    private static int Capture(string directory)
    {
        Directory.CreateDirectory(directory);
        SetupHeadless();
        (string Name, ThemeVariant Theme, string Language, OverviewSample Sample)[] cases =
        [
            ("light-it-protected", ThemeVariant.Light, "it-IT", OverviewSample.Protected),
            ("dark-it-protected", ThemeVariant.Dark, "it-IT", OverviewSample.Protected),
            ("light-it-not-installed", ThemeVariant.Light, "it-IT", OverviewSample.NotInstalled),
            ("dark-it-unreachable", ThemeVariant.Dark, "it-IT", OverviewSample.Unreachable),
            ("light-en-protected", ThemeVariant.Light, "en-GB", OverviewSample.Protected),
            ("dark-fr-not-installed", ThemeVariant.Dark, "fr-FR", OverviewSample.NotInstalled)
        ];
        foreach (var (name, theme, language, sample) in cases)
        {
            Texts.Load(language);
            var window = ShowWindow(sample, theme);
            Save(window, directory, name);
            window.Close();
        }

        // The theme setting of the interface: the open window follows the application from light to dark.
        Texts.Load(Texts.DefaultLanguage);
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        var live = ShowWindow(OverviewSample.Protected);
        Application.Current.RequestedThemeVariant = ThemeVariant.Dark;
        Save(live, directory, "live-switch-to-dark");
        live.Close();
        return 0;
    }

    private static int DumpAccessibility(string language)
    {
        SetupHeadless();
        Texts.Load(language);
        var window = ShowWindow(OverviewSample.NotInstalled);
        var focusable = 0;
        var unnamed = new List<string>();
        void Print(AutomationPeer peer, int depth)
        {
            var type = peer.GetAutomationControlType();
            var name = peer.GetName();
            var isFocusable = peer.IsKeyboardFocusable();
            focusable += isFocusable ? 1 : 0;
            if (isFocusable && string.IsNullOrWhiteSpace(name))
            {
                unnamed.Add(type.ToString());
            }
            Console.WriteLine($"{new string(' ', depth * 2)}{type} \"{name}\"{(isFocusable ? " [focusable]" : "")}");
            foreach (var child in peer.GetChildren())
            {
                Print(child, depth + 1);
            }
        }
        Print(ControlAutomationPeer.CreatePeerForElement(window), 0);
        Console.WriteLine($"focusable elements: {focusable}; focusable without a name: {unnamed.Count} {string.Join(", ", unnamed)}");
        window.Close();
        return unnamed.Count == 0 ? 0 : 1;
    }

    private static int Snapshot(string file, int delay, string[] args)
    {
        var builder = BuildAvaloniaApp();
        builder.AfterSetup(_ => Dispatcher.UIThread.Post(async () =>
        {
            await Task.Delay(delay);
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } window } lifetime)
            {
                return;
            }
            var scale = window.RenderScaling;
            var size = new PixelSize((int)(window.Bounds.Width * scale), (int)(window.Bounds.Height * scale));
            using (var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale)))
            {
                bitmap.Render(window);
                bitmap.Save(file, PngBitmapEncoderOptions.Default);
            }
            Console.WriteLine($"snapshot {file} ({size.Width}x{size.Height}, scale {scale}) on {window.PlatformImpl?.GetType().Name}");
            lifetime.Shutdown();
        }));
        return builder.StartWithClassicDesktopLifetime(args);
    }
}
