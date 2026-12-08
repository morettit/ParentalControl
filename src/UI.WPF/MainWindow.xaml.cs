using System.Windows;
using System.Windows.Controls;

namespace ParentalControl.UI.WPF;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }

    private void Navigation_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton radio ||
            !TryGetNavigationIndex(radio.Tag, out var index))
        {
            return;
        }

        if (MainTabs is not null)
        {
            MainTabs.SelectedIndex = index;
        }
    }

    public static bool TryGetNavigationIndex(object? tag, out int index)
    {
        if (tag is string indexText &&
            int.TryParse(indexText, out index) &&
            index is >= 0 and <= 4)
        {
            return true;
        }

        index = -1;
        return false;
    }
}
