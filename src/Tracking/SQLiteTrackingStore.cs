using Microsoft.Data.Sqlite;
using ParentalControl.Configuration;

namespace ParentalControl.Tracking;

public sealed class SQLiteTrackingStore : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly TrackingOptions _options;

    public SQLiteTrackingStore(TrackingOptions options)
    {
        _options = options;
        var fullPath = Path.GetFullPath(options.DatabasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        _connection = new SqliteConnection($"Data Source={fullPath};Pooling=true");
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var recovery = new SQLiteRecoveryService(_options);
        await recovery.InitializeAsync(cancellationToken);
        await _connection.OpenAsync(cancellationToken);
        var statements = new[]
        {
            "PRAGMA journal_mode=WAL;",
            "PRAGMA synchronous=NORMAL;",
            "PRAGMA foreign_keys=ON;",
            "CREATE TABLE IF NOT EXISTS blocked_attempts (id INTEGER PRIMARY KEY AUTOINCREMENT, timestamp_utc TEXT NOT NULL, domain TEXT NOT NULL, category TEXT NOT NULL, source TEXT NOT NULL, blocked INTEGER NOT NULL CHECK (blocked IN (0, 1)))",
            "CREATE TABLE IF NOT EXISTS domain_daily_aggregates (day_utc TEXT NOT NULL, domain TEXT NOT NULL, category TEXT NOT NULL, access_count INTEGER NOT NULL, PRIMARY KEY (day_utc, domain, category))",
            "CREATE TABLE IF NOT EXISTS category_monthly_aggregates (month_utc TEXT NOT NULL, category TEXT NOT NULL, access_count INTEGER NOT NULL, PRIMARY KEY (month_utc, category))",
            "CREATE INDEX IF NOT EXISTS ix_blocked_attempts_timestamp ON blocked_attempts(timestamp_utc)",
            "CREATE INDEX IF NOT EXISTS ix_blocked_attempts_domain ON blocked_attempts(domain)",
            "CREATE INDEX IF NOT EXISTS ix_domain_daily_aggregates_day ON domain_daily_aggregates(day_utc)",
            "CREATE INDEX IF NOT EXISTS ix_category_monthly_aggregates_month ON category_monthly_aggregates(month_utc)"
        };

        foreach (var sql in statements)
        {
            await using var command = _connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    public async Task WriteAsync(
        IReadOnlyCollection<TrackingRecord> records,
        CancellationToken cancellationToken = default)
    {
        if (records.Count == 0)
        {
            return;
        }

        await using var transaction = await _connection.BeginTransactionAsync(cancellationToken);
        foreach (var record in records)
        {
            await using var command = _connection.CreateCommand();
            command.Transaction = (SqliteTransaction)transaction;
            command.CommandText = """
                INSERT INTO blocked_attempts
                    (timestamp_utc, domain, category, source, blocked)
                VALUES ($timestamp, $domain, $category, $source, $blocked);
                """;
            command.Parameters.AddWithValue("$timestamp", record.Timestamp.UtcDateTime.ToString("O"));
            command.Parameters.AddWithValue("$domain", NormalizeDomain(record.Domain));
            command.Parameters.AddWithValue("$category", record.Category);
            command.Parameters.AddWithValue("$source", record.Source);
            command.Parameters.AddWithValue("$blocked", record.Blocked ? 1 : 0);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ApplyRetentionAsync(
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        var attemptCutoff = utcNow.AddDays(-30);
        var domainCutoff = utcNow.AddDays(-90);
        var categoryCutoff = utcNow.AddDays(-365);

        await using var transaction = await _connection.BeginTransactionAsync(cancellationToken);

        await AggregateDomainAttemptsAsync(
            attemptCutoff.UtcDateTime,
            (SqliteTransaction)transaction,
            cancellationToken);
        await AggregateCategoryAttemptsAsync(
            attemptCutoff.UtcDateTime,
            (SqliteTransaction)transaction,
            cancellationToken);
        await DeleteAttemptsAsync(
            attemptCutoff.UtcDateTime,
            (SqliteTransaction)transaction,
            cancellationToken);

        await DeleteOlderThanAsync(
            "domain_daily_aggregates",
            "day_utc",
            domainCutoff.UtcDateTime.ToString("yyyy-MM-dd"),
            (SqliteTransaction)transaction,
            cancellationToken);
        await DeleteOlderThanAsync(
            "category_monthly_aggregates",
            "month_utc",
            categoryCutoff.UtcDateTime.ToString("yyyy-MM"),
            (SqliteTransaction)transaction,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<TrackingRecord>> ReadRecentAttemptsAsync(
        DateTimeOffset sinceUtc,
        CancellationToken cancellationToken = default)
    {
        var records = new List<TrackingRecord>();
        await using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT timestamp_utc, domain, category, source, blocked
            FROM blocked_attempts
            WHERE timestamp_utc >= $since
            ORDER BY timestamp_utc DESC;
            """;
        command.Parameters.AddWithValue("$since", sinceUtc.UtcDateTime.ToString("O"));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            records.Add(new TrackingRecord(
                DateTimeOffset.Parse(reader.GetString(0)),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt32(4) == 1));
        }
        return records;
    }

    private async Task AggregateDomainAttemptsAsync(
        DateTime cutoffUtc,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO domain_daily_aggregates
                (day_utc, domain, category, access_count)
            SELECT substr(timestamp_utc, 1, 10),
                   domain,
                   category,
                   COUNT(*)
            FROM blocked_attempts
            WHERE timestamp_utc < $cutoff
            GROUP BY substr(timestamp_utc, 1, 10), domain, category
            ON CONFLICT(day_utc, domain, category) DO UPDATE
            SET access_count = access_count + excluded.access_count;
            """;
        command.Parameters.AddWithValue("$cutoff", cutoffUtc.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task AggregateCategoryAttemptsAsync(
        DateTime cutoffUtc,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO category_monthly_aggregates
                (month_utc, category, access_count)
            SELECT substr(timestamp_utc, 1, 7),
                   category,
                   COUNT(*)
            FROM blocked_attempts
            WHERE timestamp_utc < $cutoff
            GROUP BY substr(timestamp_utc, 1, 7), category
            ON CONFLICT(month_utc, category) DO UPDATE
            SET access_count = access_count + excluded.access_count;
            """;
        command.Parameters.AddWithValue("$cutoff", cutoffUtc.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task DeleteAttemptsAsync(
        DateTime cutoffUtc,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "DELETE FROM blocked_attempts WHERE timestamp_utc < $cutoff;";
        command.Parameters.AddWithValue("$cutoff", cutoffUtc.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task DeleteOlderThanAsync(
        string table,
        string column,
        string cutoff,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"DELETE FROM {table} WHERE {column} < $cutoff;";
        command.Parameters.AddWithValue("$cutoff", cutoff);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static string NormalizeDomain(string domain)
    {
        return domain.Trim().TrimStart('*', '.').TrimEnd('.').ToLowerInvariant();
    }

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
    }
}
