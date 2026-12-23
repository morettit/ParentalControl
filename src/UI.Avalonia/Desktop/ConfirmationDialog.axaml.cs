using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ParentalControl.UI.Localization;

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
        // The title bar names the application, as WPF does; the question is the heading, and the
        // name that screen readers announce when the dialog opens.
        Title = UiStrings.Get("AppTitle");
        AutomationProperties.SetName(this, title);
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

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedWindowPeer(this);

    private void Secondary_Click(object? sender, RoutedEventArgs e)
    {
        Close(ConfirmationResult.Secondary);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close(ConfirmationResult.Cancel);
    }
}
