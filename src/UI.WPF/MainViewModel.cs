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
    private readonly TrackingMaintenanceService _maintenance;
    private readonly TaskSchedulerService _taskScheduler;
    private readonly ProtectionOptions _options;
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
    {
        _options = LoadOptions();
        _selectedLanguage = UiStrings.NormalizeCulture(
            _options.Ui.Language);
        UiStrings.Apply(_selectedLanguage);
        _maintenance = new TrackingMaintenanceService(_options.Tracking);
        var cliExecutable = Path.Combine(
            AppContext.BaseDirectory,
            "ParentalControl.exe");
        _taskScheduler = new TaskSchedulerService(
            File.Exists(cliExecutable)
                ? cliExecutable
                : Environment.ProcessPath);

        RefreshIntervalText = _options.RefreshIntervalMinutes.ToString(
            CultureInfo.InvariantCulture);
        DnsPortText = _options.Tracking.DnsPort.ToString(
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

        RefreshStatusCommand = new RelayCommand(RefreshStatusAsync);
        IntegrityCommand = new RelayCommand(IntegrityAsync);
        BackupCommand = new RelayCommand(BackupAsync);
        RepairCommand = new RelayCommand(RepairAsync);
        ResetCommand = new RelayCommand(ResetAsync);
        InstallTaskCommand = new RelayCommand(InstallTaskAsync);
        RemoveTaskCommand = new RelayCommand(RemoveTaskAsync);
        SaveSettingsCommand = new RelayCommand(SaveSettingsAsync);
        RefreshHistoryCommand = new RelayCommand(RefreshHistoryAsync);
        ApplyHistoryFiltersCommand = new RelayCommand(RefreshHistoryAsync);
        ResetHistoryFiltersCommand = new RelayCommand(ResetHistoryFiltersAsync);
        PreviousHistoryPageCommand = new RelayCommand(PreviousHistoryPageAsync);
        NextHistoryPageCommand = new RelayCommand(NextHistoryPageAsync);
        ExportHistoryCommand = new RelayCommand(ExportHistoryAsync);
        AddCategoryCommand = new RelayCommand(AddCategoryAsync);
        RemoveCategoryCommand = new RelayCommand(RemoveCategoryAsync);
        AddBlockedDomainCommand = new RelayCommand(AddBlockedDomainAsync);
    }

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
    private string _dnsPortText = "";
    private string _upstreamDns = "";
    private string _databasePath = "";
    private string _backupDirectory = "";
    private string _backupCountText = "";

    public string DnsPortText
    {
        get => _dnsPortText;
        set
        {
            _dnsPortText = value;
            OnPropertyChanged();
        }
    }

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

    public ICommand RefreshStatusCommand { get; }
    public ICommand IntegrityCommand { get; }
    public ICommand BackupCommand { get; }
    public ICommand RepairCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand InstallTaskCommand { get; }
    public ICommand RemoveTaskCommand { get; }
    public ICommand SaveSettingsCommand { get; }
    public ICommand RefreshHistoryCommand { get; }
    public ICommand ApplyHistoryFiltersCommand { get; }
    public ICommand ResetHistoryFiltersCommand { get; }
    public ICommand PreviousHistoryPageCommand { get; }
    public ICommand NextHistoryPageCommand { get; }
    public ICommand ExportHistoryCommand { get; }
    public ICommand AddCategoryCommand { get; }
    public ICommand RemoveCategoryCommand { get; }
    public ICommand AddBlockedDomainCommand { get; }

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
            _ = SaveLanguagePreferenceAsync(normalized);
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
            nameof(DnsPortText) => ValidateInteger(
                DnsPortText,
                1,
                65535,
                UiStrings.Get("ValidationDnsPort")),
            nameof(UpstreamDns) => IsValidDnsAddress(UpstreamDns)
                ? ""
                : UiStrings.Get("ValidationDnsAddress"),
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
        var installed = await _taskScheduler.IsInstalledAsync();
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
        var repaired = await _maintenance.RepairAsync();
        StatusText = repaired
            ? UiStrings.Get("RepairOk")
            : UiStrings.Get("RepairFailed");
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
        var installed = await _taskScheduler.InstallAsync();
        StatusText = installed
            ? UiStrings.Get("TaskInstalledOk")
            : UiStrings.Get("TaskInstallFailed");
    }

    private async Task RemoveTaskAsync()
    {
        var removed = await _taskScheduler.RemoveAsync();
        StatusText = removed
            ? UiStrings.Get("TaskRemovedOk")
            : UiStrings.Get("TaskRemoveFailed");
    }

    private async Task SaveLanguagePreferenceAsync(string culture)
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "appsettings.json");
        JsonObject root;
        if (File.Exists(path))
        {
            root = JsonNode.Parse(await File.ReadAllTextAsync(path))
                   as JsonObject
                   ?? new JsonObject();
        }
        else
        {
            root = new JsonObject();
        }

        var parental = root["ParentalControl"] as JsonObject
                       ?? new JsonObject();
        var ui = parental["Ui"] as JsonObject
                 ?? new JsonObject();
        ui["Language"] = culture;
        parental["Ui"] = ui;
        root["ParentalControl"] = parental;
        await File.WriteAllTextAsync(
            path,
            root.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true
            }));
        _options.Ui.Language = culture;
        StatusText = UiStrings.Get("NoErrors");
    }

    private async Task SaveSettingsAsync()
    {
        var error = ValidateAll();
        if (!string.IsNullOrEmpty(error))
        {
            StatusText = error;
            return;
        }

        var path = Path.Combine(
            AppContext.BaseDirectory,
            "appsettings.json");
        JsonObject root;
        if (File.Exists(path))
        {
            root = JsonNode.Parse(await File.ReadAllTextAsync(path))
                   as JsonObject
                   ?? new JsonObject();
        }
        else
        {
            root = new JsonObject();
        }

        var parental = root["ParentalControl"] as JsonObject
                       ?? new JsonObject();
        parental["RefreshIntervalMinutes"] =
            int.Parse(RefreshIntervalText, CultureInfo.InvariantCulture);
        parental["UpdateHostsFile"] = true;
        parental["BlockedDomains"] = new JsonArray(
            _options.BlockedDomains
                .Select(domain => JsonValue.Create(domain))
                .ToArray());

        var tracking = parental["Tracking"] as JsonObject
                       ?? new JsonObject();
        tracking["DnsPort"] =
            int.Parse(DnsPortText, CultureInfo.InvariantCulture);
        tracking[nameof(UpstreamDns)] = UpstreamDns.Trim();
        tracking[nameof(DatabasePath)] = DatabasePath.Trim();
        tracking[nameof(BackupDirectory)] = BackupDirectory.Trim();
        tracking["BackupCount"] =
            int.Parse(BackupCountText, CultureInfo.InvariantCulture);
        tracking["SchemaVersion"] = _options.Tracking.SchemaVersion;
        parental["Tracking"] = tracking;

        var ui = parental["Ui"] as JsonObject
                 ?? new JsonObject();
        ui["Language"] = SelectedLanguage;
        parental["Ui"] = ui;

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
        root["ParentalControl"] = parental;

        var backup = path + ".backup-" +
                     DateTime.UtcNow.ToString(
                         "yyyyMMdd-HHmmss",
                         CultureInfo.InvariantCulture);
        if (File.Exists(path))
        {
            File.Copy(path, backup, overwrite: false);
        }
        await File.WriteAllTextAsync(
            path,
            root.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true
            }));
        StatusText = $"{UiStrings.Get("SettingsSaved")}:\n{path}";
    }

    private async Task RefreshHistoryAsync()
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            var (since, until) = ResolveHistoryPeriod(now);
            var blocked = ResolveHistoryStatus();

            await using var store = new SQLiteTrackingStore(_options.Tracking);
            await store.InitializeAsync();

            if (HistoryCategories.Count == 1)
            {
                foreach (var category in await store.ReadFilterOptionsAsync("category"))
                {
                    if (!HistoryCategories.Contains(category))
                    {
                        HistoryCategories.Add(category);
                    }
                }
            }
            if (HistorySources.Count == 1)
            {
                foreach (var source in await store.ReadFilterOptionsAsync("source"))
                {
                    if (!HistorySources.Contains(source))
                    {
                        HistorySources.Add(source);
                    }
                }
            }

            var categoryFilter = string.Equals(
                HistoryCategoryFilter,
                UiStrings.Get("AllCategories"),
                StringComparison.Ordinal)
                ? null
                : HistoryCategoryFilter;
            var sourceFilter = string.Equals(
                HistorySourceFilter,
                UiStrings.Get("AllSources"),
                StringComparison.Ordinal)
                ? null
                : HistorySourceFilter;

            var result = await store.QueryAttemptsAsync(
                since,
                until,
                HistoryDomainFilter,
                categoryFilter,
                sourceFilter,
                blocked,
                HistoryPageSize,
                (HistoryPage - 1) * HistoryPageSize);

            History.Clear();
            foreach (var record in result.Records)
            {
                History.Add(new TrackingHistoryItem
                {
                    Timestamp = record.Timestamp,
                    Domain = record.Domain,
                    Category = record.Category,
                    Source = record.Source,
                    Blocked = record.Blocked
                });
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
            FileName = $"parentalcontrol-history-{DateTime.Now:yyyyMMdd-HHmmss}.csv"
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var (since, until) = ResolveHistoryPeriod(now);
        var blocked = ResolveHistoryStatus();
        var categoryFilter = string.Equals(
            HistoryCategoryFilter,
            UiStrings.Get("AllCategories"),
            StringComparison.Ordinal)
            ? null
            : HistoryCategoryFilter;
        var sourceFilter = string.Equals(
            HistorySourceFilter,
            UiStrings.Get("AllSources"),
            StringComparison.Ordinal)
            ? null
            : HistorySourceFilter;

        await using var store = new SQLiteTrackingStore(_options.Tracking);
        await store.InitializeAsync();
        var result = await store.QueryAttemptsAsync(
            since,
            until,
            HistoryDomainFilter,
            categoryFilter,
            sourceFilter,
            blocked,
            500,
            0);

        var csv = BuildHistoryCsv(result.Records.Select(record =>
            new TrackingHistoryItem
            {
                Timestamp = record.Timestamp,
                Domain = record.Domain,
                Category = record.Category,
                Source = record.Source,
                Blocked = record.Blocked
            }));

        await File.WriteAllTextAsync(
            dialog.FileName,
            csv,
            Encoding.UTF8);
        StatusText = $"{UiStrings.Get("HistoryExported")}: {dialog.FileName}";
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
                $"\"{EscapeCsv(item.Timestamp.ToString("O"))}\"," +
                $"\"{EscapeCsv(item.Domain)}\"," +
                $"\"{EscapeCsv(item.Category)}\"," +
                $"\"{EscapeCsv(item.Source)}\"," +
                $"\"{item.Blocked}\"");
        }
        return builder.ToString();
    }

    private static string EscapeCsv(string value)
    {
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
            this[nameof(DnsPortText)],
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
            return $"{label} must be a whole number.";
        }
        return result < minimum || result > maximum
            ? $"{label} must be between {minimum} and {maximum}."
            : "";
    }

    public static bool IsValidDnsAddress(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }
        if (IPAddress.TryParse(value.Trim(), out _))
        {
            return true;
        }
        return IsValidDomainName(value.Trim());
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

    private static ProtectionOptions LoadOptions()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "appsettings.json");
        var builder = new ConfigurationBuilder();
        if (File.Exists(path))
        {
            builder.SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false);
        }
        return builder.Build()
            .GetSection(ProtectionOptions.SectionName)
            .Get<ProtectionOptions>()
            ?? new ProtectionOptions();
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
                yield return "Category name is required.";
            }
            foreach (var url in UrlsText.Split(
                         ['\r', '\n'],
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                    uri.Scheme is not ("http" or "https"))
                {
                    yield return $"Invalid category URL: {url}";
                }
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
                => "Category name is required.",
            nameof(UrlsText) => ValidateUrls(UrlsText),
            _ => ""
        };

    private static string ValidateUrls(string value)
    {
        foreach (var url in value.Split(
                     ['\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("http" or "https"))
            {
                return $"Invalid category URL: {url}";
            }
        }
        return "";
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

public sealed class RelayCommand(Func<Task> execute) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter)
    {
        _ = execute();
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
