using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Markup;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI.WPF.Desktop;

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
    public ConfirmationDialog(
        string title,
        string message,
        string confirmText,
        string? secondaryText,
        string cancelText,
        bool destructive)
    {
        InitializeComponent();
        WindowTitleBar.Follow(this);
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentUICulture.IetfLanguageTag);
        // The title bar names the application, as Windows asks of dialogs; the question is the
        // heading, and the name that screen readers announce when the dialog opens.
        Title = UiStrings.Get("AppTitle");
        AutomationProperties.SetName(this, title);
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmText;
        ConfirmButton.Style = (Style)FindResource(destructive ? "DangerButton" : "PrimaryButton");
        CancelButton.Content = cancelText;
        if (secondaryText is not null)
        {
            SecondaryButton.Content = secondaryText;
            SecondaryButton.Visibility = Visibility.Visible;
        }

        var defaultButton = destructive ? CancelButton : ConfirmButton;
        defaultButton.IsDefault = true;
        Loaded += (_, _) => defaultButton.Focus();
    }

    public ConfirmationResult Result { get; private set; } = ConfirmationResult.Cancel;

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        Result = ConfirmationResult.Confirm;
        DialogResult = true;
    }

    private void Secondary_Click(object sender, RoutedEventArgs e)
    {
        Result = ConfirmationResult.Secondary;
        DialogResult = true;
    }
}