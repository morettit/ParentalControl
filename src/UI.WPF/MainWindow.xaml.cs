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
            radio.Tag is not string indexText ||
            !int.TryParse(indexText, out var index))
        {
            return;
        }

        if (MainTabs is not null)
        {
            MainTabs.SelectedIndex = index;
        }
    }
}
