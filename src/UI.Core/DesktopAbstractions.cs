namespace ParentalControl.UI;

public enum SaveChangesChoice
{
    Save,
    Discard,
    Cancel
}

// Dialogs shown by the view model; tests replace them with scripted answers. Asynchronous because
// the dialogs of Avalonia are; the modal dialogs of WPF answer before returning.
public interface IUserDialogs
{
    // Asks for confirmation before an action with lasting consequences.
    Task<bool> ConfirmAsync(string title, string message, string confirmText);

    Task<SaveChangesChoice> AskToSaveChangesAsync(string title, string message);

    Task<string?> ChooseSaveFileAsync(
        string title,
        string filter,
        string fileName,
        string? initialDirectory,
        bool confirmOverwrite);

    Task<string?> ChooseFolderAsync(string title, string? initialDirectory);

    // The original text of an error, to read and copy; message is what the interface said of it.
    Task ShowDetailsAsync(string message, string details);
}

// The Windows session running the interface.
public interface IDesktopSession
{
    bool IsElevated { get; }

    // Starts the interface again with administrator rights, in the same language and theme;
    // false when the user declines UAC.
    bool RestartAsAdministrator(string language, string theme);

    // Opens a page in the browser of the user, never with the rights of an administrator; false
    // when no browser opened it.
    Task<bool> OpenInBrowserAsync(Uri address);

    void Shutdown();
}

public enum AppTheme
{
    Light,
    Dark
}

// The colours of the interface, and the app mode chosen in the Windows colour settings.
public interface IThemeService
{
    // True when Windows shows apps in dark mode.
    bool IsSystemDark { get; }

    // Raised when the Windows settings change: the app mode may be one of them.
    event EventHandler? SystemThemeChanged;

    void Apply(AppTheme theme);
}

// A Windows account of this computer.
public sealed record UserAccount(string Sid, string Name);

// The accounts that can sign in to this computer, and the one running the interface.
public interface IUserAccounts
{
    UserAccount? Current { get; }

    IReadOnlyList<UserAccount> List();
}
