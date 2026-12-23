using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ParentalControl.UI.Avalonia.Desktop;

public enum ConfirmationResult
{
    Cancel,
    Confirm,
    Secondary
}

// A question with lasting consequences. Destructive actions keep the focus on Cancel, so
// pressing Enter never deletes anything by accident.
public partial class ConfirmationDialog : Window
{
    // For the designer of the XAML only.
    public ConfirmationDialog()
    {
        InitializeComponent();
    }

    public ConfirmationDialog(
        string title,
        string message,
        string confirmText,
        string? secondaryText,
        string cancelText,
        bool destructive)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmText;
        ConfirmButton.Classes.Add(destructive ? "danger" : "primary");
        CancelButton.Content = cancelText;
        if (secondaryText is not null)
        {
            SecondaryButton.Content = secondaryText;
            SecondaryButton.IsVisible = true;
        }

        var defaultButton = destructive ? CancelButton : ConfirmButton;
        defaultButton.IsDefault = true;
        Opened += (_, _) => defaultButton.Focus();
    }

    private void Confirm_Click(object? sender, RoutedEventArgs e)
    {
        Close(ConfirmationResult.Confirm);
    }

    private void Secondary_Click(object? sender, RoutedEventArgs e)
    {
        Close(ConfirmationResult.Secondary);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close(ConfirmationResult.Cancel);
    }
}
