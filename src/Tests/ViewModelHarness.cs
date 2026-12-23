using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ParentalControl.Management;
using ParentalControl.Tracking;
using ParentalControl.UI;

namespace ParentalControl.Tests;

// Builds a MainViewModel whose every dependency is a fake: no dialog, process, network
// probe, user profile or installed protection of the real computer is ever touched.
internal sealed class ViewModelHarness : IDisposable
{
    public ViewModelHarness()
    {
        SettingsPath = Directory.Combine("appsettings.json");
        PreferencesPath = Directory.Combine(Path.Combine("profile", "ui-preferences.json"));
        // By default waiting only moves the clock, so polling loops end at once.
        Delay = (delay, _) =>
        {
            Now += delay;
            return Task.CompletedTask;
        };
        WriteSettings();
    }

    public TemporaryDirectory Directory { get; } = new();
    public string SettingsPath { get; }
    public string PreferencesPath { get; }
    public FakeTaskScheduler Scheduler { get; } = new();
    public FakeDialogs Dialogs { get; } = new();
    public FakeSession Session { get; } = new();
    public FakeAccounts Accounts { get; } = new();
    public FakeDnsProbe Dns { get; } = new();
    public FakeTheme Theme { get; } = new();
    public FakeHistory? History { get; set; }
    public ITrackingMaintenanceService? Maintenance { get; set; }
    public Func<string>? ResolveSettingsPath { get; set; }
    // The settings shipped with the interface, as JSON; none by default.
    public string? DefaultSettings { get; set; }
    public string? StartupLanguage { get; set; }
    public string? StartupTheme { get; set; }
    public bool CanModify { get; set; } = true;
    // Saves directly, as on Windows, unless a test chooses the elevated save of Linux and macOS.
    public ISettingsWriter? SettingsWriter { get; set; }
    public DateTimeOffset Now { get; set; } = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    public Func<TimeSpan, CancellationToken, Task> Delay { get; set; }

    public MainViewModel Create()
    {
        return new MainViewModel(new MainViewModelServices
        {
            ResolveSettingsPath = () => ResolveSettingsPath?.Invoke() ?? SettingsPath,
            OpenDefaultSettings = () => DefaultSettings is null
                ? null
                : new MemoryStream(Encoding.UTF8.GetBytes(DefaultSettings)),
            TaskScheduler = Scheduler,
            Dialogs = Dialogs,
            Session = Session,
            Accounts = Accounts,
            Preferences = new UserPreferences(PreferencesPath),
            Theme = Theme,
            DnsProbe = Dns,
            StartupLanguage = StartupLanguage,
            StartupTheme = StartupTheme,
            CanModifySettings = path => CanModify && InstallationPaths.CanModifySettings(path),
            SettingsWriter = SettingsWriter ?? DirectSettingsWriter.Instance,
            CreateMaintenance = options => Maintenance ?? new TrackingMaintenanceService(options),
            CreateHistory = options => (ITrackingQueryService?)History ?? new TrackingQueryService(options),
            UtcNow = () => Now,
            Delay = (delay, cancellationToken) => Delay(delay, cancellationToken)
        });
    }

    public void WriteSettings(Action<JsonObject>? customize = null)
    {
        var categories = new JsonObject();
        // Deliberately not in display order: the editor sorts the predefined categories.
        foreach (var name in new[] { "tracking", "social", "fakenews", "malware", "gambling", "adult" })
        {
            categories[name] = new JsonObject
            {
                ["Enabled"] = false,
                ["Urls"] = new JsonArray(JsonValue.Create($"https://lists.example/{name}.txt"))
            };
        }
        categories["adult"]!["Notes"] = "kept";

        var root = new JsonObject
        {
            ["Custom"] = "kept",
            ["ParentalControl"] = new JsonObject
            {
                ["BlockedDomains"] = new JsonArray(),
                ["CategoryLists"] = categories,
                ["RefreshIntervalMinutes"] = 60,
                ["UpdateHostsFile"] = true,
                ["Tracking"] = new JsonObject
                {
                    ["Enabled"] = true,
                    ["DatabasePath"] = Directory.Combine("tracking.db"),
                    ["BackupDirectory"] = Directory.Combine("backups"),
                    ["BackupCount"] = 3,
                    ["SchemaVersion"] = 2,
                    ["DnsPort"] = 5300,
                    ["UpstreamDns"] = "1.1.1.1"
                },
                ["Ui"] = new JsonObject { ["Language"] = "it-IT" }
            }
        };
        customize?.Invoke(root);
        File.WriteAllText(SettingsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    public JsonNode ReadSettings()
    {
        return JsonNode.Parse(File.ReadAllText(SettingsPath))!;
    }

    public void Dispose()
    {
        foreach (var file in System.IO.Directory.GetFiles(Directory.Path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
        Directory.Dispose();
    }
}

internal sealed class FakeTaskScheduler : ITaskSchedulerService
{
    public ProtectionInstallation Installation { get; set; }
    public Exception? Failure { get; set; }
    // Thrown by InstallAsync and RemoveAsync, as when the CLI fails or the administrator declines.
    public Exception? ChangeFailure { get; set; }
    public Action? OnInstall { get; set; }
    public Action? OnRemove { get; set; }
    public int InstallCalls { get; private set; }
    public int RemoveCalls { get; private set; }
    public int QueryCalls { get; private set; }

    public Task<ProtectionInstallation> GetInstallationAsync(CancellationToken cancellationToken = default)
    {
        QueryCalls++;
        return Failure is null
            ? Task.FromResult(Installation)
            : Task.FromException<ProtectionInstallation>(Failure);
    }

    public Task InstallAsync(CancellationToken cancellationToken = default)
    {
        InstallCalls++;
        if ((Failure ?? ChangeFailure) is { } failure)
        {
            return Task.FromException(failure);
        }
        OnInstall?.Invoke();
        return Task.CompletedTask;
    }

    public Task RemoveAsync(CancellationToken cancellationToken = default)
    {
        RemoveCalls++;
        if ((Failure ?? ChangeFailure) is { } failure)
        {
            return Task.FromException(failure);
        }
        OnRemove?.Invoke();
        return Task.CompletedTask;
    }
}

internal sealed class FakeDialogs : IUserDialogs
{
    public bool ConfirmAnswer { get; set; }
    public SaveChangesChoice SaveChoice { get; set; } = SaveChangesChoice.Cancel;
    public string? SaveFilePath { get; set; }
    public string? FolderPath { get; set; }
    public List<string> Confirmations { get; } = [];
    public List<(string Message, string Details)> ShownDetails { get; } = [];
    public int SaveQuestions { get; private set; }
    public string? LastFileName { get; private set; }
    public string? LastInitialDirectory { get; private set; }
    public bool? LastConfirmOverwrite { get; private set; }

    public Task<bool> ConfirmAsync(string title, string message, string confirmText)
    {
        Confirmations.Add(title);
        return Task.FromResult(ConfirmAnswer);
    }

    public Task<SaveChangesChoice> AskToSaveChangesAsync(string title, string message)
    {
        SaveQuestions++;
        return Task.FromResult(SaveChoice);
    }

    public Task<string?> ChooseSaveFileAsync(
        string title,
        string filter,
        string fileName,
        string? initialDirectory,
        bool confirmOverwrite)
    {
        LastFileName = fileName;
        LastInitialDirectory = initialDirectory;
        LastConfirmOverwrite = confirmOverwrite;
        return Task.FromResult(SaveFilePath);
    }

    public Task<string?> ChooseFolderAsync(string title, string? initialDirectory)
    {
        LastInitialDirectory = initialDirectory;
        return Task.FromResult(FolderPath);
    }

    public Task ShowDetailsAsync(string message, string details)
    {
        ShownDetails.Add((message, details));
        return Task.CompletedTask;
    }
}

internal sealed class FakeSession : IDesktopSession
{
    public bool IsElevated { get; set; }
    public bool RestartResult { get; set; }
    public bool BrowserOpens { get; set; } = true;
    public List<Uri> OpenedAddresses { get; } = [];
    public string? RestartLanguage { get; private set; }
    public string? RestartTheme { get; private set; }
    public bool ShutdownCalled { get; private set; }

    public bool RestartAsAdministrator(string language, string theme)
    {
        RestartLanguage = language;
        RestartTheme = theme;
        return RestartResult;
    }

    public Task<bool> OpenInBrowserAsync(Uri address)
    {
        OpenedAddresses.Add(address);
        return Task.FromResult(BrowserOpens);
    }

    public void Shutdown()
    {
        ShutdownCalled = true;
    }
}

// The Windows app mode, which a test can switch while the interface is open.
internal sealed class FakeTheme : IThemeService
{
    public bool IsSystemDark { get; set; }
    public List<AppTheme> Applied { get; } = [];

    public event EventHandler? SystemThemeChanged;

    public void Apply(AppTheme theme)
    {
        Applied.Add(theme);
    }

    public void ChangeSystemTheme(bool dark)
    {
        IsSystemDark = dark;
        SystemThemeChanged?.Invoke(this, EventArgs.Empty);
    }
}

// The accounts of a family computer: the interface runs in the parent's account.
internal sealed class FakeAccounts : IUserAccounts
{
    public const string ParentSid = "S-1-5-21-100-200-300-1001";
    public const string ChildSid = "S-1-5-21-100-200-300-1002";

    public UserAccount? Current { get; set; } = new(ParentSid, "Genitore");
    public List<UserAccount> Accounts { get; } = [new(ChildSid, "Marco"), new(ParentSid, "Genitore")];
    public Exception? Failure { get; set; }

    public IReadOnlyList<UserAccount> List()
    {
        return Failure is null ? Accounts.ToArray() : throw Failure;
    }
}

internal sealed class FakeDnsProbe : IDnsProbe
{
    public bool Responding { get; set; } = true;
    // When set, the probe answers only once this task completes.
    public Task<bool>? Pending { get; set; }
    public IPEndPoint? LastEndpoint { get; private set; }

    public Task<bool> IsRespondingAsync(IPEndPoint endpoint, CancellationToken cancellationToken = default)
    {
        LastEndpoint = endpoint;
        return Pending ?? Task.FromResult(Responding);
    }
}

// An in-memory history with the filtering semantics of the SQLite store.
internal sealed class FakeHistory : ITrackingQueryService
{
    public List<TrackingRecord> Records { get; } = [];
    public List<HistoryFilter> Queries { get; } = [];
    public Func<HistoryFilter, Task>? BeforeQuery { get; set; }
    public Exception? Failure { get; set; }
    public int Exports { get; private set; }

    public void Add(DateTimeOffset timestamp, string domain, string category, string userSid = "", string userName = "")
    {
        Records.Add(new TrackingRecord(timestamp, domain, category, "hosts-blocklist", true, userSid, userName));
    }

    public async Task<HistoryQueryResult> QueryAsync(
        HistoryFilter filter,
        int limit,
        int offset,
        CancellationToken cancellationToken = default)
    {
        Queries.Add(filter);
        if (BeforeQuery is not null)
        {
            await BeforeQuery(filter);
        }
        if (Failure is not null)
        {
            throw Failure;
        }

        var matching = Filter(filter).OrderByDescending(record => record.Timestamp).ToArray();
        var topCategories = matching
            .GroupBy(record => record.Category)
            .Select(group => new HistoryAggregate(group.Key, group.Count()))
            .OrderByDescending(aggregate => aggregate.Count)
            .ThenBy(aggregate => aggregate.Name, StringComparer.Ordinal)
            .ToArray();
        return new HistoryQueryResult(
            new HistorySummary(
                matching.Length,
                matching.Count(record => record.Blocked),
                matching.Count(record => !record.Blocked),
                matching.Select(record => record.Domain).Distinct().Count()),
            matching.Skip(offset).Take(limit).ToArray(),
            topCategories,
            []);
    }

    public Task<IReadOnlyCollection<string>> ReadFilterOptionsAsync(
        string column,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyCollection<string>>(
            Records.Select(record => record.Category).Distinct().ToArray());
    }

    public Task<IReadOnlyCollection<TrackingRecord>> ExportAsync(
        HistoryFilter filter,
        CancellationToken cancellationToken = default)
    {
        Exports++;
        return Task.FromResult<IReadOnlyCollection<TrackingRecord>>(Filter(filter).ToArray());
    }

    public Task<IReadOnlyCollection<HistoryUser>> ReadUsersAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyCollection<HistoryUser>>(Records
            .Where(record => record.UserSid.Length > 0)
            .GroupBy(record => record.UserSid)
            .Select(group => new HistoryUser(group.Key, group.MaxBy(record => record.Timestamp)!.UserName))
            .OrderBy(user => user.Name, StringComparer.Ordinal)
            .ToArray());
    }

    private IEnumerable<TrackingRecord> Filter(HistoryFilter filter)
    {
        return Records.Where(record =>
            record.Timestamp >= filter.SinceUtc &&
            record.Timestamp <= filter.UntilUtc &&
            (filter.Domain is null || record.Domain.Contains(filter.Domain, StringComparison.OrdinalIgnoreCase)) &&
            (filter.Category is null || record.Category == filter.Category) &&
            (filter.Blocked is null || record.Blocked == filter.Blocked) &&
            (filter.UserSid is null || record.UserSid == filter.UserSid));
    }
}

internal sealed class FakeMaintenance : ITrackingMaintenanceService
{
    public bool IntegrityResult { get; set; } = true;
    public string BackupPath { get; set; } = @"C:\backups\tracking-1.db";
    public SQLiteRecoveryResult RepairResult { get; set; } = SQLiteRecoveryResult.Repaired;
    public int ResetCalls { get; private set; }

    public Task<bool> IntegrityCheckAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(IntegrityResult);
    }

    public Task<string> BackupAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(BackupPath);
    }

    public Task<SQLiteRecoveryResult> RepairAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(RepairResult);
    }

    public Task ResetAsync(CancellationToken cancellationToken = default)
    {
        ResetCalls++;
        return Task.CompletedTask;
    }
}
