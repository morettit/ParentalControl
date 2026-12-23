using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Markup;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI.WPF.Desktop;

// The original text of an error, which the message bar names only: to read, select and copy, for
// whoever helps the family.
public partial class DetailsDialog : Window
{
    private readonly string _copiedText;

    public DetailsDialog(string message, string details)
    {
        InitializeComponent();
        WindowTitleBar.Follow(this);
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentUICulture.IetfLanguageTag);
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
        Loaded += (_, _) => CloseButton.Focus();
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_copiedText);
            CopyButton.Content = UiStrings.Get("DetailsCopied");
        }
        catch (COMException)
        {
            // Another program holds the clipboard: the text can still be selected and copied.
        }
    }
}
