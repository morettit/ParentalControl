using System.Windows;
using Microsoft.Win32;

namespace ParentalControl.UI.WPF.Desktop;

// Reads the app mode of the Windows colour settings and recolours the interface by replacing
// its theme dictionary: the styles reach the colours through DynamicResource.
public sealed class WindowsThemeService : IThemeService
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private readonly bool _followWindows;

    // The documentation screenshots must not depend on the computer that captures them: without
    // following Windows, its theme counts as the light one.
    public WindowsThemeService(bool followWindows)
    {
        _followWindows = followWindows;
        if (followWindows)
        {
            // Raised on the thread that subscribes, the interface one.
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }
    }

    public event EventHandler? SystemThemeChanged;

    public bool IsSystemDark
    {
        get
        {
            if (!_followWindows)
            {
                return false;
            }
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            // Windows versions without a dark mode have no value: they are light.
            return key?.GetValue("AppsUseLightTheme") is int useLightTheme && useLightTheme == 0;
        }
    }

    public void Apply(AppTheme theme)
    {
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var replacement = new ResourceDictionary
        {
            Source = new Uri($"Themes/{theme}.xaml", UriKind.Relative)
        };
        var current = dictionaries.FirstOrDefault(dictionary =>
            dictionary.Source?.OriginalString.Contains("Themes/", StringComparison.OrdinalIgnoreCase) == true);
        if (current is null)
        {
            dictionaries.Insert(0, replacement);
        }
        else
        {
            dictionaries[dictionaries.IndexOf(current)] = replacement;
        }
        foreach (Window window in Application.Current.Windows)
        {
            WindowTitleBar.Apply(window);
        }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        // Windows reports a change of app mode as a general preference change.
        if (e.Category == UserPreferenceCategory.General)
        {
            SystemThemeChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
