using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ParentalControl.UI.Avalonia.Desktop;
using ParentalControl.UI.Localization;
using static ParentalControl.UI.StartupOptions;

namespace ParentalControl.UI.Avalonia;

public sealed class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // The texts reach the XAML as resources of the application, through DynamicResource.
        UiStrings.Publisher = strings =>
        {
            foreach (var (key, value) in strings)
            {
                Resources[key] = value;
            }
        };
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? [];
            var viewModel = new MainViewModel(DesktopComposition.CreateServices(
                ReadOption(args, "--ui-language"),
                ReadOption(args, "--ui-theme"),
                followSystemTheme: true));
            desktop.MainWindow = new MainWindow(viewModel);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
