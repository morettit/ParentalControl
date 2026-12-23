using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Logging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ParentalControl.UI;
using ParentalControl.UI.Avalonia;
using ParentalControl.UI.Avalonia.Desktop;
using ParentalControl.UI.Localization;

namespace ParentalControl.Tests.Avalonia;

// The window of Avalonia on the view model, drawn without a screen: every page in both themes,
// what screen readers read, the languages and the focus that leads to a field to correct.
public sealed class InterfaceTests
{
    private static readonly int[] Pages =
        [(int)AppPage.Overview, (int)AppPage.Protection, (int)AppPage.History, (int)AppPage.Settings];

    [Fact]
    public Task EveryPage_IsDrawnInBothThemesWithoutBindingErrors()
    {
        return HeadlessSession.RunAsync(() =>
        {
            using var log = BindingLog.Capture();
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                foreach (var page in Pages)
                {
                    using var harness = new ViewModelHarness();
                    var window = Show(harness, page);
                    window.RequestedThemeVariant = theme;
                    Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();

                    using var frame = window.CaptureRenderedFrame();
                    Assert.Equal(new PixelSize(1180, 760), frame!.PixelSize);
                    Assert.Equal(theme, window.ActualThemeVariant);
                    window.Close();
                }
            }
            Assert.True(log.Messages.Count == 0, string.Join(Environment.NewLine, log.Messages.Distinct()));
        });
    }

    // Every control that takes the focus has a name, and the entries of the lists read their
    // text rather than the name of a class.
    [Fact]
    public Task FocusableControls_HaveNamesForScreenReaders()
    {
        return HeadlessSession.RunAsync(() =>
        {
            var problems = new List<string>();
            foreach (var page in Pages)
            {
                using var harness = new ViewModelHarness();
                var window = Show(harness, page);
                foreach (var peer in Peers(ControlAutomationPeer.CreatePeerForElement(window)).Where(peer => peer.IsKeyboardFocusable()))
                {
                    var name = peer.GetName();
                    if (string.IsNullOrWhiteSpace(name) || name.StartsWith("ParentalControl.", StringComparison.Ordinal))
                    {
                        problems.Add($"page {page}: {peer.GetClassName()} \"{name}\"");
                    }
                }
                window.Close();
            }
            Assert.Empty(problems);
        });
    }

    // The texts reach the window as resources of the application: choosing a language rewrites
    // the open window, as in WPF.
    [Fact]
    public Task ChoosingALanguage_RewritesTheOpenWindow()
    {
        return HeadlessSession.RunAsync(() =>
        {
            using var harness = new ViewModelHarness();
            var viewModel = harness.Create();
            var window = new MainWindow(viewModel);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var overview = window.GetVisualDescendants().OfType<ListBoxItem>().First();
            Assert.Equal("Panoramica", NameOf(overview));

            viewModel.SelectedLanguage = "en-GB";
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("Overview", NameOf(overview));
            window.Close();
        });
    }

    // A field to correct is shown and focused, whatever page and section hold it.
    [Theory]
    [InlineData(nameof(MainViewModel.RefreshIntervalText), "1", "RefreshIntervalTextBox")]
    [InlineData(nameof(MainViewModel.UpstreamDns), "not an address", "UpstreamDnsBox")]
    [InlineData(nameof(MainViewModel.BackupCountText), "0", "BackupCountTextBox")]
    public Task AFieldToCorrect_TakesTheFocus(string property, string value, string element)
    {
        return HeadlessSession.RunAsync(async () =>
        {
            using var harness = new ViewModelHarness();
            var viewModel = harness.Create();
            var window = new MainWindow(viewModel);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            typeof(MainViewModel).GetProperty(property)!.SetValue(viewModel, value);

            await viewModel.SaveSettingsCommand.ExecuteAsync();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(element, (window.FocusManager?.GetFocusedElement() as Control)?.Name);
            window.Close();
        });
    }

    // Enter never deletes anything by accident: a destructive confirmation keeps the focus on
    // Cancel; any other on the confirmation itself.
    [Theory]
    [InlineData(true, "CancelButton")]
    [InlineData(false, "ConfirmButton")]
    public Task Confirmations_FocusTheSafeAnswer(bool destructive, string focused)
    {
        return HeadlessSession.RunAsync(() =>
        {
            var dialog = new ConfirmationDialog("Title", "Message", "Delete", null, "Cancel", destructive);
            dialog.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(focused, (dialog.FocusManager?.GetFocusedElement() as Control)?.Name);
            Assert.True(dialog.FindControl<Button>(focused)!.IsDefault);
            Assert.False(dialog.FindControl<Button>("SecondaryButton")!.IsVisible);
            dialog.Close();
        });
    }

    // The sample data of the screenshots, on the given page.
    private static MainWindow Show(ViewModelHarness harness, int page)
    {
        var viewModel = harness.Create();
        viewModel.EnterCaptureMode(
            page,
            expandAdvanced: page == (int)AppPage.Settings,
            withPendingChange: page == (int)AppPage.Protection);
        var window = new MainWindow(viewModel);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static IEnumerable<AutomationPeer> Peers(AutomationPeer peer)
    {
        yield return peer;
        foreach (var child in peer.GetChildren().SelectMany(Peers))
        {
            yield return child;
        }
    }

    private static string NameOf(Control control)
    {
        return ControlAutomationPeer.CreatePeerForElement(control).GetName();
    }

    // The warnings of the bindings, which fail without an exception.
    private sealed class BindingLog : ILogSink, IDisposable
    {
        private readonly ILogSink? _previous = Logger.Sink;

        public List<string> Messages { get; } = [];

        public static BindingLog Capture()
        {
            var log = new BindingLog();
            Logger.Sink = log;
            return log;
        }

        public bool IsEnabled(LogEventLevel level, string area)
        {
            return level >= LogEventLevel.Warning && area == LogArea.Binding;
        }

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate)
        {
            Messages.Add($"{source}: {messageTemplate}");
        }

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            Messages.Add($"{source}: {messageTemplate} [{string.Join(", ", propertyValues)}]");
        }

        public void Dispose()
        {
            Logger.Sink = _previous;
        }
    }
}
