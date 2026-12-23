using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using ParentalControl.Management;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI;

public enum AppPage
{
    Overview,
    Protection,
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
    private readonly MainViewModelServices _services;
    private readonly IUserDialogs _dialogs;
    private readonly ITaskSchedulerService _taskScheduler;
    private string _statusText;
    private StatusKind _statusKind;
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
        RefreshCurrentPageCommand = CreateCommand(RefreshCurrentPageAsync, () => !_isChangingProtection);
        RefreshStatusCommand = CreateCommand(RefreshStatusAsync, () => !_isChangingProtection);
        ActivateProtectionCommand = CreateCommand(ActivateProtectionAsync, () => !_isChangingProtection);
        DeactivateProtectionCommand = CreateCommand(DeactivateProtectionAsync, () => !_isChangingProtection);
        ChooseCategoriesCommand = CreateCommand(ChooseCategoriesAsync);
        BlockSiteCommand = CreateCommand(BlockSiteAsync);
        OpenHistoryCommand = CreateCommand(OpenHistoryAsync);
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
        IntegrityCommand = CreateCommand(IntegrityAsync);
        BackupCommand = CreateCommand(BackupAsync);
        RepairCommand = CreateCommand(RepairAsync);
        ResetCommand = CreateCommand(ResetAsync);
        RefreshHistoryCommand = CreateCommand(RefreshHistoryAsync);
        ResetHistoryFiltersCommand = CreateCommand(ResetHistoryFiltersAsync);
        PreviousHistoryPageCommand = CreateCommand(PreviousHistoryPageAsync, () => HistoryPage > 1);
        NextHistoryPageCommand = CreateCommand(NextHistoryPageAsync, () => HistoryPage < HistoryTotalPages);
        ExportHistoryCommand = CreateCommand(ExportHistoryAsync);

        LoadSettingsIntoEditor();
        InitializeHistoryFilters();
        RefreshDatabaseInfo();
        if (_settingsLoadError is not null)
        {
            ShowStatus(ReadOnlyMessage, StatusKind.Error);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    // Asks the window to move the keyboard focus to a named element.
    public event EventHandler<string>? FocusRequested;

    public static IReadOnlyCollection<string> AvailableLanguages =>
        UiStrings.SupportedCultures;

    public RelayCommand NavigateCommand { get; }
    public RelayCommand RefreshCurrentPageCommand { get; }

    public string StatusText => _statusText;

    public StatusKind StatusKind => _statusKind;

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
            ReportError(exception);
        }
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

    private void SaveLanguagePreference(string culture)
    {
        try
        {
            _services.Preferences.SaveLanguage(culture);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            ShowStatus(
                $"{UiStrings.Get("LanguageNotSaved")}: {exception.Message}",
                StatusKind.Warning);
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

    private void ShowStatus(string text, StatusKind kind = StatusKind.Info)
    {
        _statusText = text;
        _statusKind = kind;
        OnPropertyChanged(nameof(StatusKind));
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

    private RelayCommand CreateCommand(Func<Task> execute, Func<bool>? canExecute = null)
    {
        return new RelayCommand(execute, ReportError, canExecute);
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
        UseSelectedLanguage();
        if (exception is AuthenticationCancelledException)
        {
            ShowStatus(UiStrings.Get("AuthenticationCancelled"), StatusKind.Warning);
            return;
        }
        ShowStatus($"{UiStrings.Get("OperationFailed")}: {exception.Message}", StatusKind.Error);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        RaiseErrorsChanged(propertyName);
    }
}