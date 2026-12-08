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

    public async Task<HistoryQueryResult> QueryAttemptsAsync(
        DateTimeOffset sinceUtc,
        DateTimeOffset untilUtc,
        string? domain,
        string? category,
        string? source,
        bool? blocked,
        int limit,
        int offset,
        CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, 500);
        offset = Math.Max(offset, 0);
        var domainFilter = NormalizeOptionalFilter(domain);
        var categoryFilter = NormalizeOptionalFilter(category);
        var sourceFilter = NormalizeOptionalFilter(source);

        var records = new List<TrackingRecord>();
        var summary = new HistorySummary(0, 0, 0, 0);

        await using (var countCommand = _connection.CreateCommand())
        {
            countCommand.CommandText = """
                SELECT COUNT(*),
                       COALESCE(SUM(CASE WHEN blocked = 1 THEN 1 ELSE 0 END), 0),
                       COALESCE(SUM(CASE WHEN blocked = 0 THEN 1 ELSE 0 END), 0),
                       COUNT(DISTINCT domain)
                FROM blocked_attempts
                WHERE timestamp_utc >= $since
                  AND timestamp_utc <= $until
                  AND ($domain = '' OR instr(lower(domain), lower($domain)) > 0)
                  AND ($category = '' OR category = $category)
                  AND ($source = '' OR source = $source)
                  AND ($blocked = -1 OR blocked = $blocked);
                """;
            countCommand.Parameters.AddWithValue("$since", sinceUtc.UtcDateTime.ToString("O"));
            countCommand.Parameters.AddWithValue("$until", untilUtc.UtcDateTime.ToString("O"));
            countCommand.Parameters.AddWithValue("$domain", domainFilter);
            countCommand.Parameters.AddWithValue("$category", categoryFilter);
            countCommand.Parameters.AddWithValue("$source", sourceFilter);
            countCommand.Parameters.AddWithValue("$blocked", blocked.HasValue ? (blocked.Value ? 1 : 0) : -1);

            await using var reader = await countCommand.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                summary = new HistorySummary(
                    reader.GetInt32(0),
                    reader.GetInt32(1),
                    reader.GetInt32(2),
                    reader.GetInt32(3));
            }
        }

        await using (var pageCommand = _connection.CreateCommand())
        {
            pageCommand.CommandText = """
                SELECT timestamp_utc, domain, category, source, blocked
                FROM blocked_attempts
                WHERE timestamp_utc >= $since
                  AND timestamp_utc <= $until
                  AND ($domain = '' OR instr(lower(domain), lower($domain)) > 0)
                  AND ($category = '' OR category = $category)
                  AND ($source = '' OR source = $source)
                  AND ($blocked = -1 OR blocked = $blocked)
                ORDER BY timestamp_utc DESC
                LIMIT $limit OFFSET $offset;
                """;
            pageCommand.Parameters.AddWithValue("$since", sinceUtc.UtcDateTime.ToString("O"));
            pageCommand.Parameters.AddWithValue("$until", untilUtc.UtcDateTime.ToString("O"));
            pageCommand.Parameters.AddWithValue("$domain", domainFilter);
            pageCommand.Parameters.AddWithValue("$category", categoryFilter);
            pageCommand.Parameters.AddWithValue("$source", sourceFilter);
            pageCommand.Parameters.AddWithValue("$blocked", blocked.HasValue ? (blocked.Value ? 1 : 0) : -1);
            pageCommand.Parameters.AddWithValue("$limit", limit);
            pageCommand.Parameters.AddWithValue("$offset", offset);

            await using var reader = await pageCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                records.Add(new TrackingRecord(
                    DateTimeOffset.Parse(reader.GetString(0)),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetInt32(4) == 1));
            }
        }

        var categories = await ReadTopValuesAsync(
            "category",
            sinceUtc,
            untilUtc,
            8,
            cancellationToken);
        var domains = await ReadTopValuesAsync(
            "domain",
            sinceUtc,
            untilUtc,
            8,
            cancellationToken);

        return new HistoryQueryResult(summary, records, categories, domains);
    }

    public async Task<IReadOnlyCollection<string>> ReadFilterOptionsAsync(
        string column,
        CancellationToken cancellationToken = default)
    {
        if (column is not ("category" or "source"))
        {
            return Array.Empty<string>();
        }

        var values = new List<string>();
        await using var command = _connection.CreateCommand();
        command.CommandText = column switch
        {
            "category" => """
                SELECT DISTINCT category
                FROM blocked_attempts
                WHERE category <> ''
                ORDER BY category;
                """,
            "source" => """
                SELECT DISTINCT source
                FROM blocked_attempts
                WHERE source <> ''
                ORDER BY source;
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(column))
        };
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            values.Add(reader.GetString(0));
        }
        return values;
    }

    private async Task<IReadOnlyCollection<HistoryAggregate>> ReadTopValuesAsync(
        string column,
        DateTimeOffset sinceUtc,
        DateTimeOffset untilUtc,
        int limit,
        CancellationToken cancellationToken)
    {
        if (column is not ("category" or "domain"))
        {
            return Array.Empty<HistoryAggregate>();
        }

        var values = new List<HistoryAggregate>();
        await using var command = _connection.CreateCommand();
        command.CommandText = column switch
        {
            "category" => """
                SELECT category, COUNT(*) AS event_count
                FROM blocked_attempts
                WHERE timestamp_utc >= $since
                  AND timestamp_utc <= $until
                GROUP BY category
                ORDER BY event_count DESC, category
                LIMIT $limit;
                """,
            "domain" => """
                SELECT domain, COUNT(*) AS event_count
                FROM blocked_attempts
                WHERE timestamp_utc >= $since
                  AND timestamp_utc <= $until
                GROUP BY domain
                ORDER BY event_count DESC, domain
                LIMIT $limit;
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(column))
        };
        command.Parameters.AddWithValue("$since", sinceUtc.UtcDateTime.ToString("O"));
        command.Parameters.AddWithValue("$until", untilUtc.UtcDateTime.ToString("O"));
        command.Parameters.AddWithValue("$limit", limit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            values.Add(new HistoryAggregate(
                reader.GetString(0),
                reader.GetInt32(1)));
        }
        return values;
    }

    private static string NormalizeOptionalFilter(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? ""
            : value.Trim();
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
        command.CommandText = (table, column) switch
        {
            ("domain_daily_aggregates", "day_utc") =>
                "DELETE FROM domain_daily_aggregates WHERE day_utc < $cutoff;",
            ("category_monthly_aggregates", "month_utc") =>
                "DELETE FROM category_monthly_aggregates WHERE month_utc < $cutoff;",
            _ => throw new ArgumentException("Unsupported retention table or column.")
        };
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
