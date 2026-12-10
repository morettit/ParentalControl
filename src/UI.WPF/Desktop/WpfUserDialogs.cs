using System.IO;
using System.Windows;
using Microsoft.Win32;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF.Desktop;

public sealed class WpfUserDialogs : IUserDialogs
{
    private static Window? Owner =>
        Application.Current?.MainWindow is { IsLoaded: true } window ? window : null;

    public bool Confirm(string title, string message, string confirmText)
    {
        return Show(title, message, confirmText, null, destructive: true) == ConfirmationResult.Confirm;
    }

    public SaveChangesChoice AskToSaveChanges(string title, string message)
    {
        return Show(
                title,
                message,
                UiStrings.Get("SaveChoice"),
                UiStrings.Get("DontSaveChoice"),
                destructive: false) switch
            {
                ConfirmationResult.Confirm => SaveChangesChoice.Save,
                ConfirmationResult.Secondary => SaveChangesChoice.Discard,
                _ => SaveChangesChoice.Cancel
            };
    }

    public string? ChooseSaveFile(
        string title,
        string filter,
        string fileName,
        string? initialDirectory,
        bool confirmOverwrite)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FileName = fileName,
            OverwritePrompt = confirmOverwrite,
            AddExtension = true
        };
        if (initialDirectory is not null && Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }
        return ShowCommonDialog(dialog) ? dialog.FileName : null;
    }

    public string? ChooseFolder(string title, string? initialDirectory)
    {
        var dialog = new OpenFolderDialog { Title = title };
        if (initialDirectory is not null && Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }
        return ShowCommonDialog(dialog) ? dialog.FolderName : null;
    }

    private static bool ShowCommonDialog(CommonDialog dialog)
    {
        var owner = Owner;
        return (owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true;
    }

    private static ConfirmationResult Show(
        string title,
        string message,
        string confirmText,
        string? secondaryText,
        bool destructive)
    {
        var dialog = new ConfirmationDialog(
            title,
            message,
            confirmText,
            secondaryText,
            UiStrings.Get("Cancel"),
            destructive)
        {
            Owner = Owner
        };
        dialog.ShowDialog();
        return dialog.Result;
    }
}