using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Tracking;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI;

// Editing of the protection settings: changes stay in the editor until an explicit save
// writes the settings file, which the running protection then applies by itself.
public sealed partial class MainViewModel : IDataErrorInfo
{
    private const int MaxDescribedChanges = 3;
    private static readonly TimeSpan ApplyTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ApplyPollInterval = TimeSpan.FromSeconds(1);
    private static readonly string[] EditableFields =
    [
        nameof(RefreshIntervalText),
        nameof(UpstreamDns),
        nameof(DatabasePath),
        nameof(BackupDirectory),
        nameof(BackupCountText)
    ];
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };
    private static readonly JsonDocumentOptions LenientJson = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    private string _settingsPath;
    private ProtectionOptions _options;
    private string? _settingsLoadError;
    // Content of the settings file when it was loaded, to notice changes made by others.
    private string? _loadedSettingsStamp;
    private ITrackingMaintenanceService _maintenance;
    private ITrackingQueryService _history;
    private SettingsSnapshot _savedSnapshot = SettingsSnapshot.Empty;
    private IReadOnlyList<SettingsChange> _pendingChanges = [];
    private bool _isLoadingEditor;
    private bool _canEditSettings;
    private bool _savingAsksAuthentication;
    private bool _isSavingSettings;
    private bool _isAdvancedExpanded;
    private string _refreshIntervalText = "";
    private string _upstreamDns = "";
    private string _databasePath = "";
    private string _backupDirectory = "";
    private string _backupCountText = "";
    private string _blockedDomain = "";
    private string _databaseInfoText = "";
    private CategorySettingViewModel? _selectedCategory;
    private CancellationTokenSource? _applyConfirmation;

    public ObservableCollection<CategorySettingViewModel> Categories { get; } = [];

    public ObservableCollection<BlockedSiteViewModel> BlockedSites { get; } = [];

    public RelayCommand SaveSettingsCommand { get; }
    public RelayCommand DiscardChangesCommand { get; }
    public RelayCommand RestartAsAdministratorCommand { get; }
    public RelayCommand UseRecommendedCommand { get; }
    public RelayCommand AddCategoryCommand { get; }
    public RelayCommand RemoveCategoryCommand { get; }
    public RelayCommand AddBlockedDomainCommand { get; }
    public RelayCommand RemoveBlockedDomainCommand { get; }
    public RelayCommand BrowseDatabaseCommand { get; }
    public RelayCommand BrowseBackupDirectoryCommand { get; }
    public RelayCommand RestoreDefaultsCommand { get; }
    public RelayCommand IntegrityCommand { get; }
    public RelayCommand BackupCommand { get; }
    public RelayCommand RepairCommand { get; }
    public RelayCommand ResetCommand { get; }

    public string SettingsPath => _settingsPath;

    // Completes once the running protection confirmed the last save, or once waiting for
    // it stopped; tests await it instead of polling the message bar.
    public Task PendingApplyConfirmation { get; private set; } = Task.CompletedTask;

    // Not while the protection is being turned on or off (see SetChangingProtection), nor while
    // a save waits for an administrator to authenticate.
    public bool CanEditSettings => _canEditSettings && !_isChangingProtection && !_isSavingSettings;

    public bool IsReadOnly => !_canEditSettings;

    // On Linux and macOS the settings belong to root: they stay editable, and saving asks an
    // administrator to authenticate.
    public bool SavingAsksAuthentication => _savingAsksAuthentication;

    public string SavingAsksAuthenticationMessage => UiStrings.Get("SavingAsksAuthentication");

    public string ReadOnlyMessage => UiStrings.Get(_settingsLoadError is null ? "ReadOnlyMessage" : "ReadOnlyInvalidFile");

    // Restarting helps only when the file is valid and the rights are what is missing.
    public bool CanRestartAsAdministrator =>
        IsReadOnly && _settingsLoadError is null && !_services.Session.IsElevated;

    public bool HasUnsavedChanges => _pendingChanges.Count > 0;

    public IReadOnlyList<SettingsChange> PendingChanges => _pendingChanges;

    public string UnsavedChangesText => DescribeChanges(_pendingChanges);

    public int EnabledCategoryCount => Categories.Count(category => category.Enabled);

    public string CategoryCountText => Format("CategoryCountText", EnabledCategoryCount, Categories.Count);

    public bool HasBlockedSites => BlockedSites.Count > 0;

    public string DatabaseInfoText => _databaseInfoText;

    public bool IsAdvancedExpanded
    {
        get => _isAdvancedExpanded;
        set
        {
            _isAdvancedExpanded = value;
            OnPropertyChanged();
        }
    }

    public CategorySettingViewModel? SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            _selectedCategory = value;
            OnPropertyChanged();
            RemoveCategoryCommand.RaiseCanExecuteChanged();
        }
    }

    public string BlockedDomain
    {
        get => _blockedDomain;
        set
        {
            _blockedDomain = value;
            OnPropertyChanged();
        }
    }

    public string RefreshIntervalText
    {
        get => _refreshIntervalText;
        set => SetSetting(ref _refreshIntervalText, value);
    }

    public string UpstreamDns
    {
        get => _upstreamDns;
        set => SetSetting(ref _upstreamDns, value);
    }

    public string DatabasePath
    {
        get => _databasePath;
        set => SetSetting(ref _databasePath, value);
    }

    public string BackupDirectory
    {
        get => _backupDirectory;
        set => SetSetting(ref _backupDirectory, value);
    }

    public string BackupCountText
    {
        get => _backupCountText;
        set => SetSetting(ref _backupCountText, value);
    }

    public string Error => FindValidationProblem()?.Message ?? "";

    public string this[string columnName] =>
        columnName switch
        {
            nameof(RefreshIntervalText) => ValidateInteger(
                RefreshIntervalText,
                5,
                1440,
                UiStrings.Get("ValidationRefreshInterval")),
            nameof(UpstreamDns) => ValidateUpstreamDns(),
            nameof(DatabasePath) => IsValidAbsolutePath(DatabasePath)
                ? ""
                : UiStrings.Get("ValidationDatabasePath"),
            nameof(BackupDirectory) => IsValidAbsolutePath(BackupDirectory)
                ? ""
                : UiStrings.Get("ValidationBackupDirectory"),
            nameof(BackupCountText) => ValidateInteger(
                BackupCountText,
                1,
                365,
                UiStrings.Get("ValidationBackupCount")),
            nameof(BlockedDomain) => string.IsNullOrWhiteSpace(BlockedDomain) ||
                                     IsValidDomainName(ExtractDomain(BlockedDomain))
                ? ""
                : UiStrings.Get("ValidationDomain"),
            _ => ""
        };

    // Called before closing the window or replacing the settings: true means nothing is
    // left unsaved and the caller may continue. Capture mode never saves nor asks.
    public async Task<bool> ConfirmPendingChangesAsync()
    {
        if (!HasUnsavedChanges || _isCaptureMode)
        {
            return true;
        }

        var choice = await _dialogs.AskToSaveChangesAsync(
            UiStrings.Get("UnsavedChangesTitle"),
            UnsavedChangesText + Environment.NewLine + Environment.NewLine +
            UiStrings.Get("UnsavedChangesQuestion"));
        switch (choice)
        {
            case SaveChangesChoice.Save:
                return await TrySaveSettingsAsync();
            case SaveChangesChoice.Discard:
                await DiscardChangesAsync();
                return true;
            default:
                return false;
        }
    }

    private async Task SaveSettingsAsync()
    {
        await TrySaveSettingsAsync();
    }

    private async Task<bool> TrySaveSettingsAsync()
    {
        if (!HasUnsavedChanges)
        {
            ShowStatus(UiStrings.Get("NoChangesToSave"));
            return true;
        }
        if (!CanEditSettings)
        {
            ShowStatus(ReadOnlyMessage, StatusKind.Warning);
            return false;
        }

        // An installation started elsewhere moves the settings to the protected folder, and
        // another program may have changed them: writing the editor would then update a file
        // nobody reads or silently undo those changes.
        if (HasSettingsFileChangedSinceLoad())
        {
            ReportSettingsChangedOutside();
            return false;
        }

        var problem = FindValidationProblem();
        if (problem is not null)
        {
            ShowStatus(problem.Message, StatusKind.Error);
            problem.Reveal();
            return false;
        }

        SetSavingSettings(true);
        // On Linux and macOS the authentication window of the system opens now.
        ShowStatus(UiStrings.Get("SavingSettings"));
        try
        {
            var savedAt = _services.UtcNow();
            // Not cancelled: an elevated save, once authenticated, completes on its own.
            if (!await _services.SettingsWriter.WriteAsync(
                    _settingsPath,
                    BuildSettingsDocument().ToJsonString(IndentedJson),
                    _loadedSettingsStamp,
                    CancellationToken.None))
            {
                UseSelectedLanguage();
                ShowStatus(UiStrings.Get("SaveCancelled"), StatusKind.Warning);
                return false;
            }
            UseSelectedLanguage();
            ReloadSettings();
            StartApplyConfirmation(savedAt);
            return true;
        }
        catch (SettingsChangedException)
        {
            UseSelectedLanguage();
            ReportSettingsChangedOutside();
            return false;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            UseSelectedLanguage();
            ReportSettingsError(exception);
            return false;
        }
        finally
        {
            SetSavingSettings(false);
        }
    }

    private void ReportSettingsChangedOutside()
    {
        ReloadSettings();
        ShowStatus(Format("SettingsChangedOutside", _settingsPath), StatusKind.Warning);
    }

    private void SetSavingSettings(bool saving)
    {
        _isSavingSettings = saving;
        OnEditabilityChanged();
        SaveSettingsCommand.RaiseCanExecuteChanged();
        DiscardChangesCommand.RaiseCanExecuteChanged();
    }

    private Task DiscardChangesAsync()
    {
        DiscardChanges();
        return Task.CompletedTask;
    }

    private void DiscardChanges()
    {
        ReloadSettings();
        ShowStatus(UiStrings.Get("ChangesDiscarded"));
    }

    private async Task RestartAsAdministratorAsync()
    {
        if (!await ConfirmPendingChangesAsync())
        {
            return;
        }
        if (_services.Session.RestartAsAdministrator(SelectedLanguage, SelectedTheme.Key))
        {
            _services.Session.Shutdown();
        }
        else
        {
            ShowStatus(UiStrings.Get("ElevationCancelled"), StatusKind.Warning);
        }
    }

    // The recommended categories are only selected: they are blocked once the user saves.
    private Task UseRecommendedAsync()
    {
        var recommended = Categories
            .Where(category => category.IsRecommended && category.Urls.Count > 0)
            .ToArray();
        var enabled = 0;
        foreach (var category in recommended.Where(category => !category.Enabled))
        {
            category.Enabled = true;
            enabled++;
        }

        SelectedPageIndex = (int)AppPage.Protection;
        if (recommended.Length == 0)
        {
            ShowStatus(UiStrings.Get("RecommendedUnavailable"), StatusKind.Warning);
        }
        else
        {
            ShowStatus(UiStrings.Get(enabled > 0 ? "RecommendedApplied" : "RecommendedAlreadyActive"));
        }
        return Task.CompletedTask;
    }

    private Task AddCategoryAsync()
    {
        var baseName = UiStrings.Get("NewCategoryName");
        var name = baseName;
        for (var index = 2; IsCategoryNameTaken(null, name); index++)
        {
            name = string.Create(CultureInfo.InvariantCulture, $"{baseName} {index}");
        }

        var category = new CategorySettingViewModel { Name = name };
        Categories.Add(category);
        SelectedCategory = category;
        RequestFocus("CategoryNameBox");
        return Task.CompletedTask;
    }

    private Task RemoveCategoryAsync()
    {
        if (SelectedCategory is not { IsCustom: true } category)
        {
            return Task.CompletedTask;
        }

        var index = Categories.IndexOf(category);
        Categories.Remove(category);
        SelectedCategory = Categories.Count == 0
            ? null
            : Categories[Math.Min(index, Categories.Count - 1)];
        return Task.CompletedTask;
    }

    private Task AddBlockedDomainAsync()
    {
        var domain = ExtractDomain(BlockedDomain);
        if (!IsValidDomainName(domain))
        {
            ShowStatus(UiStrings.Get("ValidationDomain"), StatusKind.Error);
            RequestFocus("BlockedDomainBox");
            return Task.CompletedTask;
        }

        if (BlockedSites.Any(site => site.Domain.Equals(domain, StringComparison.OrdinalIgnoreCase)))
        {
            ShowStatus(Format("SiteAlreadyBlocked", domain));
            return Task.CompletedTask;
        }

        BlockedSites.Add(new BlockedSiteViewModel(domain));
        BlockedDomain = "";
        ShowStatus(Format("SiteAdded", domain));
        return Task.CompletedTask;
    }

    private Task RemoveBlockedDomainAsync(object? parameter)
    {
        if (parameter is BlockedSiteViewModel site && BlockedSites.Remove(site))
        {
            ShowStatus(Format("SiteRemoved", site.Domain));
        }
        return Task.CompletedTask;
    }

    private async Task BrowseDatabaseAsync()
    {
        var path = await _dialogs.ChooseSaveFileAsync(
            UiStrings.Get("ChooseDatabaseTitle"),
            UiStrings.Get("DatabaseFileFilter"),
            IsValidAbsolutePath(DatabasePath) ? Path.GetFileName(DatabasePath.Trim()) : "tracking.db",
            DirectoryOf(DatabasePath),
            confirmOverwrite: false);
        if (path is not null)
        {
            DatabasePath = path;
        }
    }

    private async Task BrowseBackupDirectoryAsync()
    {
        var path = await _dialogs.ChooseFolderAsync(
            UiStrings.Get("ChooseBackupFolderTitle"),
            IsValidAbsolutePath(BackupDirectory) ? BackupDirectory.Trim() : null);
        if (path is not null)
        {
            BackupDirectory = path;
        }
    }

    private Task RestoreDefaultsAsync()
    {
        var defaults = new TrackingOptions();
        UpstreamDns = defaults.UpstreamDns;
        DatabasePath = defaults.DatabasePath;
        BackupDirectory = defaults.BackupDirectory;
        BackupCountText = defaults.BackupCount.ToString(CultureInfo.InvariantCulture);
        ShowStatus(UiStrings.Get("DefaultsRestored"));
        return Task.CompletedTask;
    }

    private async Task IntegrityAsync()
    {
        var valid = await _maintenance.IntegrityCheckAsync(CancellationToken.None);
        UseSelectedLanguage();
        ShowStatus(
            UiStrings.Get(valid ? "IntegrityOk" : "IntegrityInvalid"),
            valid ? StatusKind.Success : StatusKind.Warning);
        RefreshDatabaseInfo();
    }

    private async Task BackupAsync()
    {
        var path = await _maintenance.BackupAsync(CancellationToken.None);
        UseSelectedLanguage();
        ShowStatus(Format("BackupCreated", path), StatusKind.Success);
        RefreshDatabaseInfo();
    }

    private async Task RepairAsync()
    {
        var result = await _maintenance.RepairAsync(CancellationToken.None);
        UseSelectedLanguage();
        ShowStatus(
            result switch
            {
                SQLiteRecoveryResult.Restored => UiStrings.Get("RepairRestored"),
                SQLiteRecoveryResult.Recreated => UiStrings.Get("RepairRecreated"),
                _ => UiStrings.Get("RepairOk")
            },
            result == SQLiteRecoveryResult.Recreated ? StatusKind.Warning : StatusKind.Success);
        RefreshDatabaseInfo();
        InvalidateHistory();
    }

    private async Task ResetAsync()
    {
        if (!await _dialogs.ConfirmAsync(
                UiStrings.Get("ResetTitle"),
                UiStrings.Get("ResetConfirm"),
                UiStrings.Get("ResetConfirmButton")))
        {
            return;
        }

        await _maintenance.ResetAsync(CancellationToken.None);
        UseSelectedLanguage();
        ShowStatus(UiStrings.Get("ResetOk"), StatusKind.Success);
        RefreshDatabaseInfo();
        InvalidateHistory();
        await RefreshOverviewAsync();
    }

    private void SetSetting(ref string field, string value, [CallerMemberName] string? propertyName = null)
    {
        field = value;
        OnPropertyChanged(propertyName);
        OnSettingsEdited();
    }

    private void ReloadSettings()
    {
        var previousDatabase = _options.Tracking.DatabasePath;
        _settingsPath = Path.GetFullPath(_services.ResolveSettingsPath());
        _options = TryLoadOptions(_settingsPath, out _settingsLoadError);
        _loadedSettingsStamp = ReadSettingsStamp(_settingsPath);
        _maintenance = _services.CreateMaintenance(_options.Tracking);
        _history = _services.CreateHistory(_options.Tracking);
        LoadSettingsIntoEditor();
        RefreshDatabaseInfo();
        UpdateProtectionStateFromOptions();
        OnPropertyChanged(nameof(SettingsPath));
        if (!string.Equals(previousDatabase, _options.Tracking.DatabasePath, StringComparison.OrdinalIgnoreCase))
        {
            InvalidateHistory();
        }
    }

    private void LoadSettingsIntoEditor()
    {
        var selectedName = SelectedCategory?.Name;
        _isLoadingEditor = true;
        try
        {
            RefreshIntervalText = _options.RefreshIntervalMinutes.ToString(CultureInfo.InvariantCulture);
            UpstreamDns = _options.Tracking.UpstreamDns;
            DatabasePath = _options.Tracking.DatabasePath;
            BackupDirectory = _options.Tracking.BackupDirectory;
            BackupCountText = _options.Tracking.BackupCount.ToString(CultureInfo.InvariantCulture);
            BlockedDomain = "";

            foreach (var category in Categories)
            {
                DetachCategory(category);
            }
            Categories.Clear();
            foreach (var (name, list) in _options.CategoryLists
                         .Concat(MissingPredefinedCategories())
                         .OrderBy(entry => CategoryCatalog.GetOrder(entry.Key))
                         .ThenBy(entry => entry.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                Categories.Add(new CategorySettingViewModel(CategoryCatalog.IsPredefined(name))
                {
                    Name = name,
                    Enabled = list.Enabled,
                    ForEveryone = _options.Users.AppliesToEveryone(name),
                    UrlsText = string.Join(Environment.NewLine, list.Urls)
                });
            }

            BlockedSites.Clear();
            foreach (var domain in _options.BlockedDomains
                         .Where(domain => !string.IsNullOrWhiteSpace(domain))
                         .Select(domain => domain.Trim())
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                BlockedSites.Add(new BlockedSiteViewModel(domain));
            }

            LoadUsersIntoEditor();
            SelectedCategory = Categories.FirstOrDefault(category => category.Name == selectedName)
                               ?? Categories.FirstOrDefault();
            _savedSnapshot = CaptureSnapshot();
        }
        finally
        {
            _isLoadingEditor = false;
        }

        var canModify = _settingsLoadError is null && _services.CanModifySettings(_settingsPath);
        _canEditSettings = canModify ||
                           (_settingsLoadError is null && _services.SettingsWriter.RequiresElevation);
        _savingAsksAuthentication = _canEditSettings && !canModify;
        UpdatePendingChanges();
        OnEditabilityChanged();
    }

    // A settings file written by an older version lacks the predefined categories added since:
    // they are offered, turned off, from the settings shipped with the interface, and written
    // to the file at the next save. The protection already knows them from its own defaults.
    private IEnumerable<KeyValuePair<string, CategoryListOptions>> MissingPredefinedCategories()
    {
        ProtectionOptions? defaults;
        try
        {
            using var stream = _services.OpenDefaultSettings();
            if (stream is null)
            {
                return [];
            }

            defaults = new ConfigurationBuilder()
                .AddJsonStream(stream)
                .Build()
                .GetSection(ProtectionOptions.SectionName)
                .Get<ProtectionOptions>();
        }
        catch (Exception exception) when (
            exception is InvalidDataException or InvalidOperationException or FormatException or JsonException)
        {
            return [];
        }

        if (defaults is null)
        {
            return [];
        }

        return defaults.CategoryLists
            .Where(entry => CategoryCatalog.IsPredefined(entry.Key) &&
                            !_options.CategoryLists.Keys.Any(key =>
                                key.Equals(entry.Key, StringComparison.OrdinalIgnoreCase)))
            .Select(entry => KeyValuePair.Create(
                entry.Key,
                new CategoryListOptions { Enabled = false, Urls = entry.Value.Urls }))
            .ToArray();
    }

    private void OnCategoriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (CategorySettingViewModel category in e.OldItems ?? Array.Empty<object>())
        {
            DetachCategory(category);
        }
        foreach (CategorySettingViewModel category in e.NewItems ?? Array.Empty<object>())
        {
            category.PropertyChanged += OnCategoryPropertyChanged;
            category.IsNameTaken = IsCategoryNameTaken;
        }
        OnSettingsEdited();
    }

    private void DetachCategory(CategorySettingViewModel category)
    {
        category.PropertyChanged -= OnCategoryPropertyChanged;
        category.IsNameTaken = null;
    }

    private void OnCategoryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CategorySettingViewModel.Name)
            or nameof(CategorySettingViewModel.Enabled)
            or nameof(CategorySettingViewModel.ForEveryone)
            or nameof(CategorySettingViewModel.UrlsText))
        {
            OnSettingsEdited();
        }
    }

    private bool IsCategoryNameTaken(CategorySettingViewModel? candidate, string name)
    {
        return Categories.Any(category =>
            !ReferenceEquals(category, candidate) &&
            category.Name.Trim().Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private void OnSettingsEdited()
    {
        if (!_isLoadingEditor)
        {
            UpdatePendingChanges();
        }
    }

    private void UpdatePendingChanges()
    {
        _pendingChanges = SettingsSnapshot.Compare(_savedSnapshot, CaptureSnapshot());
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(PendingChanges));
        OnPropertyChanged(nameof(UnsavedChangesText));
        OnPropertyChanged(nameof(EnabledCategoryCount));
        OnPropertyChanged(nameof(CategoryCountText));
        OnPropertyChanged(nameof(HasBlockedSites));
        SaveSettingsCommand.RaiseCanExecuteChanged();
        DiscardChangesCommand.RaiseCanExecuteChanged();
    }

    private void OnEditabilityChanged()
    {
        OnPropertyChanged(nameof(CanEditSettings));
        OnPropertyChanged(nameof(IsReadOnly));
        OnPropertyChanged(nameof(ReadOnlyMessage));
        OnPropertyChanged(nameof(CanRestartAsAdministrator));
        OnPropertyChanged(nameof(SavingAsksAuthentication));
        foreach (var command in new[]
                 {
                     UseRecommendedCommand, AddCategoryCommand, RemoveCategoryCommand,
                     AddBlockedDomainCommand, RemoveBlockedDomainCommand, BrowseDatabaseCommand,
                     BrowseBackupDirectoryCommand, RestoreDefaultsCommand
                 })
        {
            command.RaiseCanExecuteChanged();
        }
    }

    private SettingsSnapshot CaptureSnapshot()
    {
        var fields = EditableFields.ToDictionary(
            field => field,
            field => field switch
            {
                nameof(RefreshIntervalText) => RefreshIntervalText.Trim(),
                nameof(UpstreamDns) => UpstreamDns.Trim(),
                nameof(DatabasePath) => DatabasePath.Trim(),
                nameof(BackupDirectory) => BackupDirectory.Trim(),
                _ => BackupCountText.Trim()
            });
        AddUserFields(fields);
        return new SettingsSnapshot(
            fields,
            Categories
                .Select(category => new CategorySnapshot(
                    category.Id,
                    category.Name.Trim(),
                    category.Enabled,
                    string.Join("\n", category.Urls),
                    category.ForEveryone))
                .ToArray(),
            BlockedSites.Select(site => site.Domain).ToArray(),
            CaptureExemptUsers());
    }

    // Up to four changes are all listed: "and 1 more" would be longer than the name it hides.
    private static string DescribeChanges(IReadOnlyList<SettingsChange> changes)
    {
        var names = changes.Select(DescribeChange).ToArray();
        return changes.Count switch
        {
            0 => "",
            1 => Format("UnsavedChangesOne", names[0]),
            <= MaxDescribedChanges + 1 => Format("UnsavedChangesMany", changes.Count, string.Join(", ", names)),
            _ => Format(
                "UnsavedChangesMore",
                changes.Count,
                string.Join(", ", names.Take(MaxDescribedChanges)),
                changes.Count - MaxDescribedChanges)
        };
    }

    private static string DescribeChange(SettingsChange change)
    {
        return change.Kind switch
        {
            SettingsChangeKind.Field => UiStrings.Get("Field." + change.Key),
            SettingsChangeKind.Category when change.Key.Length == 0 => UiStrings.Get("NewCategoryName"),
            SettingsChangeKind.Category => CategoryCatalog.GetDisplayName(change.Key),
            _ => change.Key
        };
    }

    private ValidationProblem? FindValidationProblem()
    {
        foreach (var field in EditableFields)
        {
            var error = this[field];
            if (error.Length > 0)
            {
                return new ValidationProblem(error, () => RevealField(field));
            }
        }

        foreach (var category in Categories)
        {
            var error = category.ValidationErrors.FirstOrDefault();
            if (error is not null)
            {
                var name = category.DisplayName.Trim();
                return new ValidationProblem(
                    name.Length > 0 ? Format("ValidationCategoryProblem", name, error) : error,
                    () => RevealCategory(category));
            }
        }
        return null;
    }

    private void RevealField(string field)
    {
        SelectedPageIndex = (int)AppPage.Settings;
        if (field != nameof(RefreshIntervalText))
        {
            IsAdvancedExpanded = true;
        }
        RequestFocus(field + "Box");
    }

    private void RevealCategory(CategorySettingViewModel category)
    {
        SelectedPageIndex = (int)AppPage.Protection;
        SelectedCategory = category;
        RequestFocus(category[nameof(CategorySettingViewModel.Name)].Length > 0
            ? "CategoryNameBox"
            : "CategorySourcesBox");
    }

    private void StartApplyConfirmation(DateTimeOffset savedAt)
    {
        _applyConfirmation?.Cancel();
        _applyConfirmation?.Dispose();
        _applyConfirmation = new CancellationTokenSource();
        PendingApplyConfirmation = ConfirmApplyAsync(savedAt, _applyConfirmation.Token);
    }

    // The protection reports through status.json, next to the settings it reads, when it
    // loaded and applied them: the message bar follows it until the change is in effect.
    private async Task ConfirmApplyAsync(DateTimeOffset savedAt, CancellationToken cancellationToken)
    {
        try
        {
            var installation = await _taskScheduler.GetInstallationAsync(cancellationToken);
            UseSelectedLanguage();
            if (installation == ProtectionInstallation.None)
            {
                ShowStatus(UiStrings.Get("SettingsSavedNotInstalled"), StatusKind.Success);
                return;
            }

            ShowStatus(UiStrings.Get("SettingsSavedWaiting"));
            var statusFile = new ServiceStatusFile(InstallationPaths.ResolveStatusPath(_settingsPath));
            var deadline = _services.UtcNow() + ApplyTimeout;
            var loadedReported = false;
            while (true)
            {
                var status = statusFile.Read();
                if (status is not null && status.HasApplied(savedAt))
                {
                    ShowStatus(
                        Format("SettingsApplied", DisplayTime.TimeOfDay(status.SettingsAppliedAt!.Value)),
                        StatusKind.Success);
                    return;
                }
                if (!loadedReported && status is not null && status.HasLoaded(savedAt))
                {
                    loadedReported = true;
                    ShowStatus(UiStrings.Get("SettingsLoadedApplying"));
                }
                if (_services.UtcNow() >= deadline)
                {
                    // Downloading large lists can take longer than the wait.
                    ShowStatus(
                        UiStrings.Get(loadedReported ? "SettingsStillApplying" : "SettingsApplyTimeout"),
                        loadedReported ? StatusKind.Info : StatusKind.Warning);
                    return;
                }
                await _services.Delay(ApplyPollInterval, cancellationToken);
                UseSelectedLanguage();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A newer save is being confirmed instead.
        }
        catch (Exception exception)
        {
            UseSelectedLanguage();
            ShowStatus(UiStrings.Get("SettingsApplyUnknown"), StatusKind.Warning, DescribeFailure(exception));
        }
    }

    private void RefreshDatabaseInfo()
    {
        try
        {
            var file = new FileInfo(_options.Tracking.DatabasePath);
            _databaseInfoText = file.Exists
                ? Format(
                    "DatabaseInfo",
                    file.FullName,
                    FormatSize(file.Length),
                    DisplayTime.Short(new DateTimeOffset(file.LastWriteTimeUtc)))
                : UiStrings.Get("DatabaseMissing");
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _databaseInfoText = UiStrings.Get("DatabaseMissing");
        }
        OnPropertyChanged(nameof(DatabaseInfoText));
    }

    private static string FormatSize(long bytes)
    {
        const double megabyte = 1024 * 1024;
        return bytes < megabyte
            ? string.Format(CultureInfo.CurrentCulture, "{0:N0} KB", Math.Ceiling(bytes / 1024.0))
            : string.Format(CultureInfo.CurrentCulture, "{0:N1} MB", bytes / megabyte);
    }

    // The local DNS port is not editable: Windows only queries adapter DNS servers on port 53,
    // so any value already present in the file is preserved, like every unknown setting.
    private JsonObject BuildSettingsDocument()
    {
        var root = ReadSettings();
        var parental = GetOrCreateObject(root, ProtectionOptions.SectionName);
        parental["RefreshIntervalMinutes"] =
            int.Parse(RefreshIntervalText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
        parental["BlockedDomains"] = new JsonArray(
            BlockedSites.Select(site => (JsonNode?)JsonValue.Create(site.Domain)).ToArray());

        var tracking = GetOrCreateObject(parental, "Tracking");
        tracking[nameof(UpstreamDns)] = UpstreamDns.Trim();
        tracking[nameof(DatabasePath)] = DatabasePath.Trim();
        tracking[nameof(BackupDirectory)] = BackupDirectory.Trim();
        tracking["BackupCount"] =
            int.Parse(BackupCountText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
        tracking.Remove("SchemaVersion");

        var previousLists = parental["CategoryLists"] as JsonObject;
        var categoryLists = new JsonObject();
        foreach (var category in Categories)
        {
            var name = category.Name.Trim();
            var entry = previousLists?[name]?.DeepClone() as JsonObject ?? new JsonObject();
            entry["Enabled"] = category.Enabled;
            entry["Urls"] = new JsonArray(
                category.Urls.Select(url => (JsonNode?)JsonValue.Create(url)).ToArray());
            categoryLists[name] = entry;
        }
        parental["CategoryLists"] = categoryLists;
        WriteUsersSettings(parental);
        return root;
    }

    private JsonObject ReadSettings()
    {
        return File.Exists(_settingsPath)
            ? JsonNode.Parse(File.ReadAllText(_settingsPath), documentOptions: LenientJson) as JsonObject
              ?? new JsonObject()
            : new JsonObject();
    }

    private bool HasSettingsFileChangedSinceLoad()
    {
        if (!string.Equals(
                Path.GetFullPath(_services.ResolveSettingsPath()),
                _settingsPath,
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        var stamp = ReadSettingsStamp(_settingsPath);
        return stamp is not null && stamp != _loadedSettingsStamp;
    }

    // Empty when the file does not exist; null when it cannot be read right now, in which case
    // the write that follows reports the problem itself.
    private static string? ReadSettingsStamp(string path)
    {
        try
        {
            return FileSettingsWriter.ComputeSha256(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }


    private static JsonObject GetOrCreateObject(JsonObject parent, string name)
    {
        if (parent[name] is JsonObject existing)
        {
            return existing;
        }

        var created = new JsonObject();
        parent[name] = created;
        return created;
    }

    // The installed settings file is writable by administrators only.
    private void ReportSettingsError(Exception exception)
    {
        if (exception is UnauthorizedAccessException)
        {
            ShowStatus(Format("SettingsRequireAdministrator", _settingsPath), StatusKind.Error);
            return;
        }
        ReportFailure(exception, "SettingsSaveFailed");
    }

    // A file that cannot be read is never overwritten: the editor shows the defaults in
    // read-only mode and the error explains what to fix.
    private static ProtectionOptions TryLoadOptions(string settingsPath, out string? error)
    {
        error = null;
        try
        {
            var builder = new ConfigurationBuilder();
            if (File.Exists(settingsPath))
            {
                builder.AddJsonFile(settingsPath, optional: false);
            }
            return builder.Build()
                       .GetSection(ProtectionOptions.SectionName)
                       .Get<ProtectionOptions>()
                   ?? new ProtectionOptions();
        }
        catch (Exception exception) when (
            exception is InvalidDataException or InvalidOperationException or FormatException
                or IOException or UnauthorizedAccessException)
        {
            error = exception.GetBaseException().Message;
            return new ProtectionOptions();
        }
    }

    private string ValidateUpstreamDns()
    {
        if (!IsValidDnsAddress(UpstreamDns))
        {
            return UiStrings.Get("ValidationDnsAddress");
        }
        return IsLocalProxyAddress(UpstreamDns, _options.Tracking.DnsPort)
            ? UiStrings.Get("ValidationDnsLoop")
            : "";
    }

    private static string? DirectoryOf(string path)
    {
        return IsValidAbsolutePath(path) ? Path.GetDirectoryName(path.Trim()) : null;
    }

    public static string ValidateInteger(string value, int minimum, int maximum, string label)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
        {
            return string.Format(CultureInfo.CurrentCulture, UiStrings.Get("ValidationWholeNumber"), label);
        }
        return result < minimum || result > maximum
            ? string.Format(CultureInfo.CurrentCulture, UiStrings.Get("ValidationRange"), label, minimum, maximum)
            : "";
    }

    // Only IP addresses are accepted: the proxy cannot resolve the name of its own upstream.
    public static bool IsValidDnsAddress(string value)
    {
        return DnsEndpointParser.TryParse(value, out _);
    }

    public static bool IsLocalProxyAddress(string upstream, int dnsPort)
    {
        return DnsEndpointParser.TryParse(upstream, out var endpoint) &&
               IPAddress.IsLoopback(endpoint.Address) &&
               endpoint.Port == dnsPort;
    }

    public static bool IsValidAbsolutePath(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }
        try
        {
            return Path.IsPathFullyQualified(value.Trim());
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static bool IsValidDomainName(string value)
    {
        var domain = value.Trim().TrimStart('*', '.').TrimEnd('.');
        return domain.Length is > 0 and <= 253 &&
               !domain.Contains('/') &&
               !domain.Contains('\\') &&
               DomainNameRegex().IsMatch(domain);
    }

    // Parents often paste a whole address: only its host name is blocked.
    public static string ExtractDomain(string value)
    {
        var text = value.Trim();
        if (text.Contains("://", StringComparison.Ordinal) &&
            Uri.TryCreate(text, UriKind.Absolute, out var uri) &&
            uri.Scheme is "http" or "https")
        {
            text = uri.Host;
        }
        return text.TrimStart('*', '.').TrimEnd('.').ToLowerInvariant();
    }

    [GeneratedRegex(
        @"^(?=.{1,253}$)(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]{2,63}$",
        RegexOptions.CultureInvariant,
        1000)]
    private static partial Regex DomainNameRegex();

    private sealed record ValidationProblem(string Message, Action Reveal);
}
