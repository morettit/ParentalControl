using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Styling;

namespace ParentalControl.UI.Avalonia.Desktop;

// Reads the light or dark style of the system and recolours the interface by choosing the
// variant of the theme dictionaries: the styles reach the colours through DynamicResource.
public sealed class AvaloniaThemeService : IThemeService
{
    private readonly bool _followSystem;
    private IPlatformSettings? _platformSettings;

    // The documentation screenshots must not depend on the computer that captures them: without
    // following the system, its style counts as the light one.
    public AvaloniaThemeService(bool followSystem)
    {
        _followSystem = followSystem;
        if (followSystem && Application.Current?.PlatformSettings is { } settings)
        {
            _platformSettings = settings;
            settings.ColorValuesChanged += OnColorValuesChanged;
        }
    }

    public event EventHandler? SystemThemeChanged;

    public bool IsSystemDark =>
        _followSystem &&
        _platformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark;

    // Each window keeps the variant it was given, so they all change with the application.
    public void Apply(AppTheme theme)
    {
        var variant = theme == AppTheme.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        if (Application.Current is not { } application)
        {
            return;
        }
        application.RequestedThemeVariant = variant;
        if (application.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            foreach (var window in desktop.Windows)
            {
                window.RequestedThemeVariant = variant;
            }
        }
    }

    private void OnColorValuesChanged(object? sender, PlatformColorValues e)
    {
        SystemThemeChanged?.Invoke(this, EventArgs.Empty);
    }
}
