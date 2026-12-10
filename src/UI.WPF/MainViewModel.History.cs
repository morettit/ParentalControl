using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using ParentalControl.Tracking;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF;

// History of the blocked sites: every filter applies as soon as it changes.
public sealed partial class MainViewModel
{
    public const int HistoryPageSize = 25;
    private const string CustomPeriod = "custom";
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(350);
    private static readonly string[] PeriodKeys = ["24h", "7d", "30d", CustomPeriod];

    private IReadOnlyCollection<TrackingRecord> _historyRecords = [];
    private FilterOption? _selectedHistoryPeriod;
    private FilterOption? _selectedHistoryCategory;
    private FilterOption? _selectedHistoryUser;
    private readonly Dictionary<string, string> _historyUserNames = new(StringComparer.OrdinalIgnoreCase);
    private string _historyDomainFilter = "";
    private DateTime? _historyDateFrom;
    private DateTime? _historyDateTo;
    private int _historyTotal;
    private int _historyPage = 1;
    private int _historyVersion;
    private bool _historyLoaded;
    private bool _suspendHistoryRefresh;
    private TrackingHistoryItem? _selectedHistoryItem;
    private CancellationTokenSource? _historySearchDelay;

    public ObservableCollection<TrackingHistoryItem> History { get; } = [];

    public ObservableCollection<FilterOption> HistoryPeriodOptions { get; } = [];

    public ObservableCollection<FilterOption> HistoryCategoryOptions { get; } = [];

    public ObservableCollection<FilterOption> HistoryUserOptions { get; } = [];

    public RelayCommand RefreshHistoryCommand { get; }
    public RelayCommand ResetHistoryFiltersCommand { get; }
    public RelayCommand PreviousHistoryPageCommand { get; }
    public RelayCommand NextHistoryPageCommand { get; }
    public RelayCommand ExportHistoryCommand { get; }

    // The refresh started by the last filter change; tests await it.
    public Task PendingHistoryRefresh { get; private set; } = Task.CompletedTask;

    public FilterOption? SelectedHistoryPeriod
    {
        get => _selectedHistoryPeriod;
        set
        {
            if (ReferenceEquals(_selectedHistoryPeriod, value))
            {
                return;
            }
            _selectedHistoryPeriod = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsCustomPeriod));
            ScheduleHistoryRefresh();
        }
    }

    public bool IsCustomPeriod => SelectedHistoryPeriod?.Key == CustomPeriod;

    public FilterOption? SelectedHistoryCategory
    {
        get => _selectedHistoryCategory;
        set
        {
            if (ReferenceEquals(_selectedHistoryCategory, value))
            {
                return;
            }
            _selectedHistoryCategory = value;
            OnPropertyChanged();
            ScheduleHistoryRefresh();
        }
    }

    public FilterOption? SelectedHistoryUser
    {
        get => _selectedHistoryUser;
        set
        {
            if (ReferenceEquals(_selectedHistoryUser, value))
            {
                return;
            }
            _selectedHistoryUser = value;
            OnPropertyChanged();
            ScheduleHistoryRefresh();
        }
    }

    public string HistoryDomainFilter
    {
        get => _historyDomainFilter;
        set
        {
            _historyDomainFilter = value;
            OnPropertyChanged();
            ScheduleHistoryRefresh(SearchDelay);
        }
    }

    public DateTime? HistoryDateFrom
    {
        get => _historyDateFrom;
        set
        {
            _historyDateFrom = value;
            OnPropertyChanged();
            if (IsCustomPeriod)
            {
                ScheduleHistoryRefresh();
            }
        }
    }

    public DateTime? HistoryDateTo
    {
        get => _historyDateTo;
        set
        {
            _historyDateTo = value;
            OnPropertyChanged();
            if (IsCustomPeriod)
            {
                ScheduleHistoryRefresh();
            }
        }
    }

    public int HistoryTotal => _historyTotal;

    public int HistoryPage => _historyPage;

    public int HistoryTotalPages =>
        Math.Max(1, (int)Math.Ceiling(_historyTotal / (double)HistoryPageSize));

    public string HistoryPageText => Format("HistoryPageText", HistoryPage, HistoryTotalPages);

    public string HistoryResultText => FormatBlockCount(_historyTotal);

    public bool HasHistory => History.Count > 0;

    public string HistoryEmptyText => UiStrings.Get(
        _historyDomainFilter.Trim().Length > 0 ||
        (SelectedHistoryCategory?.Key.Length ?? 0) > 0 ||
        (SelectedHistoryUser?.Key.Length ?? 0) > 0
            ? "HistoryEmptyFiltered"
            : "HistoryEmpty");

    public TrackingHistoryItem? SelectedHistoryItem
    {
        get => _selectedHistoryItem;
        set
        {
            _selectedHistoryItem = value;
            OnPropertyChanged();
        }
    }

    public HistoryFilter BuildHistoryFilter(DateTimeOffset now)
    {
        var (since, until) = ResolveHistoryPeriod(now);
        var domain = _historyDomainFilter.Trim();
        var category = SelectedHistoryCategory?.Key ?? "";
        var user = SelectedHistoryUser?.Key ?? "";
        return new HistoryFilter(
            since,
            until,
            domain.Length == 0 ? null : domain,
            category.Length == 0 ? null : category,
            Blocked: true,
            UserSid: user.Length == 0 ? null : user);
    }

    public static string BuildHistoryCsv(IEnumerable<TrackingHistoryItem> items)
    {
        var builder = new StringBuilder();
        builder.AppendLine("\"Timestamp\",\"Domain\",\"Category\",\"CategoryName\",\"User\"");
        foreach (var item in items)
        {
            builder.AppendLine(string.Join(
                ",",
                Quote(item.Timestamp.ToString("O", CultureInfo.InvariantCulture)),
                Quote(item.Domain),
                Quote(item.Category),
                Quote(item.CategoryName),
                Quote(item.UserName)));
        }
        return builder.ToString();
    }

    private void InitializeHistoryFilters()
    {
        _suspendHistoryRefresh = true;
        try
        {
            foreach (var key in PeriodKeys)
            {
                HistoryPeriodOptions.Add(new FilterOption(key, period => UiStrings.Get("Period." + period)));
            }
            HistoryCategoryOptions.Add(new FilterOption("", DescribeCategoryFilter));
            HistoryUserOptions.Add(new FilterOption("", DescribeUserFilter));
            ResetHistoryFilterValues();
        }
        finally
        {
            _suspendHistoryRefresh = false;
        }
    }

    private void ResetHistoryFilterValues()
    {
        var today = _services.UtcNow().ToLocalTime().Date;
        SelectedHistoryPeriod = HistoryPeriodOptions.First(option => option.Key == "30d");
        SelectedHistoryCategory = HistoryCategoryOptions[0];
        SelectedHistoryUser = HistoryUserOptions[0];
        HistoryDomainFilter = "";
        HistoryDateFrom = today.AddDays(-29);
        HistoryDateTo = today;
    }

    private static string DescribeCategoryFilter(string key)
    {
        return key.Length == 0
            ? UiStrings.Get("AllCategories")
            : CategoryCatalog.GetDisplayName(key);
    }

    private string DescribeUserFilter(string sid)
    {
        return sid.Length == 0
            ? UiStrings.Get("AllUsers")
            : _historyUserNames.GetValueOrDefault(sid, sid);
    }

    private void ScheduleHistoryRefresh(TimeSpan delay = default)
    {
        if (_suspendHistoryRefresh || _isCaptureMode)
        {
            return;
        }

        _historyPage = 1;
        _historySearchDelay?.Cancel();
        _historySearchDelay?.Dispose();
        _historySearchDelay = null;
        if (delay <= TimeSpan.Zero)
        {
            PendingHistoryRefresh = RefreshHistoryAsync();
            return;
        }

        _historySearchDelay = new CancellationTokenSource();
        PendingHistoryRefresh = RefreshHistoryAfterAsync(delay, _historySearchDelay.Token);
    }

    // Typing in the search box refreshes once the user pauses, not at every key.
    private async Task RefreshHistoryAfterAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await _services.Delay(delay, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        await RefreshHistoryAsync();
    }

    private async Task RefreshHistoryAsync()
    {
        var version = ++_historyVersion;
        try
        {
            // Not cancelled: a newer request makes this result stale and it is discarded below.
            var result = await _history.QueryAsync(
                BuildHistoryFilter(_services.UtcNow()),
                HistoryPageSize,
                (_historyPage - 1) * HistoryPageSize,
                CancellationToken.None);
            var categories = await _history.ReadFilterOptionsAsync("category", CancellationToken.None);
            var users = await _history.ReadUsersAsync(CancellationToken.None);
            UseSelectedLanguage();
            if (version != _historyVersion)
            {
                // A newer filter replaced this request while it was running.
                return;
            }

            _historyLoaded = true;
            MergeCategoryOptions(categories);
            MergeUserOptions(users);
            _historyTotal = result.Summary.Total;
            if (_historyPage > HistoryTotalPages)
            {
                _historyPage = HistoryTotalPages;
                await RefreshHistoryAsync();
                return;
            }

            _historyRecords = result.Records;
            RebuildHistoryItems();
            SelectedHistoryItem = History.FirstOrDefault();
            OnHistoryPageChanged();
        }
        catch (Exception exception)
        {
            if (version == _historyVersion)
            {
                UseSelectedLanguage();
                ShowStatus($"{UiStrings.Get("HistoryLoadError")}: {exception.Message}", StatusKind.Error);
            }
        }
    }

    // Keeps the predefined categories in their usual order, then the others by name, also when
    // a new category appears while the window is open.
    private void MergeCategoryOptions(IEnumerable<string> categories)
    {
        foreach (var category in categories.Where(category => !string.IsNullOrWhiteSpace(category)))
        {
            if (HistoryCategoryOptions.Any(option =>
                    option.Key.Equals(category, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var index = 1;
            while (index < HistoryCategoryOptions.Count &&
                   CompareCategories(HistoryCategoryOptions[index].Key, category) < 0)
            {
                index++;
            }
            HistoryCategoryOptions.Insert(index, new FilterOption(category, DescribeCategoryFilter));
        }
    }

    private static int CompareCategories(string left, string right)
    {
        var byOrder = CategoryCatalog.GetOrder(left).CompareTo(CategoryCatalog.GetOrder(right));
        return byOrder != 0
            ? byOrder
            : StringComparer.CurrentCultureIgnoreCase.Compare(left, right);
    }

    // The users of the history, by name; an account renamed since keeps its latest name.
    private void MergeUserOptions(IEnumerable<HistoryUser> users)
    {
        foreach (var user in users.Where(user => !string.IsNullOrWhiteSpace(user.Sid)))
        {
            _historyUserNames[user.Sid] = user.Name;
            if (HistoryUserOptions.FirstOrDefault(option =>
                    option.Key.Equals(user.Sid, StringComparison.OrdinalIgnoreCase)) is { } existing)
            {
                existing.RefreshTexts();
                continue;
            }

            var index = 1;
            while (index < HistoryUserOptions.Count &&
                   StringComparer.CurrentCultureIgnoreCase.Compare(
                       HistoryUserOptions[index].DisplayName,
                       user.Name) < 0)
            {
                index++;
            }
            HistoryUserOptions.Insert(index, new FilterOption(user.Sid, DescribeUserFilter));
        }
    }

    private void RebuildHistoryItems()
    {
        var selectedIndex = SelectedHistoryItem is null ? -1 : History.IndexOf(SelectedHistoryItem);
        History.Clear();
        foreach (var record in _historyRecords)
        {
            History.Add(ToHistoryItem(record));
        }
        SelectedHistoryItem = selectedIndex >= 0 && selectedIndex < History.Count
            ? History[selectedIndex]
            : null;
        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(HistoryEmptyText));
    }

    private void OnHistoryPageChanged()
    {
        OnPropertyChanged(nameof(HistoryTotal));
        OnPropertyChanged(nameof(HistoryPage));
        OnPropertyChanged(nameof(HistoryTotalPages));
        OnPropertyChanged(nameof(HistoryPageText));
        OnPropertyChanged(nameof(HistoryResultText));
        PreviousHistoryPageCommand.RaiseCanExecuteChanged();
        NextHistoryPageCommand.RaiseCanExecuteChanged();
    }

    private void InvalidateHistory()
    {
        _historyLoaded = false;
        if (SelectedPageIndex == (int)AppPage.History && !_isCaptureMode)
        {
            PendingHistoryRefresh = RefreshHistoryAsync();
        }
    }

    private (DateTimeOffset Since, DateTimeOffset Until) ResolveHistoryPeriod(DateTimeOffset now)
    {
        switch (SelectedHistoryPeriod?.Key)
        {
            case CustomPeriod:
                var from = HistoryDateFrom?.Date ?? now.ToLocalTime().Date.AddDays(-29);
                var to = HistoryDateTo?.Date ?? now.ToLocalTime().Date;
                if (from > to)
                {
                    (from, to) = (to, from);
                }
                return (ToUniversal(from), ToUniversal(to.AddDays(1)).AddTicks(-1));
            case "24h":
                return (now.AddDays(-1), now);
            case "7d":
                return (now.AddDays(-7), now);
            default:
                return (now.AddDays(-30), now);
        }
    }

    private static DateTimeOffset ToUniversal(DateTime localDate)
    {
        return new DateTimeOffset(localDate, TimeZoneInfo.Local.GetUtcOffset(localDate)).ToUniversalTime();
    }

    private Task ResetHistoryFiltersAsync()
    {
        _historySearchDelay?.Cancel();
        _suspendHistoryRefresh = true;
        try
        {
            ResetHistoryFilterValues();
        }
        finally
        {
            _suspendHistoryRefresh = false;
        }
        _historyPage = 1;
        return RefreshHistoryAsync();
    }

    private Task PreviousHistoryPageAsync()
    {
        if (_historyPage <= 1)
        {
            return Task.CompletedTask;
        }
        _historyPage--;
        return RefreshHistoryAsync();
    }

    private Task NextHistoryPageAsync()
    {
        if (_historyPage >= HistoryTotalPages)
        {
            return Task.CompletedTask;
        }
        _historyPage++;
        return RefreshHistoryAsync();
    }

    private async Task ExportHistoryAsync()
    {
        var now = _services.UtcNow();
        var path = _dialogs.ChooseSaveFile(
            UiStrings.Get("ExportHistory"),
            UiStrings.Get("CsvFileFilter"),
            string.Create(
                CultureInfo.InvariantCulture,
                $"parentalcontrol-blocks-{now.ToLocalTime():yyyyMMdd-HHmmss}.csv"),
            null,
            confirmOverwrite: true);
        if (path is null)
        {
            return;
        }

        var records = await _history.ExportAsync(BuildHistoryFilter(now), CancellationToken.None);
        UseSelectedLanguage();
        await File.WriteAllTextAsync(
            path,
            BuildHistoryCsv(records.Select(ToHistoryItem)),
            Encoding.UTF8,
            CancellationToken.None);
        UseSelectedLanguage();
        ShowStatus(Format("HistoryExported", records.Count, path), StatusKind.Success);
    }

    private static TrackingHistoryItem ToHistoryItem(TrackingRecord record)
    {
        return new TrackingHistoryItem
        {
            Timestamp = record.Timestamp,
            Domain = record.Domain,
            Category = record.Category,
            UserSid = record.UserSid,
            UserName = record.UserName
        };
    }

    private static string Quote(string value)
    {
        return $"\"{EscapeCsv(value)}\"";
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
}
