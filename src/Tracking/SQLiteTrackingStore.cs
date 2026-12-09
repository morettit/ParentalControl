using System.Globalization;
using Microsoft.Data.Sqlite;
using ParentalControl.Configuration;

namespace ParentalControl.Tracking;

public sealed class SQLiteTrackingStore : IAsyncDisposable
{
    private const int MaxPageSize = 500;
    private const int TopValuesLimit = 8;

    private readonly TrackingOptions _options;
    private readonly string _databasePath;
    private SqliteConnection? _connection;

    public SQLiteTrackingStore(TrackingOptions options)
    {
        _options = options;
        _databasePath = Path.GetFullPath(options.DatabasePath);
    }

    private SqliteConnection Connection =>
        _connection ?? throw new InvalidOperationException(
            "The tracking store has not been opened.");

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var recovery = new SQLiteRecoveryService(_options);
        await recovery.InitializeAsync(cancellationToken);

        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Pooling = true
        }.ToString());
        await _connection.OpenAsync(cancellationToken);
        foreach (var pragma in new[]
        {
            "PRAGMA journal_mode=WAL;",
            "PRAGMA synchronous=NORMAL;",
            "PRAGMA foreign_keys=ON;"
        })
        {
            await using var command = _connection.CreateCommand();
            command.CommandText = pragma;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    // Opens an existing database for history queries only: unlike InitializeAsync it never
    // creates, migrates or backs up the database.
    public async Task<bool> OpenReadOnlyAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_databasePath))
        {
            return false;
        }

        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString());
        await _connection.OpenAsync(cancellationToken);
        return true;
    }

    public async Task WriteAsync(
        IReadOnlyCollection<TrackingRecord> records,
        CancellationToken cancellationToken = default)
    {
        if (records.Count == 0)
        {
            return;
        }

        await using var transaction = (SqliteTransaction)await Connection
            .BeginTransactionAsync(cancellationToken);
        await using var command = Connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO blocked_attempts
                (timestamp_utc, domain, category, source, blocked)
            VALUES ($timestamp, $domain, $category, $source, $blocked);
            """;
        var timestamp = command.Parameters.Add("$timestamp", SqliteType.Text);
        var domain = command.Parameters.Add("$domain", SqliteType.Text);
        var category = command.Parameters.Add("$category", SqliteType.Text);
        var source = command.Parameters.Add("$source", SqliteType.Text);
        var blocked = command.Parameters.Add("$blocked", SqliteType.Integer);

        foreach (var record in records)
        {
            timestamp.Value = FormatTimestamp(record.Timestamp);
            domain.Value = NormalizeDomain(record.Domain);
            category.Value = record.Category;
            source.Value = record.Source;
            blocked.Value = record.Blocked ? 1 : 0;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ApplyRetentionAsync(
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        var attemptCutoff = FormatTimestamp(utcNow.AddDays(-30));
        var domainCutoff = utcNow.AddDays(-90).UtcDateTime
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var categoryCutoff = utcNow.AddDays(-365).UtcDateTime
            .ToString("yyyy-MM", CultureInfo.InvariantCulture);

        await using var transaction = (SqliteTransaction)await Connection
            .BeginTransactionAsync(cancellationToken);

        await ExecuteRetentionStepAsync(
            """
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
            """,
            attemptCutoff,
            transaction,
            cancellationToken);
        await ExecuteRetentionStepAsync(
            """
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
            """,
            attemptCutoff,
            transaction,
            cancellationToken);
        await ExecuteRetentionStepAsync(
            "DELETE FROM blocked_attempts WHERE timestamp_utc < $cutoff;",
            attemptCutoff,
            transaction,
            cancellationToken);
        await ExecuteRetentionStepAsync(
            "DELETE FROM domain_daily_aggregates WHERE day_utc < $cutoff;",
            domainCutoff,
            transaction,
            cancellationToken);
        await ExecuteRetentionStepAsync(
            "DELETE FROM category_monthly_aggregates WHERE month_utc < $cutoff;",
            categoryCutoff,
            transaction,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<TrackingRecord>> ReadRecentAttemptsAsync(
        DateTimeOffset sinceUtc,
        CancellationToken cancellationToken = default)
    {
        await using var command = Connection.CreateCommand();
        command.CommandText = """
            SELECT timestamp_utc, domain, category, source, blocked
            FROM blocked_attempts
            WHERE timestamp_utc >= $since
            ORDER BY timestamp_utc DESC;
            """;
        command.Parameters.AddWithValue("$since", FormatTimestamp(sinceUtc));
        return await ReadRecordsAsync(command, cancellationToken);
    }

    public async Task<HistoryQueryResult> QueryAttemptsAsync(
        HistoryFilter filter,
        int limit,
        int offset,
        CancellationToken cancellationToken = default)
    {
        var summary = await ReadSummaryAsync(filter, cancellationToken);
        var records = await ReadAttemptsAsync(
            filter,
            Math.Clamp(limit, 1, MaxPageSize),
            Math.Max(offset, 0),
            cancellationToken);
        var categories = await ReadTopValuesAsync(
            "category",
            filter,
            cancellationToken);
        var domains = await ReadTopValuesAsync(
            "domain",
            filter,
            cancellationToken);

        return new HistoryQueryResult(summary, records, categories, domains);
    }

    public Task<IReadOnlyCollection<TrackingRecord>> ExportAttemptsAsync(
        HistoryFilter filter,
        CancellationToken cancellationToken = default)
    {
        // A negative LIMIT means "no limit" in SQLite: the export contains every matching row.
        return ReadAttemptsAsync(filter, -1, 0, cancellationToken);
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
        await using var command = Connection.CreateCommand();
        command.CommandText = column switch
        {
            "category" => """
                SELECT DISTINCT category
                FROM blocked_attempts
                WHERE category <> ''
                ORDER BY category;
                """,
            _ => """
                SELECT DISTINCT source
                FROM blocked_attempts
                WHERE source <> ''
                ORDER BY source;
                """
        };
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            values.Add(reader.GetString(0));
        }
        return values;
    }

    private async Task<HistorySummary> ReadSummaryAsync(
        HistoryFilter filter,
        CancellationToken cancellationToken)
    {
        await using var command = Connection.CreateCommand();
        command.CommandText = """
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
        AddFilterParameters(command, filter);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new HistorySummary(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                reader.GetInt32(3))
            : new HistorySummary(0, 0, 0, 0);
    }

    private async Task<IReadOnlyCollection<TrackingRecord>> ReadAttemptsAsync(
        HistoryFilter filter,
        int limit,
        int offset,
        CancellationToken cancellationToken)
    {
        await using var command = Connection.CreateCommand();
        command.CommandText = """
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
        AddFilterParameters(command, filter);
        command.Parameters.AddWithValue("$limit", limit);
        command.Parameters.AddWithValue("$offset", offset);
        return await ReadRecordsAsync(command, cancellationToken);
    }

    private async Task<IReadOnlyCollection<HistoryAggregate>> ReadTopValuesAsync(
        string column,
        HistoryFilter filter,
        CancellationToken cancellationToken)
    {
        var values = new List<HistoryAggregate>();
        await using var command = Connection.CreateCommand();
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
        command.Parameters.AddWithValue("$since", FormatTimestamp(filter.SinceUtc));
        command.Parameters.AddWithValue("$until", FormatTimestamp(filter.UntilUtc));
        command.Parameters.AddWithValue("$limit", TopValuesLimit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            values.Add(new HistoryAggregate(
                reader.GetString(0),
                reader.GetInt32(1)));
        }
        return values;
    }

    private static async Task<IReadOnlyCollection<TrackingRecord>> ReadRecordsAsync(
        SqliteCommand command,
        CancellationToken cancellationToken)
    {
        var records = new List<TrackingRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            records.Add(new TrackingRecord(
                DateTimeOffset.Parse(
                    reader.GetString(0),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt32(4) == 1));
        }
        return records;
    }

    private async Task ExecuteRetentionStepAsync(
        string sql,
        string cutoff,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = Connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("$cutoff", cutoff);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void AddFilterParameters(SqliteCommand command, HistoryFilter filter)
    {
        command.Parameters.AddWithValue("$since", FormatTimestamp(filter.SinceUtc));
        command.Parameters.AddWithValue("$until", FormatTimestamp(filter.UntilUtc));
        command.Parameters.AddWithValue("$domain", NormalizeOptionalFilter(filter.Domain));
        command.Parameters.AddWithValue("$category", NormalizeOptionalFilter(filter.Category));
        command.Parameters.AddWithValue("$source", NormalizeOptionalFilter(filter.Source));
        command.Parameters.AddWithValue("$blocked", filter.Blocked switch
        {
            true => 1,
            false => 0,
            null => -1
        });
    }

    private static string FormatTimestamp(DateTimeOffset value)
    {
        return value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
    }

    private static string NormalizeOptionalFilter(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? ""
            : value.Trim();
    }

    public static string NormalizeDomain(string domain)
    {
        return domain.Trim().TrimStart('*', '.').TrimEnd('.').ToLowerInvariant();
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }
}
