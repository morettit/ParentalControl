using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace ParentalControl.UI.Avalonia;

// Window glue only: every decision lives in MainViewModel.
public partial class MainWindow : Window
{
    // The title bar that GNOME or macOS draws above the content, at most.
    private const double TitleBarAllowance = 40;

    private readonly MainViewModel? _viewModel;
    private bool _closeConfirmed;

    // For the designer of the XAML only.
    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(MainViewModel viewModel)
    {
        // Before the controls exist: their bindings to the window find the view model at once.
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        // The theme applied before the window existed, as the window keeps its own once set.
        RequestedThemeVariant = Application.Current?.RequestedThemeVariant;
        viewModel.FocusRequested += OnFocusRequested;
        Opened += OnOpened;
        Closing += OnClosing;
    }

    public void ScrollToMaintenance()
    {
        MaintenanceSection.BringIntoView();
    }

    // On a laptop at 125 or 150% the usual size is taller than the screen: the bars at the bottom
    // would start out of sight. Width and Height measure the content, without the title bar of the
    // system. The screenshots and the tests keep the usual size.
    public void FitToScreen()
    {
        if ((Screens.ScreenFromWindow(this) ?? Screens.Primary) is not { } screen)
        {
            return;
        }
        var area = screen.WorkingArea.Size.ToSize(screen.Scaling);
        Width = Math.Max(MinWidth, Math.Min(Width, area.Width));
        Height = Math.Max(MinHeight, Math.Min(Height, area.Height - TitleBarAllowance));
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        await _viewModel!.InitializeAsync();
    }

    // Unsaved changes are saved or discarded first. A save that is still running, such as one
    // waiting for an administrator to authenticate, keeps the window open until it ends.
    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closeConfirmed || _viewModel is null)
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

    private void OnFocusRequested(object? sender, string elementName)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (this.FindControl<Control>(elementName) is { } element)
            {
                element.BringIntoView();
                element.Focus();
            }
        }, DispatcherPriority.Background);
    }
}
