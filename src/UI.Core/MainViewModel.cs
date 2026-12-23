using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using ParentalControl.Management;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI;

public enum AppPage
{
    Overview,
    Protection,
    Users,
    History,
    Settings
}

public enum StatusKind
{
    Info,
    Success,
    Warning,
    Error
}

// Shared state of the window: navigation, language and the message bar. The settings, the
// protection state and the history live in the other parts of this class.
public sealed partial class MainViewModel : INotifyPropertyChanged
{
    private const string GuideRepository = "https://github.com/morettit/ParentalControl/blob";

    // The tag of the release that built the interface, which its guide matches; none in a build
    // of the sources, whose guide is the one of main.
    private static readonly string? ReleaseTag = typeof(MainViewModel).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == "ReleaseTag")?.Value is { Length: > 0 } tag
        ? tag
        : null;

    private readonly MainViewModelServices _services;
    private readonly IUserDialogs _dialogs;
    private readonly ITaskSchedulerService _taskScheduler;
    private string _statusText;
    private StatusKind _statusKind;
    private string? _statusDetails;
    private string _selectedLanguage;
    private int _selectedPageIndex;
    private bool _isCaptureMode;

    public MainViewModel(MainViewModelServices services)
    {
        _services = services;
        _dialogs = services.Dialogs;
        _taskScheduler = services.TaskScheduler;
        _settingsPath = Path.GetFullPath(services.ResolveSettingsPath());
        _options = TryLoadOptions(_settingsPath, out _settingsLoadError);
        _loadedSettingsStamp = ReadSettingsStamp(_settingsPath);
        _selectedLanguage = UiStrings.NormalizeCulture(
            services.StartupLanguage
            ?? services.Preferences.ReadLanguage()
            ?? _options.Ui.Language);
        UiStrings.Apply(_selectedLanguage);
        _statusText = UiStrings.Get("Ready");
        _maintenance = services.CreateMaintenance(_options.Tracking);
        _history = services.CreateHistory(_options.Tracking);

        Categories.CollectionChanged += OnCategoriesChanged;
        BlockedSites.CollectionChanged += (_, _) => OnSettingsEdited();
        _currentUserSid = services.Accounts.Current?.Sid;
        InitializeUserFilterModes();
        InitializeTheme();

        NavigateCommand = new RelayCommand(NavigateAsync);
        RefreshCurrentPageCommand = CreateCommand(RefreshCurrentPageAsync, () => !_isChangingProtection, "StatusCheckFailed");
        RefreshStatusCommand = CreateCommand(RefreshStatusAsync, () => !_isChangingProtection, "StatusCheckFailed");
        ActivateProtectionCommand = CreateCommand(ActivateProtectionAsync, () => !_isChangingProtection);
        DeactivateProtectionCommand = CreateCommand(DeactivateProtectionAsync, () => !_isChangingProtection);
        ChooseCategoriesCommand = CreateCommand(ChooseCategoriesAsync);
        BlockSiteCommand = CreateCommand(BlockSiteAsync);
        OpenHistoryCommand = CreateCommand(OpenHistoryAsync);
        ShowStatusDetailsCommand = CreateCommand(ShowStatusDetailsAsync);
        OpenGuideCommand = CreateCommand(OpenGuideAsync);
        SaveSettingsCommand = CreateCommand(
            SaveSettingsAsync,
            () => HasUnsavedChanges && !_isChangingProtection && !_isSavingSettings);
        DiscardChangesCommand = CreateCommand(
            DiscardChangesAsync,
            () => HasUnsavedChanges && !_isChangingProtection && !_isSavingSettings);
        RestartAsAdministratorCommand = CreateCommand(RestartAsAdministratorAsync, () => !_isChangingProtection);
        UseRecommendedCommand = CreateCommand(UseRecommendedAsync, () => CanEditSettings);
        AddCategoryCommand = CreateCommand(AddCategoryAsync, () => CanEditSettings);
        RemoveCategoryCommand = CreateCommand(
            RemoveCategoryAsync,
            () => CanEditSettings && SelectedCategory?.IsCustom == true);
        AddBlockedDomainCommand = CreateCommand(AddBlockedDomainAsync, () => CanEditSettings);
        RemoveBlockedDomainCommand = new RelayCommand(
            RemoveBlockedDomainAsync,
            ReportError,
            () => CanEditSettings);
        BrowseDatabaseCommand = CreateCommand(BrowseDatabaseAsync, () => CanEditSettings);
        BrowseBackupDirectoryCommand = CreateCommand(BrowseBackupDirectoryAsync, () => CanEditSettings);
        RestoreDefaultsCommand = CreateCommand(RestoreDefaultsAsync, () => CanEditSettings);
        IntegrityCommand = CreateCommand(IntegrityAsync, failureKey: "IntegrityFailed");
        BackupCommand = CreateCommand(BackupAsync, failureKey: "BackupFailed");
        RepairCommand = CreateCommand(RepairAsync, failureKey: "RepairFailed");
        ResetCommand = CreateCommand(ResetAsync, failureKey: "ResetFailed");
        RefreshHistoryCommand = CreateCommand(RefreshHistoryAsync);
        ResetHistoryFiltersCommand = CreateCommand(ResetHistoryFiltersAsync);
        PreviousHistoryPageCommand = CreateCommand(PreviousHistoryPageAsync, () => HistoryPage > 1);
        NextHistoryPageCommand = CreateCommand(NextHistoryPageAsync, () => HistoryPage < HistoryTotalPages);
        ExportHistoryCommand = CreateCommand(ExportHistoryAsync, failureKey: "ExportFailed");

        LoadSettingsIntoEditor();
        InitializeHistoryFilters();
        RefreshDatabaseInfo();
        if (_settingsLoadError is not null)
        {
            ShowStatus(ReadOnlyMessage, StatusKind.Error, _settingsLoadError);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    // Asks the window to move the keyboard focus to a named element.
    public event EventHandler<string>? FocusRequested;

    public static IReadOnlyCollection<string> AvailableLanguages =>
        UiStrings.SupportedCultures;

    public RelayCommand NavigateCommand { get; }
    public RelayCommand RefreshCurrentPageCommand { get; }
    public RelayCommand ShowStatusDetailsCommand { get; }
    public RelayCommand OpenGuideCommand { get; }

    public string StatusText => _statusText;

    public StatusKind StatusKind => _statusKind;

    // The original text of the last error, in the language of the program that wrote it: shown on
    // request, never as the message itself.
    public string? StatusDetails => _statusDetails;

    public bool HasStatusDetails => _statusDetails is not null;

    // The guide of the interface on GitHub, in the language of the interface.
    public Uri GuideUri => GuideAddress(_selectedLanguage, ReleaseTag);

    public int SelectedPageIndex
    {
        get => _selectedPageIndex;
        set
        {
            var page = Math.Clamp(value, (int)AppPage.Overview, (int)AppPage.Settings);
            if (page == _selectedPageIndex)
            {
                return;
            }
            _selectedPageIndex = page;
            OnPropertyChanged();
            if (page == (int)AppPage.History && !_historyLoaded && !_isCaptureMode)
            {
                PendingHistoryRefresh = RefreshHistoryAsync();
            }
        }
    }

    public string SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            var normalized = UiStrings.NormalizeCulture(value);
            if (_selectedLanguage == normalized)
            {
                return;
            }
            _selectedLanguage = normalized;
            UiStrings.Apply(normalized);
            SaveLanguagePreference(normalized);
            RefreshLocalizedTexts();
        }
    }

    // Called once the window is shown: the real protection state is read at start-up.
    public async Task InitializeAsync()
    {
        if (_isCaptureMode)
        {
            return;
        }
        try
        {
            await RefreshStatusCoreAsync();
        }
        catch (Exception exception)
        {
            ReportFailure(exception, "StatusCheckFailed");
        }
    }

    // The guide of the release that built the interface, or the one of main for a build of the
    // sources. The languages without a guide of their own get the English one.
    public static Uri GuideAddress(string culture, string? releaseTag)
    {
        var suffix = UiStrings.NormalizeCulture(culture)[..2] switch
        {
            "it" => "",
            "es" => ".es",
            "fr" => ".fr",
            _ => ".en"
        };
        return new Uri($"{GuideRepository}/{releaseTag ?? "main"}/docs/UI{suffix}.md");
    }

    private Task NavigateAsync(object? parameter)
    {
        if (parameter is AppPage target)
        {
            SelectedPageIndex = (int)target;
        }
        else if (parameter is string text &&
                 int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var page))
        {
            SelectedPageIndex = page;
        }
        return Task.CompletedTask;
    }

    private Task RefreshCurrentPageAsync()
    {
        return SelectedPageIndex == (int)AppPage.History
            ? RefreshHistoryAsync()
            : RefreshStatusAsync();
    }

    private Task ShowStatusDetailsAsync()
    {
        return _statusDetails is null
            ? Task.CompletedTask
            : _dialogs.ShowDetailsAsync(_statusText, _statusDetails);
    }

    private async Task OpenGuideAsync()
    {
        var opened = await _services.Session.OpenInBrowserAsync(GuideUri);
        UseSelectedLanguage();
        if (!opened)
        {
            ShowStatus(Format("GuideNotOpened", GuideUri), StatusKind.Warning);
        }
    }

    private void SaveLanguagePreference(string culture)
    {
        try
        {
            _services.Preferences.SaveLanguage(culture);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            ShowStatus(UiStrings.Get("LanguageNotSaved"), StatusKind.Warning, DescribeFailure(exception));
        }
    }

    // Texts computed by the view model follow the language: an empty property name asks the
    // window to read every binding again, while list items refresh their own texts.
    private void RefreshLocalizedTexts()
    {
        foreach (var category in Categories)
        {
            category.RefreshTexts();
        }
        foreach (var site in BlockedSites)
        {
            site.RefreshTexts();
        }
        foreach (var user in Users)
        {
            user.RefreshTexts();
        }
        foreach (var option in HistoryPeriodOptions
                     .Concat(HistoryCategoryOptions)
                     .Concat(HistoryUserOptions)
                     .Concat(UserFilterModeOptions)
                     .Concat(ThemeOptions))
        {
            option.RefreshTexts();
        }
        RebuildHistoryItems();
        RebuildRecentBlocks();
        RefreshDatabaseInfo();
        OnPropertyChanged(string.Empty);
    }

    // A message replaces the previous one with its details, if any.
    private void ShowStatus(string text, StatusKind kind = StatusKind.Info, string? details = null)
    {
        _statusText = text;
        _statusKind = kind;
        _statusDetails = string.IsNullOrWhiteSpace(details) ? null : details.Trim();
        OnPropertyChanged(nameof(StatusKind));
        OnPropertyChanged(nameof(StatusDetails));
        OnPropertyChanged(nameof(HasStatusDetails));
        OnPropertyChanged(nameof(StatusText));
    }

    private void RequestFocus(string elementName)
    {
        FocusRequested?.Invoke(this, elementName);
    }

    private static string Format(string key, params object[] values)
    {
        return string.Format(CultureInfo.CurrentCulture, UiStrings.Get(key), values);
    }

    // failureKey names the message that says what failed and what to do next.
    private RelayCommand CreateCommand(
        Func<Task> execute,
        Func<bool>? canExecute = null,
        string failureKey = "OperationFailed")
    {
        return new RelayCommand(execute, exception => ReportFailure(exception, failureKey), canExecute);
    }

    // The culture flows with each asynchronous operation: code that resumes after an await
    // would otherwise format texts in the language that was active when the operation started.
    // Every continuation calls this before producing texts or raising property changes.
    private void UseSelectedLanguage()
    {
        UiStrings.UseCulture(_selectedLanguage);
    }

    private void ReportError(Exception exception)
    {
        ReportFailure(exception, "OperationFailed");
    }

    // The message is in the language of the interface; the error as the system wrote it is in its
    // details.
    private void ReportFailure(Exception exception, string failureKey)
    {
        UseSelectedLanguage();
        if (exception is AuthenticationCancelledException)
        {
            ShowStatus(UiStrings.Get("AuthenticationCancelled"), StatusKind.Warning);
            return;
        }
        ShowStatus(UiStrings.Get(failureKey), StatusKind.Error, DescribeFailure(exception));
    }

    // What the CLI wrote, with the command and its exit code, or the message of the exception.
    private static string DescribeFailure(Exception exception)
    {
        if (exception is CliCommandException failure)
        {
            return string.Join(
                Environment.NewLine,
                Format("DetailsCommand", $"{InstallationLayout.Current.CliExecutableName} {failure.Command}"),
                Format("DetailsExitCode", FormatExitCode(failure.ExitCode)),
                "",
                failure.Output.Length > 0 ? failure.Output : UiStrings.Get("DetailsNoOutput"));
        }
        var error = exception.GetBaseException();
        return $"{error.GetType().FullName}: {error.Message}";
    }

    // A crashed process of Windows ends with an NTSTATUS, readable only in hexadecimal.
    private static string FormatExitCode(int exitCode)
    {
        return exitCode is < 0 or > 255
            ? string.Format(CultureInfo.InvariantCulture, "{0} (0x{0:X8})", exitCode)
            : exitCode.ToString(CultureInfo.InvariantCulture);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        RaiseErrorsChanged(propertyName);
    }
}