using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Microsoft.Extensions.Configuration;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Tracking;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF;

public sealed partial class MainViewModel : INotifyPropertyChanged, IDataErrorInfo
{
    private const int MaxSettingsBackups = 10;
    private static readonly JsonSerializerOptions IndentedJson = new()
    {
        WriteIndented = true
    };

    private readonly ITrackingMaintenanceService _maintenance;
    private readonly ITaskSchedulerService _taskScheduler;
    private readonly ITrackingQueryService _history;
    private readonly ProtectionOptions _options;
    private readonly Func<string> _resolveSettingsPath;
    private string _settingsPath;
    private string _statusText = UiStrings.Get("Ready");
    private CategorySettingViewModel? _selectedCategory;
    private string _blockedDomain = "";
    private string _taskStatus = UiStrings.Get("ToVerify");
    private string _trackingStatus = UiStrings.Get("Active");
    private string _databaseStatus = UiStrings.Get("ToVerify");
    private string _hostsStatus = UiStrings.Get("Configured");
    private string _selectedLanguage = "it-IT";
    private string _historyDomainFilter = "";
    private string _historyCategoryFilter = "";
    private string _historySourceFilter = "";
    private string _historyStatusFilter = "";
    private string _historyPeriod = "30d";
    private DateTime? _historyDateFrom;
    private DateTime? _historyDateTo;
    private int _historyTotal;
    private int _historyBlocked;
    private int _historyAllowed;
    private int _historyDistinctDomains;
    private int _historyPage = 1;
    private int _historyPageSize = 25;
    private TrackingHistoryItem? _selectedHistoryItem;

    public event PropertyChangedEventHandler? PropertyChanged;

    public MainViewModel()
        : this(() => InstallationPaths.ResolveSettingsPath(AppContext.BaseDirectory))
    {
    }

    public MainViewModel(
        string settingsPath,
        ITaskSchedulerService? taskScheduler = null)
        : this(() => settingsPath, taskScheduler)
    {
    }

    // The path is resolved again after installing or removing the protection: the installed
    // service reads its own protected copy of the settings, not the file next to the UI.
    public MainViewModel(
        Func<string> resolveSettingsPath,
        ITaskSchedulerService? taskScheduler = null)
    {
        _resolveSettingsPath = resolveSettingsPath;
        _settingsPath = Path.GetFullPath(resolveSettingsPath());
        _options = LoadOptions(_settingsPath);
        _selectedLanguage = UiStrings.NormalizeCulture(
            _options.Ui.Language);
        UiStrings.Apply(_selectedLanguage);
        _maintenance = new TrackingMaintenanceService(_options.Tracking);
        _history = new TrackingQueryService(_options.Tracking);
        // Only the CLI may be scheduled: never fall back to the UI executable itself.
        _taskScheduler = taskScheduler ?? new TaskSchedulerService(
            Path.Combine(
                AppContext.BaseDirectory,
                TaskSchedulerService.CliExecutableName));

        RefreshIntervalText = _options.RefreshIntervalMinutes.ToString(
            CultureInfo.InvariantCulture);
        UpstreamDns = _options.Tracking.UpstreamDns;
        DatabasePath = _options.Tracking.DatabasePath;
        BackupDirectory = _options.Tracking.BackupDirectory;
        BackupCountText = _options.Tracking.BackupCount.ToString(
            CultureInfo.InvariantCulture);

        Categories = new ObservableCollection<CategorySettingViewModel>(
            _options.CategoryLists.Select(category =>
                new CategorySettingViewModel
                {
                    Name = category.Key,
                    Enabled = category.Value.Enabled,
                    UrlsText = string.Join(
                        Environment.NewLine,
                        category.Value.Urls)
                }));
        SelectedCategory = Categories.FirstOrDefault();
        History = new ObservableCollection<TrackingHistoryItem>();
        TopHistoryCategories = new ObservableCollection<HistoryAggregate>();
        TopHistoryDomains = new ObservableCollection<HistoryAggregate>();
        HistoryCategories = new ObservableCollection<string>();
        HistorySources = new ObservableCollection<string>();
        HistoryStatusOptions = new ObservableCollection<string>();
        HistoryPeriods = new ObservableCollection<string> { "24h", "7d", "30d", "custom" };
        HistoryDateTo = DateTime.Today.AddDays(1).AddTicks(-1);
        HistoryDateFrom = DateTime.Today.AddDays(-29);
        HistoryStatusOptions.Add(UiStrings.Get("AllStatuses"));
        HistoryStatusOptions.Add(UiStrings.Get("BlockedStatus"));
        HistoryStatusOptions.Add(UiStrings.Get("AllowedStatus"));
        _historyStatusFilter = HistoryStatusOptions[0];
        HistoryCategories.Add(UiStrings.Get("AllCategories"));
        HistorySources.Add(UiStrings.Get("AllSources"));
        _historyCategoryFilter = UiStrings.Get("AllCategories");
        _historySourceFilter = UiStrings.Get("AllSources");

        RefreshStatusCommand = CreateCommand(RefreshStatusAsync);
        IntegrityCommand = CreateCommand(IntegrityAsync);
        BackupCommand = CreateCommand(BackupAsync);
        RepairCommand = CreateCommand(RepairAsync);
        ResetCommand = CreateCommand(ResetAsync);
        InstallTaskCommand = CreateCommand(InstallTaskAsync);
        RemoveTaskCommand = CreateCommand(RemoveTaskAsync);
        SaveSettingsCommand = CreateCommand(SaveSettingsAsync);
        RefreshHistoryCommand = CreateCommand(RefreshHistoryAsync);
        ApplyHistoryFiltersCommand = CreateCommand(RefreshHistoryAsync);
        ResetHistoryFiltersCommand = CreateCommand(ResetHistoryFiltersAsync);
        PreviousHistoryPageCommand = CreateCommand(PreviousHistoryPageAsync);
        NextHistoryPageCommand = CreateCommand(NextHistoryPageAsync);
        ExportHistoryCommand = CreateCommand(ExportHistoryAsync);
        AddCategoryCommand = CreateCommand(AddCategoryAsync);
        RemoveCategoryCommand = CreateCommand(RemoveCategoryAsync);
        AddBlockedDomainCommand = CreateCommand(AddBlockedDomainAsync);
    }

    public string SettingsPath => _settingsPath;

    public string StatusText
    {
        get => _statusText;
        private set
        {
            _statusText = value;
            OnPropertyChanged();
        }
    }

    public string TaskStatus
    {
        get => _taskStatus;
        private set
        {
            _taskStatus = value;
            OnPropertyChanged();
        }
    }

    public string TrackingStatus
    {
        get => _trackingStatus;
        private set
        {
            _trackingStatus = value;
            OnPropertyChanged();
        }
    }

    public string DatabaseStatus
    {
        get => _databaseStatus;
        private set
        {
            _databaseStatus = value;
            OnPropertyChanged();
        }
    }

    public string HostsStatus
    {
        get => _hostsStatus;
        private set
        {
            _hostsStatus = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<CategorySettingViewModel> Categories { get; }
    public ObservableCollection<TrackingHistoryItem> History { get; }
    public ObservableCollection<HistoryAggregate> TopHistoryCategories { get; }
    public ObservableCollection<HistoryAggregate> TopHistoryDomains { get; }
    public ObservableCollection<string> HistoryCategories { get; }
    public ObservableCollection<string> HistorySources { get; }
    public ObservableCollection<string> HistoryStatusOptions { get; }
    public ObservableCollection<string> HistoryPeriods { get; }

    public string HistoryDomainFilter
    {
        get => _historyDomainFilter;
        set { _historyDomainFilter = value; OnPropertyChanged(); }
    }

    public string HistoryCategoryFilter
    {
        get => _historyCategoryFilter;
        set { _historyCategoryFilter = value; OnPropertyChanged(); }
    }

    public string HistorySourceFilter
    {
        get => _historySourceFilter;
        set { _historySourceFilter = value; OnPropertyChanged(); }
    }

    public string HistoryStatusFilter
    {
        get => _historyStatusFilter;
        set { _historyStatusFilter = value; OnPropertyChanged(); }
    }

    public string HistoryPeriod
    {
        get => _historyPeriod;
        set { _historyPeriod = value; OnPropertyChanged(); }
    }

    public DateTime? HistoryDateFrom
    {
        get => _historyDateFrom;
        set { _historyDateFrom = value; OnPropertyChanged(); }
    }

    public DateTime? HistoryDateTo
    {
        get => _historyDateTo;
        set { _historyDateTo = value; OnPropertyChanged(); }
    }

    public int HistoryTotal
    {
        get => _historyTotal;
        private set { _historyTotal = value; OnPropertyChanged(); }
    }

    public int HistoryBlocked
    {
        get => _historyBlocked;
        private set { _historyBlocked = value; OnPropertyChanged(); }
    }

    public int HistoryAllowed
    {
        get => _historyAllowed;
        private set { _historyAllowed = value; OnPropertyChanged(); }
    }

    public int HistoryDistinctDomains
    {
        get => _historyDistinctDomains;
        private set { _historyDistinctDomains = value; OnPropertyChanged(); }
    }

    public int HistoryPage
    {
        get => _historyPage;
        private set { _historyPage = value; OnPropertyChanged(); OnPropertyChanged(nameof(HistoryPageText)); }
    }

    public int HistoryPageSize
    {
        get => _historyPageSize;
        set
        {
            _historyPageSize = Math.Clamp(value, 10, 100);
            HistoryPage = 1;
            OnPropertyChanged();
        }
    }

    public int HistoryTotalPages =>
        Math.Max(1, (int)Math.Ceiling(HistoryTotal / (double)HistoryPageSize));

    public string HistoryPageText =>
        $"{HistoryPage} / {HistoryTotalPages}";

    public TrackingHistoryItem? SelectedHistoryItem
    {
        get => _selectedHistoryItem;
        set { _selectedHistoryItem = value; OnPropertyChanged(); }
    }

    public CategorySettingViewModel? SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            _selectedCategory = value;
            OnPropertyChanged();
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

    public string RefreshIntervalText { get; set; } = "";
    private string _upstreamDns = "";
    private string _databasePath = "";
    private string _backupDirectory = "";
    private string _backupCountText = "";

    public string UpstreamDns
    {
        get => _upstreamDns;
        set
        {
            _upstreamDns = value;
            OnPropertyChanged();
        }
    }

    public string DatabasePath
    {
        get => _databasePath;
        set
        {
            _databasePath = value;
            OnPropertyChanged();
        }
    }

    public string BackupDirectory
    {
        get => _backupDirectory;
        set
        {
            _backupDirectory = value;
            OnPropertyChanged();
        }
    }

    public string BackupCountText
    {
        get => _backupCountText;
        set
        {
            _backupCountText = value;
            OnPropertyChanged();
        }
    }

    public RelayCommand RefreshStatusCommand { get; }
    public RelayCommand IntegrityCommand { get; }
    public RelayCommand BackupCommand { get; }
    public RelayCommand RepairCommand { get; }
    public RelayCommand ResetCommand { get; }
    public RelayCommand InstallTaskCommand { get; }
    public RelayCommand RemoveTaskCommand { get; }
    public RelayCommand SaveSettingsCommand { get; }
    public RelayCommand RefreshHistoryCommand { get; }
    public RelayCommand ApplyHistoryFiltersCommand { get; }
    public RelayCommand ResetHistoryFiltersCommand { get; }
    public RelayCommand PreviousHistoryPageCommand { get; }
    public RelayCommand NextHistoryPageCommand { get; }
    public RelayCommand ExportHistoryCommand { get; }
    public RelayCommand AddCategoryCommand { get; }
    public RelayCommand RemoveCategoryCommand { get; }
    public RelayCommand AddBlockedDomainCommand { get; }

    public static IReadOnlyCollection<string> AvailableLanguages =>
        UiStrings.SupportedCultures;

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
            TaskStatus = UiStrings.Get("ToVerify");
            SaveLanguagePreference(normalized);
            OnPropertyChanged();
        }
    }

    public string Error =>
        ValidateAll();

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
            nameof(BlockedDomain) => string.IsNullOrWhiteSpace(BlockedDomain)
                || IsValidDomainName(BlockedDomain)
                    ? ""
                    : UiStrings.Get("ValidationDomain"),
            _ => ""
        };

    public void SetStatusText(string text)
    {
        StatusText = text;
    }

    public void SetCaptureState(string tab)
    {
        TaskStatus = UiStrings.Get("ToVerify");
        TrackingStatus = UiStrings.Get("Active");
        DatabaseStatus = UiStrings.Get("Available");
        HostsStatus = UiStrings.Get("Configured");
        StatusText = UiStrings.Get("NoErrors");
        HistoryTotal = 3;
        HistoryBlocked = 3;
        HistoryAllowed = 0;
        HistoryDistinctDomains = 3;
        HistoryPage = 1;

        if (tab.Equals("cronologia", StringComparison.OrdinalIgnoreCase))
        {
            History.Clear();
            History.Add(new TrackingHistoryItem
            {
                Timestamp = DateTimeOffset.Now.AddMinutes(-8),
                Domain = "example-adult.test",
                Category = "adult",
                Source = "oisd",
                Blocked = true
            });
            History.Add(new TrackingHistoryItem
            {
                Timestamp = DateTimeOffset.Now.AddMinutes(-21),
                Domain = "casino.example",
                Category = "gambling",
                Source = "hagezi",
                Blocked = true
            });
            History.Add(new TrackingHistoryItem
            {
                Timestamp = DateTimeOffset.Now.AddHours(-2),
                Domain = "malware.example",
                Category = "malware",
                Source = "urlhaus",
                Blocked = true
            });
            TopHistoryCategories.Clear();
            TopHistoryCategories.Add(new HistoryAggregate("adult", 1));
            TopHistoryCategories.Add(new HistoryAggregate("gambling", 1));
            TopHistoryCategories.Add(new HistoryAggregate("malware", 1));
            TopHistoryDomains.Clear();
            TopHistoryDomains.Add(new HistoryAggregate("example-adult.test", 1));
            TopHistoryDomains.Add(new HistoryAggregate("casino.example", 1));
            TopHistoryDomains.Add(new HistoryAggregate("malware.example", 1));
            SelectedHistoryItem = History.FirstOrDefault();
        }
    }

    private async Task RefreshStatusAsync()
    {
        var installed = await _taskScheduler.GetInstallationAsync() != ProtectionInstallation.None;
        TaskStatus = installed
            ? UiStrings.Get("Installed")
            : UiStrings.Get("NotInstalled");
        TrackingStatus = _options.Tracking.Enabled
            ? UiStrings.Get("Active")
            : UiStrings.Get("Inactive");
        var databaseExists = File.Exists(
            Path.GetFullPath(_options.Tracking.DatabasePath));
        DatabaseStatus = databaseExists
            ? UiStrings.Get("Available")
            : UiStrings.Get("ToCreate");
        HostsStatus = _options.UpdateHostsFile
            ? UiStrings.Get("Configured")
            : UiStrings.Get("Disabled");
        StatusText =
            $"{UiStrings.Get("TaskLabel")}: {(installed ? UiStrings.Get("Installed") : UiStrings.Get("NotInstalled"))} | " +
            $"{UiStrings.Get("TrackingLabel")}: {(_options.Tracking.Enabled ? UiStrings.Get("Active") : UiStrings.Get("Inactive"))} | " +
            $"{UiStrings.Get("DatabaseLabel")}: {(databaseExists ? UiStrings.Get("Available") : UiStrings.Get("ToCreate"))} | " +
            $"{UiStrings.Get("HostsLabel")}: {(_options.UpdateHostsFile ? UiStrings.Get("Configured") : UiStrings.Get("Disabled"))}";
    }

    private async Task IntegrityAsync()
    {
        var valid = await _maintenance.IntegrityCheckAsync();
        StatusText = valid
            ? UiStrings.Get("IntegrityOk")
            : UiStrings.Get("IntegrityInvalid");
    }

    private async Task BackupAsync()
    {
        var path = await _maintenance.BackupAsync();
        StatusText = $"{UiStrings.Get("BackupCreated")}:\n{path}";
    }

    private async Task RepairAsync()
    {
        var result = await _maintenance.RepairAsync();
        StatusText = result switch
        {
            SQLiteRecoveryResult.Restored => UiStrings.Get("RepairRestored"),
            SQLiteRecoveryResult.Recreated => UiStrings.Get("RepairRecreated"),
            _ => UiStrings.Get("RepairOk")
        };
    }

    private async Task ResetAsync()
    {
        var confirmed = MessageBox.Show(
            UiStrings.Get("ResetConfirm"),
            "ParentalControl",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirmed != MessageBoxResult.Yes)
        {
            return;
        }

        await _maintenance.ResetAsync();
        StatusText = UiStrings.Get("ResetOk");
    }

    private async Task InstallTaskAsync()
    {
        try
        {
            var installed = await _taskScheduler.InstallAsync();
            StatusText = installed
                ? UiStrings.Get("TaskInstalledOk")
                : UiStrings.Get("TaskInstallFailed");
        }
        catch (FileNotFoundException)
        {
            StatusText = UiStrings.Get("CliNotFound");
        }
        finally
        {
            _settingsPath = Path.GetFullPath(_resolveSettingsPath());
        }
    }

    private async Task RemoveTaskAsync()
    {
        try
        {
            var removed = await _taskScheduler.RemoveAsync();
            StatusText = removed
                ? UiStrings.Get("TaskRemovedOk")
                : UiStrings.Get("TaskRemoveFailed");
        }
        catch (FileNotFoundException)
        {
            StatusText = UiStrings.Get("CliNotFound");
        }
        finally
        {
            _settingsPath = Path.GetFullPath(_resolveSettingsPath());
        }
    }

    private void SaveLanguagePreference(string culture)
    {
        try
        {
            var root = ReadSettings();
            var parental = GetOrCreateObject(root, "ParentalControl");
            GetOrCreateObject(parental, "Ui")["Language"] = culture;
            WriteSettings(root, keepBackup: false);
            _options.Ui.Language = culture;
            StatusText = UiStrings.Get("NoErrors");
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            ReportSettingsError(exception);
        }
    }

    private Task SaveSettingsAsync()
    {
        var error = ValidateAll();
        if (!string.IsNullOrEmpty(error))
        {
            StatusText = error;
            return Task.CompletedTask;
        }

        try
        {
            WriteSettings(BuildSettingsDocument(), keepBackup: true);
            StatusText = $"{UiStrings.Get("SettingsSaved")}:\n{_settingsPath}";
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            ReportSettingsError(exception);
        }
        return Task.CompletedTask;
    }

    // The local DNS port is not editable: Windows only queries adapter DNS servers on port 53,
    // so any value already present in the file is preserved as is.
    private JsonObject BuildSettingsDocument()
    {
        var root = ReadSettings();
        var parental = GetOrCreateObject(root, "ParentalControl");
        parental["RefreshIntervalMinutes"] =
            int.Parse(RefreshIntervalText, CultureInfo.InvariantCulture);
        parental["UpdateHostsFile"] = true;
        parental["BlockedDomains"] = new JsonArray(
            _options.BlockedDomains
                .Select(domain => JsonValue.Create(domain))
                .ToArray());

        var tracking = GetOrCreateObject(parental, "Tracking");
        tracking[nameof(UpstreamDns)] = UpstreamDns.Trim();
        tracking[nameof(DatabasePath)] = DatabasePath.Trim();
        tracking[nameof(BackupDirectory)] = BackupDirectory.Trim();
        tracking["BackupCount"] =
            int.Parse(BackupCountText, CultureInfo.InvariantCulture);
        tracking.Remove("SchemaVersion");

        GetOrCreateObject(parental, "Ui")["Language"] = SelectedLanguage;

        var categoryLists = new JsonObject();
        foreach (var category in Categories)
        {
            var name = category.Name.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }
            categoryLists[name] = new JsonObject
            {
                ["Enabled"] = category.Enabled,
                ["Urls"] = new JsonArray(
                    category.UrlsText
                        .Split(
                            ['\r', '\n'],
                            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select(url => JsonValue.Create(url))
                        .ToArray())
            };
        }
        parental["CategoryLists"] = categoryLists;
        return root;
    }

    private JsonObject ReadSettings()
    {
        return File.Exists(_settingsPath)
            ? JsonNode.Parse(File.ReadAllText(_settingsPath)) as JsonObject
              ?? new JsonObject()
            : new JsonObject();
    }

    // The file is replaced atomically, so the service never reads a half-written
    // configuration; the previous version is kept as a timestamped backup.
    private void WriteSettings(JsonObject root, bool keepBackup)
    {
        if (keepBackup && File.Exists(_settingsPath))
        {
            var stamp = DateTime.UtcNow.ToString(
                "yyyyMMdd-HHmmss-fff",
                CultureInfo.InvariantCulture);
            File.Copy(_settingsPath, $"{_settingsPath}.backup-{stamp}", overwrite: true);
            PruneSettingsBackups();
        }

        var temporaryPath = _settingsPath + ".tmp";
        File.WriteAllText(temporaryPath, root.ToJsonString(IndentedJson));
        try
        {
            File.Move(temporaryPath, _settingsPath, overwrite: true);
        }
        catch
        {
            File.Delete(temporaryPath);
            throw;
        }
    }

    private void PruneSettingsBackups()
    {
        var directory = Path.GetDirectoryName(_settingsPath);
        if (directory is null)
        {
            return;
        }

        foreach (var backup in Directory
                     .GetFiles(directory, Path.GetFileName(_settingsPath) + ".backup-*")
                     .OrderByDescending(path => path, StringComparer.Ordinal)
                     .Skip(MaxSettingsBackups))
        {
            File.Delete(backup);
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

    private async Task RefreshHistoryAsync()
    {
        try
        {
            if (HistoryCategories.Count == 1)
            {
                foreach (var category in await _history.ReadFilterOptionsAsync("category"))
                {
                    if (!HistoryCategories.Contains(category))
                    {
                        HistoryCategories.Add(category);
                    }
                }
            }
            if (HistorySources.Count == 1)
            {
                foreach (var source in await _history.ReadFilterOptionsAsync("source"))
                {
                    if (!HistorySources.Contains(source))
                    {
                        HistorySources.Add(source);
                    }
                }
            }

            var result = await _history.QueryAsync(
                BuildHistoryFilter(DateTimeOffset.UtcNow),
                HistoryPageSize,
                (HistoryPage - 1) * HistoryPageSize);

            History.Clear();
            foreach (var record in result.Records)
            {
                History.Add(ToHistoryItem(record));
            }

            HistoryTotal = result.Summary.Total;
            HistoryBlocked = result.Summary.Blocked;
            HistoryAllowed = result.Summary.Allowed;
            HistoryDistinctDomains = result.Summary.DistinctDomains;
            TopHistoryCategories.Clear();
            foreach (var aggregate in result.TopCategories)
            {
                TopHistoryCategories.Add(aggregate);
            }
            TopHistoryDomains.Clear();
            foreach (var aggregate in result.TopDomains)
            {
                TopHistoryDomains.Add(aggregate);
            }

            if (HistoryPage > HistoryTotalPages)
            {
                HistoryPage = HistoryTotalPages;
                await RefreshHistoryAsync();
                return;
            }

            SelectedHistoryItem = History.FirstOrDefault();
            OnPropertyChanged(nameof(HistoryTotalPages));
            OnPropertyChanged(nameof(HistoryPageText));
            StatusText = $"{UiStrings.Get("HistoryLoaded")}: {HistoryTotal}";
        }
        catch (Exception exception)
        {
            StatusText = $"{UiStrings.Get("HistoryLoadError")}: {exception.Message}";
        }
    }

    private (DateTimeOffset Since, DateTimeOffset Until) ResolveHistoryPeriod(
        DateTimeOffset now)
    {
        if (HistoryPeriod == "custom")
        {
            var from = HistoryDateFrom.HasValue
                ? new DateTimeOffset(
                    DateTime.SpecifyKind(HistoryDateFrom.Value.Date, DateTimeKind.Local))
                : now.AddDays(-30);
            var to = HistoryDateTo.HasValue
                ? new DateTimeOffset(
                    DateTime.SpecifyKind(
                        HistoryDateTo.Value.Date.AddDays(1).AddTicks(-1),
                        DateTimeKind.Local))
                : now;
            return (from.ToUniversalTime(), to.ToUniversalTime());
        }

        var days = HistoryPeriod switch
        {
            "24h" => 1,
            "7d" => 7,
            _ => 30
        };
        return (now.AddDays(-days), now);
    }

    private bool? ResolveHistoryStatus()
    {
        if (string.Equals(
            HistoryStatusFilter,
            UiStrings.Get("BlockedStatus"),
            StringComparison.Ordinal))
        {
            return true;
        }
        if (string.Equals(
            HistoryStatusFilter,
            UiStrings.Get("AllowedStatus"),
            StringComparison.Ordinal))
        {
            return false;
        }
        return null;
    }

    private Task ResetHistoryFiltersAsync()
    {
        HistoryDomainFilter = "";
        HistoryCategoryFilter = UiStrings.Get("AllCategories");
        HistorySourceFilter = UiStrings.Get("AllSources");
        HistoryStatusFilter = UiStrings.Get("AllStatuses");
        HistoryPeriod = "30d";
        HistoryDateFrom = DateTime.Today.AddDays(-29);
        HistoryDateTo = DateTime.Today.AddDays(1).AddTicks(-1);
        HistoryPage = 1;
        return RefreshHistoryAsync();
    }

    private Task PreviousHistoryPageAsync()
    {
        if (HistoryPage <= 1)
        {
            return Task.CompletedTask;
        }
        HistoryPage--;
        return RefreshHistoryAsync();
    }

    private Task NextHistoryPageAsync()
    {
        if (HistoryPage >= HistoryTotalPages)
        {
            return Task.CompletedTask;
        }
        HistoryPage++;
        return RefreshHistoryAsync();
    }

    private async Task ExportHistoryAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = UiStrings.Get("ExportHistory"),
            Filter = "CSV (*.csv)|*.csv",
            FileName = string.Create(
                CultureInfo.InvariantCulture,
                $"parentalcontrol-history-{DateTime.Now:yyyyMMdd-HHmmss}.csv")
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var records = await _history.ExportAsync(
            BuildHistoryFilter(DateTimeOffset.UtcNow));
        await File.WriteAllTextAsync(
            dialog.FileName,
            BuildHistoryCsv(records.Select(ToHistoryItem)),
            Encoding.UTF8);
        StatusText = $"{UiStrings.Get("HistoryExported")}: {dialog.FileName} ({records.Count})";
    }

    public HistoryFilter BuildHistoryFilter(DateTimeOffset now)
    {
        var (since, until) = ResolveHistoryPeriod(now);
        return new HistoryFilter(
            since,
            until,
            HistoryDomainFilter,
            string.Equals(
                HistoryCategoryFilter,
                UiStrings.Get("AllCategories"),
                StringComparison.Ordinal)
                ? null
                : HistoryCategoryFilter,
            string.Equals(
                HistorySourceFilter,
                UiStrings.Get("AllSources"),
                StringComparison.Ordinal)
                ? null
                : HistorySourceFilter,
            ResolveHistoryStatus());
    }

    private static TrackingHistoryItem ToHistoryItem(TrackingRecord record)
    {
        return new TrackingHistoryItem
        {
            Timestamp = record.Timestamp,
            Domain = record.Domain,
            Category = record.Category,
            Source = record.Source,
            Blocked = record.Blocked
        };
    }

    public static string BuildHistoryCsv(
        IEnumerable<TrackingHistoryItem> items)
    {
        var builder = new StringBuilder();
        builder.AppendLine(
            "\"Timestamp\",\"Domain\",\"Category\",\"Source\",\"Blocked\"");
        foreach (var item in items)
        {
            builder.AppendLine(
                $"\"{EscapeCsv(item.Timestamp.ToString("O", CultureInfo.InvariantCulture))}\"," +
                $"\"{EscapeCsv(item.Domain)}\"," +
                $"\"{EscapeCsv(item.Category)}\"," +
                $"\"{EscapeCsv(item.Source)}\"," +
                $"\"{item.Blocked}\"");
        }
        return builder.ToString();
    }

    private static string EscapeCsv(string value)
    {
        // Domains come from DNS queries: neutralize values that spreadsheet applications
        // would otherwise evaluate as formulas (CSV injection).
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }
        return value.Replace("\"", "\"\"");
    }

    private Task AddCategoryAsync()
    {
        var category = new CategorySettingViewModel
        {
            Name = "new-category",
            Enabled = false,
            UrlsText = ""
        };
        Categories.Add(category);
        SelectedCategory = category;
        return Task.CompletedTask;
    }

    private Task RemoveCategoryAsync()
    {
        if (SelectedCategory is not null)
        {
            Categories.Remove(SelectedCategory);
            SelectedCategory = Categories.FirstOrDefault();
        }
        return Task.CompletedTask;
    }

    private Task AddBlockedDomainAsync()
    {
        if (!IsValidDomainName(BlockedDomain))
        {
            return Task.CompletedTask;
        }

        var configured = _options.BlockedDomains.ToHashSet(
            StringComparer.OrdinalIgnoreCase);
        if (configured.Add(BlockedDomain.Trim()))
        {
            _options.BlockedDomains = configured.ToArray();
            StatusText = $"{UiStrings.Get("BlockedDomainAdded")}: {BlockedDomain.Trim()}";
            BlockedDomain = "";
        }
        return Task.CompletedTask;
    }

    private string ValidateAll()
    {
        var errors = new[]
        {
            this[nameof(RefreshIntervalText)],
            this[nameof(UpstreamDns)],
            this[nameof(DatabasePath)],
            this[nameof(BackupDirectory)],
            this[nameof(BackupCountText)]
        }.Where(error => !string.IsNullOrEmpty(error));
        var categoryErrors = Categories
            .SelectMany(category => category.ValidationErrors)
            .FirstOrDefault(error => !string.IsNullOrEmpty(error));
        return string.Join(
            Environment.NewLine,
            errors.Append(categoryErrors ?? ""));
    }

    public static string ValidateInteger(
        string value,
        int minimum,
        int maximum,
        string label)
    {
        if (!int.TryParse(
                value,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var result))
        {
            return string.Format(
                CultureInfo.CurrentCulture,
                UiStrings.Get("ValidationWholeNumber"),
                label);
        }
        return result < minimum || result > maximum
            ? string.Format(
                CultureInfo.CurrentCulture,
                UiStrings.Get("ValidationRange"),
                label,
                minimum,
                maximum)
            : "";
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
        catch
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

    [GeneratedRegex(
        @"^(?=.{1,253}$)(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]{2,63}$",
        RegexOptions.CultureInvariant,
        "1000")]
    private static partial Regex DomainNameRegex();

    private static ProtectionOptions LoadOptions(string settingsPath)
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

    private RelayCommand CreateCommand(Func<Task> execute)
    {
        return new RelayCommand(execute, ReportError);
    }

    private void ReportError(Exception exception)
    {
        StatusText = $"{UiStrings.Get("OperationFailed")}: {exception.Message}";
    }

    // The installed settings file is writable by administrators only.
    private void ReportSettingsError(Exception exception)
    {
        if (exception is UnauthorizedAccessException)
        {
            StatusText = $"{UiStrings.Get("SettingsRequireAdministrator")}:\n{_settingsPath}";
            return;
        }
        ReportError(exception);
    }

    private void OnPropertyChanged(
        [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
    }
}

public sealed class CategorySettingViewModel : INotifyPropertyChanged, IDataErrorInfo
{
    private string _name = "";
    private bool _enabled;
    private string _urlsText = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name
    {
        get => _name;
        set
        {
            _name = value;
            OnPropertyChanged();
        }
    }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            OnPropertyChanged();
        }
    }

    public string UrlsText
    {
        get => _urlsText;
        set
        {
            _urlsText = value;
            OnPropertyChanged();
        }
    }

    public IEnumerable<string> ValidationErrors
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                yield return UiStrings.Get("ValidationCategoryName");
            }
            foreach (var url in InvalidUrls(UrlsText))
            {
                yield return FormatInvalidUrl(url);
            }
        }
    }

    public string Error =>
        string.Join(
            Environment.NewLine,
            ValidationErrors);

    public string this[string columnName] =>
        columnName switch
        {
            nameof(Name) when string.IsNullOrWhiteSpace(Name)
                => UiStrings.Get("ValidationCategoryName"),
            nameof(UrlsText) => InvalidUrls(UrlsText)
                .Select(FormatInvalidUrl)
                .FirstOrDefault() ?? "",
            _ => ""
        };

    private static IEnumerable<string> InvalidUrls(string value)
    {
        return value
            .Split(
                ['\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(url =>
                !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("http" or "https"));
    }

    private static string FormatInvalidUrl(string url)
    {
        return string.Format(
            CultureInfo.CurrentCulture,
            UiStrings.Get("ValidationCategoryUrl"),
            url);
    }

    private void OnPropertyChanged(
        [CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
    }
}

public sealed class TrackingHistoryItem
{
    public DateTimeOffset Timestamp { get; init; }
    public string Domain { get; init; } = "";
    public string Category { get; init; } = "";
    public string Source { get; init; } = "";
    public bool Blocked { get; init; }
}

// Executes an asynchronous action without overlapping runs: the command is disabled while it
// runs and failures are reported through onError instead of being lost in a discarded Task.
public sealed class RelayCommand(
    Func<Task> execute,
    Action<Exception>? onError = null) : ICommand
{
    private bool _isExecuting;

    public event EventHandler? CanExecuteChanged;

    public bool IsExecuting => _isExecuting;

    public bool CanExecute(object? parameter) => !_isExecuting;

    public void Execute(object? parameter)
    {
        _ = ExecuteAsync();
    }

    public async Task ExecuteAsync()
    {
        if (_isExecuting)
        {
            return;
        }

        SetExecuting(true);
        try
        {
            await execute();
        }
        catch (Exception exception) when (onError is not null)
        {
            onError(exception);
        }
        finally
        {
            SetExecuting(false);
        }
    }

    private void SetExecuting(bool value)
    {
        _isExecuting = value;
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
