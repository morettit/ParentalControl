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
    private bool _closeConfirmed;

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
        Closing += OnClosing;
    }

    public void ScrollToMaintenance()
    {
        MaintenanceSection.BringIntoView();
    }

    // On a laptop at 125 or 150% the usual size is taller than the screen: the bars at the bottom
    // would start out of sight. The screenshots keep the usual size.
    public void FitToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        Width = Math.Max(MinWidth, Math.Min(Width, area.Width));
        Height = Math.Max(MinHeight, Math.Min(Height, area.Height));
    }

    // Unsaved changes are saved or discarded first. Windows saves them at once, so the answer is
    // ready before the window closes; a save that is still running keeps it open until done.
    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closeConfirmed)
        {
            return;
        }

        var confirmation = _viewModel.ConfirmPendingChangesAsync();
        if (confirmation.IsCompleted)
        {
            e.Cancel = !await confirmation;
            return;
        }

        e.Cancel = true;
        if (await confirmation)
        {
            _closeConfirmed = true;
            Close();
        }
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