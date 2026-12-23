using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Logging;
using Avalonia.Media;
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
    [
        (int)AppPage.Overview, (int)AppPage.Protection, (int)AppPage.Users, (int)AppPage.History,
        (int)AppPage.Settings
    ];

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

    // The title bar names the application, as in WPF; screen readers announce the question.
    [Fact]
    public Task Confirmations_NameTheApplicationAndAnnounceTheQuestion()
    {
        return HeadlessSession.RunAsync(() =>
        {
            var dialog = new ConfirmationDialog("Disattivare la protezione?", "Message", "Disattiva", null, "Annulla", true);
            dialog.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(UiStrings.Get("AppTitle"), dialog.Title);
            Assert.Equal("Disattivare la protezione?", NameOf(dialog));
            Assert.Equal("Disattivare la protezione?", dialog.FindControl<TextBlock>("TitleText")!.Text);
            dialog.Close();
        });
    }

    // The original text of an error, to select and copy: Enter and Esc close the dialog.
    [Fact]
    public Task Details_ShowTheOriginalTextOfTheError()
    {
        return HeadlessSession.RunAsync(() =>
        {
            var dialog = new DetailsDialog("La protezione non è stata attivata.", "Exit code: 1\n\nThe filter did not answer.");
            dialog.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(UiStrings.Get("AppTitle"), dialog.Title);
            Assert.Equal(UiStrings.Get("DetailsTitle"), NameOf(dialog));
            var details = dialog.FindControl<TextBox>("DetailsBox")!;
            Assert.True(details.IsReadOnly);
            Assert.Equal("Exit code: 1\n\nThe filter did not answer.", details.Text);
            var close = dialog.FindControl<Button>("CloseButton")!;
            Assert.True(close.IsDefault && close.IsCancel);
            Assert.Equal("CloseButton", (dialog.FocusManager?.GetFocusedElement() as Control)?.Name);
            dialog.Close();
        });
    }

    // On a laptop at 125% the window may be as small as its minimum: the pages scroll, and the bars
    // at the bottom, with Save and apply, stay inside it.
    [Fact]
    public Task AtTheMinimumSize_TheBarsStayInTheWindow()
    {
        return HeadlessSession.RunAsync(() =>
        {
            using var harness = new ViewModelHarness();
            var window = Show(harness, (int)AppPage.Protection);
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            Dispatcher.UIThread.RunJobs();

            var save = window.GetVisualDescendants().OfType<Button>()
                .Single(button => ReferenceEquals(button.Command, ((MainViewModel)window.DataContext!).SaveSettingsCommand) &&
                                  button.IsEffectivelyVisible);
            var status = window.FindControl<TextBlock>("StatusMessage")!;
            foreach (var control in new Control[] { save, status })
            {
                var bottom = control.TranslatePoint(new Point(0, control.Bounds.Height), window)!.Value.Y;
                Assert.InRange(bottom, 0, window.ClientSize.Height);
            }
            window.Close();
        });
    }

    // While the CLI turns the protection on, the state panel shows a wait instead of its actions.
    [Fact]
    public Task ChangingTheProtection_ShowsAWaitInTheStatePanel()
    {
        return HeadlessSession.RunAsync(async () =>
        {
            using var harness = new ViewModelHarness();
            var viewModel = harness.Create();
            var window = new MainWindow(viewModel);
            window.Show();
            await viewModel.InitializeAsync();
            Dispatcher.UIThread.RunJobs();
            var progress = window.GetVisualDescendants().OfType<ProgressBar>().Single();
            var activate = window.GetVisualDescendants().OfType<Button>()
                .Single(button => ReferenceEquals(button.Command, viewModel.ActivateProtectionCommand));
            Assert.False(progress.IsVisible);
            Assert.True(activate.IsVisible);
            var during = (Progress: false, Activate: true);
            harness.Scheduler.OnInstall = () =>
            {
                Dispatcher.UIThread.RunJobs();
                during = (progress.IsVisible && progress.IsIndeterminate, activate.IsVisible);
            };

            await viewModel.ActivateProtectionCommand.ExecuteAsync();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal((true, false), during);
            Assert.False(progress.IsVisible);
            window.Close();
        });
    }

    // The calendars and the menus of Fluent draw with the colours of the themes.
    [Fact]
    public Task FluentPalettes_TakeTheColoursOfTheThemes()
    {
        return HeadlessSession.RunAsync(() =>
        {
            var application = global::Avalonia.Application.Current!;
            var fluent = application.Styles.OfType<global::Avalonia.Themes.Fluent.FluentTheme>().Single();
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                Assert.True(application.TryGetResource("AccentBrush", variant, out var accent));
                Assert.True(application.TryGetResource("ErrorBrush", variant, out var error));
                Assert.Equal(((ISolidColorBrush)accent!).Color, fluent.Palettes[variant].Accent);
                Assert.Equal(((ISolidColorBrush)error!).Color, fluent.Palettes[variant].ErrorText);
            }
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
