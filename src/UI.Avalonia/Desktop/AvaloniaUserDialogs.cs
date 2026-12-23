using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI.Avalonia.Desktop;

// The confirmations are windows of the interface; files and folders are chosen with the
// dialogs of the system, through the storage provider of the main window.
public sealed class AvaloniaUserDialogs : IUserDialogs
{
    private static Window? Owner =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { IsVisible: true } window }
            ? window
            : null;

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText)
    {
        return await ShowAsync(title, message, confirmText, null, destructive: true) == ConfirmationResult.Confirm;
    }

    public async Task<SaveChangesChoice> AskToSaveChangesAsync(string title, string message)
    {
        return await ShowAsync(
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

    public async Task<string?> ChooseSaveFileAsync(
        string title,
        string filter,
        string fileName,
        string? initialDirectory,
        bool confirmOverwrite)
    {
        if (Owner?.StorageProvider is not { CanSave: true } storage)
        {
            return null;
        }

        var types = ParseFilter(filter);
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = fileName,
            DefaultExtension = Path.GetExtension(fileName).TrimStart('.'),
            FileTypeChoices = types,
            SuggestedFileType = types.Count > 0 ? types[0] : null,
            ShowOverwritePrompt = confirmOverwrite,
            SuggestedStartLocation = await FolderAsync(storage, initialDirectory)
        });
        return file?.TryGetLocalPath();
    }

    public async Task<string?> ChooseFolderAsync(string title, string? initialDirectory)
    {
        if (Owner?.StorageProvider is not { CanPickFolder: true } storage)
        {
            return null;
        }

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = await FolderAsync(storage, initialDirectory)
        });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task ShowDetailsAsync(string message, string details)
    {
        if (Owner is { } owner)
        {
            await new DetailsDialog(message, details) { RequestedThemeVariant = owner.RequestedThemeVariant }
                .ShowDialog(owner);
        }
    }

    // The filters of the texts follow the syntax of Windows: "Name|*.ext;*.other|Name|*.*".
    public static IReadOnlyList<FilePickerFileType> ParseFilter(string filter)
    {
        var parts = filter.Split('|');
        var types = new List<FilePickerFileType>();
        for (var index = 0; index + 1 < parts.Length; index += 2)
        {
            types.Add(new FilePickerFileType(parts[index])
            {
                Patterns = parts[index + 1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            });
        }
        return types;
    }

    private static async Task<IStorageFolder?> FolderAsync(IStorageProvider storage, string? directory)
    {
        return directory is not null && Directory.Exists(directory)
            ? await storage.TryGetFolderFromPathAsync(directory)
            : null;
    }

    private static async Task<ConfirmationResult> ShowAsync(
        string title,
        string message,
        string confirmText,
        string? secondaryText,
        bool destructive)
    {
        var owner = Owner;
        if (owner is null)
        {
            return ConfirmationResult.Cancel;
        }

        var dialog = new ConfirmationDialog(
            title,
            message,
            confirmText,
            secondaryText,
            UiStrings.Get("Cancel"),
            destructive)
        {
            RequestedThemeVariant = owner.RequestedThemeVariant
        };
        return await dialog.ShowDialog<ConfirmationResult>(owner);
    }
}
