using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI.Avalonia.Desktop;

// The original text of an error, which the message bar names only: to read, select and copy, for
// whoever helps the family.
public partial class DetailsDialog : Window
{
    private readonly string _copiedText = "";

    // For the designer of the XAML only.
    public DetailsDialog()
    {
        InitializeComponent();
    }

    public DetailsDialog(string message, string details)
    {
        InitializeComponent();
        Title = UiStrings.Get("AppTitle");
        AutomationProperties.SetName(this, UiStrings.Get("DetailsTitle"));
        TitleText.Text = UiStrings.Get("DetailsTitle");
        DescriptionText.Text = UiStrings.Get("DetailsDescription");
        DetailsBox.Text = details;
        AutomationProperties.SetName(DetailsBox, UiStrings.Get("DetailsTitle"));
        CopyButton.Content = UiStrings.Get("CopyDetails");
        CloseButton.Content = UiStrings.Get("Close");
        // The message tells what failed: together with the details, the copy explains itself.
        _copiedText = message + Environment.NewLine + Environment.NewLine + details;
        Opened += (_, _) => CloseButton.Focus();
    }

    private async void Copy_Click(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(_copiedText);
            CopyButton.Content = UiStrings.Get("DetailsCopied");
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedWindowPeer(this);
}
