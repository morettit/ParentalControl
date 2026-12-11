using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF;

public enum ThemeChoice
{
    System,
    Light,
    Dark
}

// The colours of the interface. Like the language, the theme is a personal preference of each
// Windows user, applied as soon as it is chosen; until one is chosen the interface follows the
// app mode of Windows, also when it changes while the window is open.
public sealed partial class MainViewModel
{
    private FilterOption _selectedTheme;
    private AppTheme? _appliedTheme;

    public ObservableCollection<FilterOption> ThemeOptions { get; } = [];

    public FilterOption SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (value is null || value == _selectedTheme)
            {
                return;
            }
            _selectedTheme = value;
            OnPropertyChanged();
            ApplyTheme();
            SaveThemePreference(value.Key);
        }
    }

    [MemberNotNull(nameof(_selectedTheme))]
    private void InitializeTheme()
    {
        foreach (var choice in Enum.GetNames<ThemeChoice>())
        {
            ThemeOptions.Add(new FilterOption(choice, key => UiStrings.Get("Theme." + key)));
        }
        _selectedTheme = FindTheme(_services.StartupTheme)
                         ?? FindTheme(_services.Preferences.ReadTheme())
                         ?? ThemeOptions[0];
        _services.Theme.SystemThemeChanged += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    private FilterOption? FindTheme(string? key)
    {
        return ThemeOptions.FirstOrDefault(option =>
            option.Key.Equals(key?.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    // Replaces the colours only when the theme shown actually changes.
    private void ApplyTheme()
    {
        var theme = _selectedTheme.Key switch
        {
            nameof(ThemeChoice.Light) => AppTheme.Light,
            nameof(ThemeChoice.Dark) => AppTheme.Dark,
            _ => _services.Theme.IsSystemDark ? AppTheme.Dark : AppTheme.Light
        };
        if (theme == _appliedTheme)
        {
            return;
        }
        _appliedTheme = theme;
        _services.Theme.Apply(theme);
    }

    private void SaveThemePreference(string theme)
    {
        try
        {
            _services.Preferences.SaveTheme(theme);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            ShowStatus(
                $"{UiStrings.Get("ThemeNotSaved")}: {exception.Message}",
                StatusKind.Warning);
        }
    }
}
