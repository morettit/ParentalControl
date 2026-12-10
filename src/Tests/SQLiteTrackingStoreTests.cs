using Microsoft.Data.Sqlite;
using ParentalControl.Configuration;
using ParentalControl.Tracking;

namespace ParentalControl.Tests;

public sealed class SQLiteTrackingStoreTests
{
    [Fact]
    public async Task Initialize_CreatesTrackingTables()
    {
        await using var fixture = await TrackingFixture.CreateAsync();

        await using var connection = new SqliteConnection(
            $"Data Source={fixture.DatabasePath}");
        await connection.OpenAsync();

        Assert.Equal(1, await ScalarCountAsync(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='blocked_attempts'"));
        Assert.Equal(1, await ScalarCountAsync(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='domain_daily_aggregates'"));
        Assert.Equal(1, await ScalarCountAsync(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='category_monthly_aggregates'"));
    }

    [Fact]
    public async Task Write_StoresAndNormalizesAttempt()
    {
        await using var fixture = await TrackingFixture.CreateAsync();
        var timestamp = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

        await fixture.Store.WriteAsync([
            new TrackingRecord(timestamp, ".Example.COM.", "adult", "oisd", true)
        ]);

        var records = await fixture.Store.ReadRecentAttemptsAsync(
            timestamp.AddMinutes(-1));

        var record = Assert.Single(records);
        Assert.Equal("example.com", record.Domain);
        Assert.Equal("adult", record.Category);
        Assert.True(record.Blocked);
    }

    [Fact]
    public async Task Retention_MovesExpiredAttemptsToDomainAndCategoryAggregates()
    {
        await using var fixture = await TrackingFixture.CreateAsync();
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var old = now.AddDays(-31);

        await fixture.Store.WriteAsync([
            new TrackingRecord(old, "example.com", "adult", "oisd", true),
            new TrackingRecord(old, "example.com", "adult", "oisd", true)
        ]);

        await fixture.Store.ApplyRetentionAsync(now);

        await using var connection = new SqliteConnection(
            $"Data Source={fixture.DatabasePath}");
        await connection.OpenAsync();

        Assert.Equal(0, await ScalarCountAsync(
            connection,
            "SELECT COUNT(*) FROM blocked_attempts"));
        Assert.Equal(2, await ScalarCountAsync(
            connection,
            "SELECT SUM(access_count) FROM domain_daily_aggregates"));
        Assert.Equal(2, await ScalarCountAsync(
            connection,
            "SELECT SUM(access_count) FROM category_monthly_aggregates"));
    }

    [Fact]
    public async Task Retention_RemovesDomainAggregatesOlderThan90Days()
    {
        await using var fixture = await TrackingFixture.CreateAsync();
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

        await InsertAggregateAsync(
            fixture.DatabasePath,
            now.AddDays(-91).UtcDateTime.ToString("yyyy-MM-dd"),
            "example.com",
            "adult",
            5);

        await fixture.Store.ApplyRetentionAsync(now);

        await using var connection = new SqliteConnection(
            $"Data Source={fixture.DatabasePath}");
        await connection.OpenAsync();

        Assert.Equal(0, await ScalarCountAsync(
            connection,
            "SELECT COUNT(*) FROM domain_daily_aggregates"));
    }

    [Fact]
    public async Task Retention_RemovesCategoryAggregatesOlderThan365Days()
    {
        await using var fixture = await TrackingFixture.CreateAsync();
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

        await InsertCategoryAggregateAsync(
            fixture.DatabasePath,
            now.AddDays(-400).UtcDateTime.ToString("yyyy-MM"),
            "adult",
            8);

        await fixture.Store.ApplyRetentionAsync(now);

        await using var connection = new SqliteConnection(
            $"Data Source={fixture.DatabasePath}");
        await connection.OpenAsync();

        Assert.Equal(0, await ScalarCountAsync(
            connection,
            "SELECT COUNT(*) FROM category_monthly_aggregates"));
    }

    [Fact]
    public async Task Write_BatchesMultipleRecords()
    {
        await using var fixture = await TrackingFixture.CreateAsync();
        var timestamp = DateTimeOffset.UtcNow;

        await fixture.Store.WriteAsync([
            new TrackingRecord(timestamp, "one.example", "social", "social-list", true),
            new TrackingRecord(timestamp, "two.example", "gambling", "gambling-list", true),
            new TrackingRecord(timestamp, "three.example", "malware", "malware-list", true)
        ]);

        var records = await fixture.Store.ReadRecentAttemptsAsync(
            timestamp.AddMinutes(-1));

        Assert.Equal(3, records.Count);
    }

    [Fact]
    public async Task QueryAttempts_FiltersAndPaginatesRecords()
    {
        await using var fixture = await TrackingFixture.CreateAsync();
        var timestamp = new DateTimeOffset(
            2026,
            12,
            6,
            12,
            0,
            0,
            TimeSpan.Zero);

        await fixture.Store.WriteAsync([
            new TrackingRecord(timestamp, "adult.example", "adult", "oisd", true),
            new TrackingRecord(timestamp.AddMinutes(1), "allowed.example", "adult", "oisd", false),
            new TrackingRecord(timestamp.AddMinutes(2), "casino.example", "gambling", "hagezi", true)
        ]);

        var blockedResult = await fixture.Store.QueryAttemptsAsync(
            new HistoryFilter(
                timestamp.AddMinutes(-1),
                timestamp.AddHours(1),
                Blocked: true),
            25,
            0);

        Assert.Equal(2, blockedResult.Summary.Total);
        Assert.Equal(2, blockedResult.Summary.Blocked);
        Assert.Equal(0, blockedResult.Summary.Allowed);
        Assert.Equal(2, blockedResult.Summary.DistinctDomains);
        Assert.Equal(2, blockedResult.Records.Count);

        var pagedResult = await fixture.Store.QueryAttemptsAsync(
            new HistoryFilter(
                timestamp.AddMinutes(-1),
                timestamp.AddHours(1)),
            1,
            1);

        Assert.Equal(3, pagedResult.Summary.Total);
        Assert.Single(pagedResult.Records);
    }

    [Fact]
    public async Task QueryAttempts_DomainFilterAndFilterOptionsAreAvailable()
    {
        await using var fixture = await TrackingFixture.CreateAsync();
        var timestamp = new DateTimeOffset(
            2026,
            12,
            6,
            12,
            0,
            0,
            TimeSpan.Zero);

        await fixture.Store.WriteAsync([
            new TrackingRecord(timestamp, "news.example.com", "fakenews", "hagezi", true),
            new TrackingRecord(timestamp, "social.example.com", "social", "social-list", true)
        ]);

        var result = await fixture.Store.QueryAttemptsAsync(
            new HistoryFilter(
                timestamp.AddMinutes(-1),
                timestamp.AddHours(1),
                "news",
                "fakenews",
                "hagezi",
                true),
            25,
            0);

        Assert.Equal(1, result.Summary.Total);
        var record = Assert.Single(result.Records);
        Assert.Equal("news.example.com", record.Domain);

        var categories = await fixture.Store.ReadFilterOptionsAsync("category");
        var sources = await fixture.Store.ReadFilterOptionsAsync("source");
        Assert.Contains("fakenews", categories);
        Assert.Contains("hagezi", sources);
    }

    [Fact]
    public async Task QueryAttempts_FiltersByUserAndListsTheUsersByTheirLatestName()
    {
        await using var fixture = await TrackingFixture.CreateAsync();
        var timestamp = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        const string marco = "S-1-5-21-1-2-3-1002";
        await fixture.Store.WriteAsync([
            new TrackingRecord(timestamp, "casino.example", "gambling", "hosts-blocklist", true, marco, "marco"),
            new TrackingRecord(timestamp.AddMinutes(5), "adult.example", "adult", "hosts-blocklist", true, marco, "Marco R."),
            new TrackingRecord(timestamp.AddMinutes(1), "bad.example", "malware", "hosts-blocklist", true, "S-1-5-21-1-2-3-1001", "Mamma"),
            new TrackingRecord(timestamp.AddMinutes(2), "old.example", "adult", "hosts-blocklist", true)
        ]);

        var result = await fixture.Store.QueryAttemptsAsync(
            new HistoryFilter(timestamp.AddMinutes(-1), timestamp.AddHours(1), Blocked: true, UserSid: marco),
            25,
            0);

        Assert.Equal(2, result.Summary.Total);
        Assert.All(result.Records, record => Assert.Equal(marco, record.UserSid));
        Assert.Equal("Marco R.", result.Records.First().UserName);
        // Blocks recorded before the users were tracked have no user.
        var unknown = Assert.Single(await fixture.Store.ExportAttemptsAsync(
            new HistoryFilter(timestamp.AddMinutes(-1), timestamp.AddHours(1), Domain: "old")));
        Assert.Equal("", unknown.UserSid);
        Assert.Equal(
            "Mamma=S-1-5-21-1-2-3-1001, Marco R.=" + marco,
            string.Join(", ", (await fixture.Store.ReadUsersAsync()).Select(user => $"{user.Name}={user.Sid}")));
    }

    [Fact]
    public async Task ExportAttempts_ReturnsEveryMatchingRecordBeyondThePageLimit()
    {
        await using var fixture = await TrackingFixture.CreateAsync();
        var timestamp = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        await fixture.Store.WriteAsync(Enumerable.Range(0, 750)
            .Select(index => new TrackingRecord(
                timestamp.AddSeconds(index),
                $"site{index}.example",
                "adult",
                "oisd",
                true))
            .ToArray());
        var filter = new HistoryFilter(timestamp.AddMinutes(-1), timestamp.AddHours(1));

        var page = await fixture.Store.QueryAttemptsAsync(filter, 10_000, 0);
        var export = await fixture.Store.ExportAttemptsAsync(filter);

        Assert.Equal(500, page.Records.Count);
        Assert.Equal(750, page.Summary.Total);
        Assert.Equal(750, export.Count);
    }

    private static async Task<long> ScalarCountAsync(
        SqliteConnection connection,
        string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task InsertAggregateAsync(
        string databasePath,
        string period,
        string domain,
        string category,
        int count)
    {
        await using var connection = new SqliteConnection(
            $"Data Source={databasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO domain_daily_aggregates
                (day_utc, domain, category, access_count)
            VALUES ($period, $domain, $category, $count);
            """;
        command.Parameters.AddWithValue("$period", period);
        command.Parameters.AddWithValue("$domain", domain);
        command.Parameters.AddWithValue("$category", category);
        command.Parameters.AddWithValue("$count", count);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task InsertCategoryAggregateAsync(
        string databasePath,
        string period,
        string category,
        int count)
    {
        await using var connection = new SqliteConnection(
            $"Data Source={databasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO category_monthly_aggregates
                (month_utc, category, access_count)
            VALUES ($period, $category, $count);
            """;
        command.Parameters.AddWithValue("$period", period);
        command.Parameters.AddWithValue("$category", category);
        command.Parameters.AddWithValue("$count", count);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class TrackingFixture : IAsyncDisposable
    {
        private readonly string _directory;

        public string DatabasePath { get; }
        public SQLiteTrackingStore Store { get; }

        private TrackingFixture(
            string directory,
            string databasePath,
            SQLiteTrackingStore store)
        {
            _directory = directory;
            DatabasePath = databasePath;
            Store = store;
        }

        public static async Task<TrackingFixture> CreateAsync()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "ParentalControl.Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var databasePath = Path.Combine(directory, "tracking.db");
            var store = new SQLiteTrackingStore(new TrackingOptions
            {
                DatabasePath = databasePath,
                BackupDirectory = Path.Combine(directory, "backups"),
                BackupCount = 2
            });
            await store.InitializeAsync();
            return new TrackingFixture(directory, databasePath, store);
        }

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(_directory, recursive: true);
            }
            catch (IOException)
            {
                // The temporary directory may still be released by SQLite at disposal.
            }
        }
    }
}
