namespace ParentalControl.UI.WPF;

public enum SaveChangesChoice
{
    Save,
    Discard,
    Cancel
}

// Dialogs shown by the view model; tests replace them with scripted answers.
public interface IUserDialogs
{
    // Asks for confirmation before an action with lasting consequences.
    bool Confirm(string title, string message, string confirmText);

    SaveChangesChoice AskToSaveChanges(string title, string message);

    string? ChooseSaveFile(
        string title,
        string filter,
        string fileName,
        string? initialDirectory,
        bool confirmOverwrite);

    string? ChooseFolder(string title, string? initialDirectory);
}

// The Windows session running the interface.
public interface IDesktopSession
{
    bool IsElevated { get; }

    // Starts the interface again with administrator rights; false when the user declines UAC.
    bool RestartAsAdministrator(string language);

    void Shutdown();
}

// A Windows account of this computer.
public sealed record UserAccount(string Sid, string Name);

// The accounts that can sign in to this computer, and the one running the interface.
public interface IUserAccounts
{
    UserAccount? Current { get; }

    IReadOnlyList<UserAccount> List();
}
