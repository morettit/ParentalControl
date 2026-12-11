using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Markup;
using System.Windows.Threading;
using ParentalControl.UI.WPF.Desktop;

namespace ParentalControl.UI.WPF;

// Window glue only: every decision lives in MainViewModel.
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        WindowTitleBar.Follow(this);
        _viewModel = viewModel;
        DataContext = viewModel;
        ApplyLanguage();
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.FocusRequested += OnFocusRequested;
        Loaded += OnLoaded;
    }

    public void ScrollToMaintenance()
    {
        MaintenanceSection.BringIntoView();
    }

    public void ScrollToBrowserLock()
    {
        // With the end of the users panel, so that the last line does not touch the window edge.
        BrowserLockSection.BringIntoView(new Rect(
            new Size(BrowserLockSection.ActualWidth, BrowserLockSection.ActualHeight + 24)));
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_viewModel.ConfirmPendingChanges())
        {
            e.Cancel = true;
        }
        base.OnClosing(e);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.InitializeAsync();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName == nameof(MainViewModel.SelectedLanguage))
        {
            ApplyLanguage();
        }
        if (e.PropertyName == nameof(MainViewModel.StatusText))
        {
            // Screen readers announce the new message without moving the focus.
            var peer = UIElementAutomationPeer.FromElement(StatusMessage)
                       ?? UIElementAutomationPeer.CreatePeerForElement(StatusMessage);
            peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    // Dates and numbers shown by the bindings follow the interface language.
    private void ApplyLanguage()
    {
        Language = XmlLanguage.GetLanguage(_viewModel.SelectedLanguage);
    }

    private void OnFocusRequested(object? sender, string elementName)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            if (FindName(elementName) is FrameworkElement element)
            {
                element.BringIntoView();
                element.Focus();
            }
        });
    }
}