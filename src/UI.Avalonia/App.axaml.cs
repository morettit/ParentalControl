using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using ParentalControl.UI.Avalonia.Desktop;
using ParentalControl.UI.Localization;
using static ParentalControl.UI.StartupOptions;

namespace ParentalControl.UI.Avalonia;

public sealed class App : Application
{
    private MacApplicationMenu? _macMenu;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        UseThemeColoursInFluent();
        // The texts reach the XAML as resources of the application, through DynamicResource.
        UiStrings.Publisher = strings =>
        {
            foreach (var (key, value) in strings)
            {
                Resources[key] = value;
            }
            if (OperatingSystem.IsMacOS())
            {
                _macMenu?.UpdateTexts();
            }
        };
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (OperatingSystem.IsMacOS())
            {
                _macMenu = new MacApplicationMenu(this);
            }
            var args = desktop.Args ?? [];
            var viewModel = new MainViewModel(DesktopComposition.CreateServices(
                ReadOption(args, "--ui-language"),
                ReadOption(args, "--ui-theme"),
                followSystemTheme: true));
            var window = new MainWindow(viewModel);
            window.FitToScreen();
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }

    // The controls that keep the look of Fluent, such as the calendars and the menus, take the
    // accent, the background and the error colour of the themes: a colour lives in Themes.axaml alone.
    private void UseThemeColoursInFluent()
    {
        var fluent = Styles.OfType<FluentTheme>().Single();
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            fluent.Palettes[variant] = new ColorPaletteResources
            {
                Accent = ThemeColour("AccentBrush", variant),
                RegionColor = ThemeColour("CanvasBrush", variant),
                ErrorText = ThemeColour("ErrorBrush", variant)
            };
        }
    }

    private Color ThemeColour(string key, ThemeVariant variant)
    {
        return TryGetResource(key, variant, out var value) && value is ISolidColorBrush brush
            ? brush.Color
            : throw new InvalidOperationException($"Themes.axaml has no {key} for the {variant} theme.");
    }
}
