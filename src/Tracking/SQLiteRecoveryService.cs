using System.Globalization;
using Microsoft.Data.Sqlite;
using ParentalControl.Configuration;

namespace ParentalControl.Tracking;

public sealed class SQLiteRecoveryService
{
    private const string MigrationResourcePrefix = "ParentalControl.Database.Migrations.";
    private const string BackupSearchPattern = "tracking-*.db";

    private readonly TrackingOptions _options;

    public SQLiteRecoveryService(TrackingOptions options)
    {
        _options = options;
    }

    public async Task<SQLiteRecoveryResult> InitializeAsync(
        CancellationToken cancellationToken = default)
    {
        var databasePath = Path.GetFullPath(_options.DatabasePath);
        if (!File.Exists(databasePath))
        {
            await MigrateAsync(databasePath, cancellationToken);
            await BackupAsync(databasePath, cancellationToken);
            return SQLiteRecoveryResult.Created;
        }

        if (await CheckIntegrityAsync(databasePath, cancellationToken) == "ok")
        {
            await MigrateAsync(databasePath, cancellationToken);
            await BackupAsync(databasePath, cancellationToken);
            return SQLiteRecoveryResult.Repaired;
        }

        if (await RestoreLatestValidBackupAsync(databasePath, cancellationToken))
        {
            return SQLiteRecoveryResult.Restored;
        }

        await RecreateAsync(databasePath, cancellationToken);
        return SQLiteRecoveryResult.Recreated;
    }

    public async Task<bool> IntegrityCheckAsync(
        CancellationToken cancellationToken = default)
    {
        var databasePath = Path.GetFullPath(_options.DatabasePath);
        if (!File.Exists(databasePath))
        {
            await MigrateAsync(databasePath, cancellationToken);
        }

        return await CheckIntegrityAsync(databasePath, cancellationToken) == "ok";
    }

    public async Task<string> BackupAsync(
        CancellationToken cancellationToken = default)
    {
        var databasePath = Path.GetFullPath(_options.DatabasePath);
        return await BackupAsync(databasePath, cancellationToken);
    }

    public async Task<SQLiteRecoveryResult> RepairAsync(
        CancellationToken cancellationToken = default)
    {
        var databasePath = Path.GetFullPath(_options.DatabasePath);
        if (!File.Exists(databasePath))
        {
            await MigrateAsync(databasePath, cancellationToken);
            return SQLiteRecoveryResult.Created;
        }

        if (await CheckIntegrityAsync(databasePath, cancellationToken) == "ok")
        {
            await MigrateAsync(databasePath, cancellationToken);
            return SQLiteRecoveryResult.Repaired;
        }

        if (await RestoreLatestValidBackupAsync(databasePath, cancellationToken))
        {
            return SQLiteRecoveryResult.Restored;
        }

        await RecreateAsync(databasePath, cancellationToken);
        return SQLiteRecoveryResult.Recreated;
    }

    public async Task ResetAsync(
        CancellationToken cancellationToken = default)
    {
        var databasePath = Path.GetFullPath(_options.DatabasePath);
        if (File.Exists(databasePath) &&
            await CheckIntegrityAsync(databasePath, cancellationToken) == "ok")
        {
            await BackupAsync(databasePath, cancellationToken);
        }

        await RecreateAsync(databasePath, cancellationToken);
    }

    private static async Task RecreateAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        SqliteConnection.ClearAllPools();
        DeleteDatabaseFiles(databasePath);
        await MigrateAsync(databasePath, cancellationToken);
    }

    private static async Task<string> CheckIntegrityAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = CreateConnection(
                databasePath,
                SqliteOpenMode.ReadOnly);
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
        catch (Exception ex) when (ex is SqliteException or IOException)
        {
            return "corrupt";
        }
    }

    // Applies the embedded migrations that are not yet recorded in schema_migrations.
    // Each migration runs in its own transaction together with its bookkeeping row.
    private static async Task MigrateAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var connection = CreateConnection(
            databasePath,
            SqliteOpenMode.ReadWriteCreate);
        await connection.OpenAsync(cancellationToken);

        foreach (var statement in new[]
        {
            "PRAGMA journal_mode=WAL;",
            "PRAGMA synchronous=NORMAL;",
            """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version INTEGER PRIMARY KEY,
                name TEXT NOT NULL,
                applied_utc TEXT NOT NULL
            );
            """
        })
        {
            await ExecuteNonQueryAsync(connection, null, statement, cancellationToken);
        }

        var applied = await ReadAppliedMigrationsAsync(connection, cancellationToken);
        foreach (var migration in LoadMigrations()
                     .Where(migration => !applied.Contains(migration.Version)))
        {
            await using var transaction = (SqliteTransaction)await connection
                .BeginTransactionAsync(cancellationToken);
            foreach (var statement in migration.Statements)
            {
                await ExecuteNonQueryAsync(
                    connection,
                    transaction,
                    statement,
                    cancellationToken);
            }

            await using (var record = connection.CreateCommand())
            {
                record.Transaction = transaction;
                record.CommandText = """
                    INSERT INTO schema_migrations (version, name, applied_utc)
                    VALUES ($version, $name, $applied);
                    """;
                record.Parameters.AddWithValue("$version", migration.Version);
                record.Parameters.AddWithValue("$name", migration.Name);
                record.Parameters.AddWithValue(
                    "$applied",
                    DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                await record.ExecuteNonQueryAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
        }
    }

    private static async Task<HashSet<int>> ReadAppliedMigrationsAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        var versions = new HashSet<int>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT version FROM schema_migrations;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            versions.Add(reader.GetInt32(0));
        }
        return versions;
    }

    private static async Task ExecuteNonQueryAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<string> BackupAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        var backupDirectory = Path.GetFullPath(_options.BackupDirectory);
        Directory.CreateDirectory(backupDirectory);

        var stamp = DateTime.UtcNow.ToString(
            "yyyyMMdd-HHmmss",
            CultureInfo.InvariantCulture);
        var backupPath = Path.Combine(
            backupDirectory,
            $"tracking-{stamp}-{Guid.NewGuid():N}.db");

        await CopyDatabaseAsync(databasePath, backupPath, cancellationToken);
        PruneBackups(backupDirectory);
        return backupPath;
    }

    // Backups are verified before the damaged database is touched; the newest backup that
    // passes the integrity check wins, older ones are tried when newer ones are damaged.
    private async Task<bool> RestoreLatestValidBackupAsync(
        string databasePath,
        CancellationToken cancellationToken)
    {
        var backupDirectory = Path.GetFullPath(_options.BackupDirectory);
        if (!Directory.Exists(backupDirectory))
        {
            return false;
        }

        var backups = Directory.GetFiles(backupDirectory, BackupSearchPattern)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .ToArray();
        foreach (var backup in backups)
        {
            if (await CheckIntegrityAsync(backup, cancellationToken) != "ok")
            {
                continue;
            }

            try
            {
                SqliteConnection.ClearAllPools();
                DeleteDatabaseFiles(databasePath);
                await CopyDatabaseAsync(backup, databasePath, cancellationToken);
                if (await CheckIntegrityAsync(databasePath, cancellationToken) == "ok")
                {
                    await MigrateAsync(databasePath, cancellationToken);
                    return true;
                }
            }
            catch (Exception ex) when (ex is SqliteException or IOException)
            {
                // The backup could not be copied: try the next older one.
            }
        }
        return false;
    }

    private static async Task CopyDatabaseAsync(
        string sourcePath,
        string destinationPath,
        CancellationToken cancellationToken)
    {
        await using var source = CreateConnection(sourcePath, SqliteOpenMode.ReadOnly);
        await source.OpenAsync(cancellationToken);
        await using var destination = CreateConnection(
            destinationPath,
            SqliteOpenMode.ReadWriteCreate);
        await destination.OpenAsync(cancellationToken);
        source.BackupDatabase(destination);
    }

    private static SqliteConnection CreateConnection(
        string databasePath,
        SqliteOpenMode mode)
    {
        return new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = mode,
            Pooling = false
        }.ToString());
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

    private void PruneBackups(string backupDirectory)
    {
        var keep = Math.Max(1, _options.BackupCount);
        var backups = Directory.GetFiles(backupDirectory, BackupSearchPattern)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .Skip(keep)
            .ToArray();
        foreach (var backup in backups)
        {
            File.Delete(backup);
        }
    }

    private static List<Migration> LoadMigrations()
    {
        var assembly = typeof(SQLiteRecoveryService).Assembly;
        var migrations = new List<Migration>();
        foreach (var resourceName in assembly.GetManifestResourceNames()
                     .Where(name => name.StartsWith(
                         MigrationResourcePrefix,
                         StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
            {
                continue;
            }

            var name = resourceName[MigrationResourcePrefix.Length..];
            var separator = name.IndexOf('_');
            if (separator <= 0 ||
                !int.TryParse(
                    name[..separator],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var version))
            {
                throw new InvalidOperationException(
                    $"Migration '{name}' must start with a numeric version such as 003_.");
            }

            using var reader = new StreamReader(stream);
            var statements = reader.ReadToEnd()
                .Split(
                    ';',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(statement => !string.IsNullOrWhiteSpace(statement))
                .ToArray();
            migrations.Add(new Migration(version, name, statements));
        }
        return migrations.OrderBy(migration => migration.Version).ToList();
    }

    private sealed record Migration(
        int Version,
        string Name,
        IReadOnlyList<string> Statements);
}

public enum SQLiteRecoveryResult
{
    Created,
    Repaired,
    Restored,
    Recreated
}
