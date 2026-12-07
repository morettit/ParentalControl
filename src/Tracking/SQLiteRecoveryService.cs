using Microsoft.Data.Sqlite;
using ParentalControl.Configuration;

namespace ParentalControl.Tracking;

public sealed class SQLiteRecoveryService
{
    private readonly TrackingOptions _options;

    public SQLiteRecoveryService(TrackingOptions options)
    {
        _options = options;
    }

    public async Task<SQLiteRecoveryResult> InitializeAsync(
        CancellationToken cancellationToken = default)
    {
        var databasePath = Path.GetFullPath(_options.DatabasePath);
        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (!File.Exists(databasePath))
        {
            await CreateSchemaAsync(databasePath, cancellationToken);
            await BackupAsync(databasePath, cancellationToken);
            return SQLiteRecoveryResult.Created;
        }

        var integrity = await CheckIntegrityAsync(databasePath, cancellationToken);
        if (integrity == "ok")
        {
            await CreateSchemaAsync(databasePath, cancellationToken);
            await SetSchemaVersionAsync(databasePath, cancellationToken);
            await BackupAsync(databasePath, cancellationToken);
            return SQLiteRecoveryResult.Repaired;
        }

        var restored = await RestoreLatestBackupAsync(
            databasePath,
            cancellationToken);
        if (restored)
        {
            return SQLiteRecoveryResult.Restored;
        }

        SqliteConnection.ClearAllPools();
        DeleteDatabaseFiles(databasePath);
        await CreateSchemaAsync(databasePath, cancellationToken);
        await SetSchemaVersionAsync(databasePath, cancellationToken);
        return SQLiteRecoveryResult.Recreated;
    }

    public async Task<bool> IntegrityCheckAsync(
        CancellationToken cancellationToken = default)
    {
        var databasePath = Path.GetFullPath(_options.DatabasePath);
        if (!File.Exists(databasePath))
        {
            await CreateSchemaAsync(databasePath, cancellationToken);
        }

        return await CheckIntegrityAsync(databasePath, cancellationToken) == "ok";
    }

    public async Task<string> BackupAsync(
        CancellationToken cancellationToken = default)
    {
        var databasePath = Path.GetFullPath(_options.DatabasePath);
        return await BackupAsync(databasePath, cancellationToken);
    }

    public async Task<bool> RepairAsync(
        CancellationToken cancellationToken = default)
    {
        var databasePath = Path.GetFullPath(_options.DatabasePath);
        if (!File.Exists(databasePath))
        {
            await CreateSchemaAsync(databasePath, cancellationToken);
            return true;
        }

        if (await CheckIntegrityAsync(databasePath, cancellationToken) == "ok")
        {
            await CreateSchemaAsync(databasePath, cancellationToken);
            await SetSchemaVersionAsync(databasePath, cancellationToken);
            return true;
        }

        return await RestoreLatestBackupAsync(databasePath, cancellationToken);
    }

    public async Task ResetAsync(
        CancellationToken cancellationToken = default)
    {
        var databasePath = Path.GetFullPath(_options.DatabasePath);
        if (File.Exists(databasePath))
        {
            if (await CheckIntegrityAsync(databasePath, cancellationToken) == "ok")
            {
                await BackupAsync(databasePath, cancellationToken);
            }
            SqliteConnection.ClearAllPools();
            DeleteDatabaseFiles(databasePath);
        }

        await CreateSchemaAsync(databasePath, cancellationToken);
        await SetSchemaVersionAsync(databasePath, cancellationToken);
    }

    private async Task<string> CheckIntegrityAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new SqliteConnection(
                $"Data Source={databasePath};Mode=ReadOnly;Pooling=false");
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA integrity_check;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var results = new List<string>();
            while (await reader.ReadAsync(cancellationToken))
            {
                results.Add(reader.GetString(0));
            }
            return results.Count == 1 ? results[0] : string.Join("; ", results);
        }
        catch (SqliteException)
        {
            return "corrupt";
        }
        catch (IOException)
        {
            return "corrupt";
        }
    }

    private async Task CreateSchemaAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var connection = new SqliteConnection(
            $"Data Source={databasePath};Pooling=false");
        await connection.OpenAsync(cancellationToken);

        foreach (var pragma in new[]
        {
            "PRAGMA journal_mode=WAL;",
            "PRAGMA synchronous=NORMAL;",
            "PRAGMA foreign_keys=ON;"
        })
        {
            await using var pragmaCommand = connection.CreateCommand();
            pragmaCommand.CommandText = pragma;
            await pragmaCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);
        foreach (var sql in SchemaStatements)
        {
            await using var command = connection.CreateCommand();
            command.Transaction = (SqliteTransaction)transaction;
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task SetSchemaVersionAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(
            $"Data Source={databasePath};Pooling=false");
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        var version = Math.Clamp(_options.SchemaVersion, 1, int.MaxValue);
        command.CommandText =
            $"PRAGMA user_version = {version};";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<string> BackupAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        var backupDirectory = Path.GetFullPath(_options.BackupDirectory);
        Directory.CreateDirectory(backupDirectory);

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        var backupPath = Path.Combine(
            backupDirectory,
            $"tracking-{stamp}-{Guid.NewGuid():N}.db");

        await using var source = new SqliteConnection(
            $"Data Source={databasePath};Mode=ReadOnly;Pooling=false");
        await source.OpenAsync(cancellationToken);
        await using var destination = new SqliteConnection(
            $"Data Source={backupPath};Pooling=false");
        await destination.OpenAsync(cancellationToken);
        source.BackupDatabase(destination);

        await PruneBackupsAsync(backupDirectory);
        return backupPath;
    }

    private async Task<bool> RestoreLatestBackupAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        var backupDirectory = Path.GetFullPath(_options.BackupDirectory);
        if (!Directory.Exists(backupDirectory))
        {
            return false;
        }

        var latest = Directory.GetFiles(backupDirectory, "tracking-*.db")
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        if (latest is null)
        {
            return false;
        }

        try
        {
            SqliteConnection.ClearAllPools();
            DeleteDatabaseFiles(databasePath);

            await using var source = new SqliteConnection(
                $"Data Source={latest};Mode=ReadOnly;Pooling=false");
            await source.OpenAsync(cancellationToken);
            await using var destination = new SqliteConnection(
                $"Data Source={databasePath};Pooling=false");
            await destination.OpenAsync(cancellationToken);
            source.BackupDatabase(destination);

            if (await CheckIntegrityAsync(databasePath, cancellationToken) == "ok")
            {
                await CreateSchemaAsync(databasePath, cancellationToken);
                await SetSchemaVersionAsync(databasePath, cancellationToken);
                return true;
            }
        }
        catch (SqliteException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }

        return false;
    }

    private static void DeleteDatabaseFiles(string databasePath)
    {
        foreach (var path in new[]
        {
            databasePath,
            databasePath + "-wal",
            databasePath + "-shm"
        })
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private Task PruneBackupsAsync(string backupDirectory)
    {
        var keep = Math.Max(1, _options.BackupCount);
        var backups = Directory.GetFiles(backupDirectory, "tracking-*.db")
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .Skip(keep)
            .ToArray();
        foreach (var backup in backups)
        {
            File.Delete(backup);
        }
        return Task.CompletedTask;
    }

    private static readonly string[] SchemaStatements =
    [
        "CREATE TABLE IF NOT EXISTS blocked_attempts (id INTEGER PRIMARY KEY AUTOINCREMENT, timestamp_utc TEXT NOT NULL, domain TEXT NOT NULL, category TEXT NOT NULL, source TEXT NOT NULL, blocked INTEGER NOT NULL CHECK (blocked IN (0, 1)))",
        "CREATE TABLE IF NOT EXISTS domain_daily_aggregates (day_utc TEXT NOT NULL, domain TEXT NOT NULL, category TEXT NOT NULL, access_count INTEGER NOT NULL, PRIMARY KEY (day_utc, domain, category))",
        "CREATE TABLE IF NOT EXISTS category_monthly_aggregates (month_utc TEXT NOT NULL, category TEXT NOT NULL, access_count INTEGER NOT NULL, PRIMARY KEY (month_utc, category))",
        "CREATE INDEX IF NOT EXISTS ix_blocked_attempts_timestamp ON blocked_attempts(timestamp_utc)",
        "CREATE INDEX IF NOT EXISTS ix_blocked_attempts_domain ON blocked_attempts(domain)",
        "CREATE INDEX IF NOT EXISTS ix_domain_daily_aggregates_day ON domain_daily_aggregates(day_utc)",
        "CREATE INDEX IF NOT EXISTS ix_category_monthly_aggregates_month ON category_monthly_aggregates(month_utc)"
    ];
}

public enum SQLiteRecoveryResult
{
    Created,
    Repaired,
    Restored,
    Recreated
}
