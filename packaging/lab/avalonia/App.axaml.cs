using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace PcLab.Panoramica;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Texts.Load(Texts.DefaultLanguage);
            desktop.MainWindow = new MainWindow { DataContext = new OverviewViewModel(OverviewSample.Protected) };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
