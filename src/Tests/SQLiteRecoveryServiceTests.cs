using Microsoft.Data.Sqlite;
using ParentalControl.Configuration;
using ParentalControl.Tracking;

namespace ParentalControl.Tests;

public sealed class SQLiteRecoveryServiceTests
{
    private static readonly int[] AllMigrations = [1, 2, 3];

    [Fact]
    public void MigrationScripts_AreEmbeddedAndVersioned()
    {
        var assembly = typeof(SQLiteRecoveryService).Assembly;
        var scripts = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(
                "ParentalControl.Database.Migrations.",
                StringComparison.Ordinal))
            .ToArray();

        Assert.Contains(
            scripts,
            name => name.Contains("001_initial_schema.sql", StringComparison.Ordinal));
        Assert.Contains(
            scripts,
            name => name.Contains("002_indexes.sql", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Initialize_CreatesMissingDatabaseAndSchema()
    {
        await using var fixture = await RecoveryFixture.CreateAsync();

        var result = await fixture.Recovery.InitializeAsync();

        Assert.Equal(SQLiteRecoveryResult.Created, result);
        Assert.True(await fixture.Recovery.IntegrityCheckAsync());
        Assert.Equal(1, await CountTableAsync(
            fixture.DatabasePath,
            "blocked_attempts"));
    }

    [Fact]
    public async Task IntegrityCheck_ReturnsFalseForCorruptDatabase()
    {
        await using var fixture = await RecoveryFixture.CreateAsync();
        await fixture.Recovery.InitializeAsync();

        await using (var connection = new SqliteConnection(
                         $"Data Source={fixture.DatabasePath};Pooling=false"))
        {
            await connection.OpenAsync();
        }
        await File.WriteAllBytesAsync(
            fixture.DatabasePath,
            "this is not a sqlite database"u8.ToArray());

        Assert.False(await fixture.Recovery.IntegrityCheckAsync());
    }

    [Fact]
    public async Task Initialize_RepairsMissingDatabaseAfterCorruption()
    {
        await using var fixture = await RecoveryFixture.CreateAsync();
        await fixture.Recovery.InitializeAsync();
        await File.WriteAllBytesAsync(
            fixture.DatabasePath,
            "corrupt"u8.ToArray());

        var result = await fixture.Recovery.InitializeAsync();

        Assert.True(
            result is SQLiteRecoveryResult.Recreated
                or SQLiteRecoveryResult.Restored);
        Assert.True(await fixture.Recovery.IntegrityCheckAsync());
    }

    [Fact]
    public async Task Backup_CreatesAValidSQLiteBackup()
    {
        await using var fixture = await RecoveryFixture.CreateAsync();
        await fixture.Recovery.InitializeAsync();

        var backupPath = await fixture.Recovery.BackupAsync();

        Assert.True(File.Exists(backupPath));
        await using var connection = new SqliteConnection(
            $"Data Source={backupPath};Mode=ReadOnly");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check;";
        Assert.Equal("ok", await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Reset_RemovesCorruptionAndRecreatesSchema()
    {
        await using var fixture = await RecoveryFixture.CreateAsync();
        await fixture.Recovery.InitializeAsync();
        await File.WriteAllBytesAsync(
            fixture.DatabasePath,
            "corrupt"u8.ToArray());

        await fixture.Recovery.ResetAsync();

        Assert.True(await fixture.Recovery.IntegrityCheckAsync());
    }

    [Fact]
    public async Task Repair_CreatesMissingDatabase()
    {
        await using var fixture = await RecoveryFixture.CreateAsync();

        Assert.Equal(
            SQLiteRecoveryResult.Created,
            await fixture.Recovery.RepairAsync());
        Assert.True(await fixture.Recovery.IntegrityCheckAsync());
    }

    [Fact]
    public async Task Repair_RestoresTheNewestValidBackupWhenTheLatestOneIsDamaged()
    {
        await using var fixture = await RecoveryFixture.CreateAsync();
        await fixture.Recovery.InitializeAsync();
        foreach (var initialBackup in Directory.GetFiles(fixture.BackupDirectory))
        {
            File.Delete(initialBackup);
        }
        await InsertAttemptAsync(fixture.DatabasePath, "kept.example");
        var validBackup = await fixture.Recovery.BackupAsync();
        File.SetLastWriteTimeUtc(validBackup, DateTime.UtcNow.AddMinutes(-5));
        var damagedBackup = Path.Combine(
            fixture.BackupDirectory,
            "tracking-29991231-235959-damaged.db");
        await File.WriteAllBytesAsync(damagedBackup, "not a database"u8.ToArray());
        File.SetLastWriteTimeUtc(damagedBackup, DateTime.UtcNow);
        SqliteConnection.ClearAllPools();
        await File.WriteAllBytesAsync(fixture.DatabasePath, "corrupt"u8.ToArray());

        var result = await fixture.Recovery.RepairAsync();

        Assert.Equal(SQLiteRecoveryResult.Restored, result);
        Assert.Equal(1, await CountAttemptsAsync(fixture.DatabasePath, "kept.example"));
    }

    [Fact]
    public async Task Repair_RecreatesAnEmptyDatabaseWhenNoBackupIsValid()
    {
        await using var fixture = await RecoveryFixture.CreateAsync();
        Directory.CreateDirectory(fixture.BackupDirectory);
        await File.WriteAllBytesAsync(
            Path.Combine(fixture.BackupDirectory, "tracking-damaged.db"),
            "not a database"u8.ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(fixture.DatabasePath)!);
        await File.WriteAllBytesAsync(fixture.DatabasePath, "corrupt"u8.ToArray());

        var result = await fixture.Recovery.RepairAsync();

        Assert.Equal(SQLiteRecoveryResult.Recreated, result);
        Assert.True(await fixture.Recovery.IntegrityCheckAsync());
    }

    [Fact]
    public async Task Migrations_AreRecordedOnceAndUpgradeLegacyDatabases()
    {
        await using var fixture = await RecoveryFixture.CreateAsync();
        Directory.CreateDirectory(Path.GetDirectoryName(fixture.DatabasePath)!);
        await using (var legacy = new SqliteConnection(
                         $"Data Source={fixture.DatabasePath};Pooling=false"))
        {
            await legacy.OpenAsync();
            await using var command = legacy.CreateCommand();
            command.CommandText = """
                CREATE TABLE blocked_attempts (id INTEGER PRIMARY KEY AUTOINCREMENT, timestamp_utc TEXT NOT NULL, domain TEXT NOT NULL, category TEXT NOT NULL, source TEXT NOT NULL, blocked INTEGER NOT NULL);
                PRAGMA user_version = 2;
                """;
            await command.ExecuteNonQueryAsync();
        }

        await fixture.Recovery.InitializeAsync();
        await fixture.Recovery.InitializeAsync();

        var applied = await ReadAppliedMigrationsAsync(fixture.DatabasePath);
        Assert.Equal(AllMigrations, applied);
        Assert.Equal(1, await CountTableAsync(fixture.DatabasePath, "domain_daily_aggregates"));
        await using var upgraded = new SqliteConnection($"Data Source={fixture.DatabasePath};Pooling=false");
        await upgraded.OpenAsync();
        await using var columns = upgraded.CreateCommand();
        columns.CommandText = """
            SELECT COUNT(*) FROM pragma_table_info('blocked_attempts')
            WHERE name IN ('user_sid', 'user_name');
            """;
        Assert.Equal(2L, await columns.ExecuteScalarAsync());
    }

    private static async Task InsertAttemptAsync(string databasePath, string domain)
    {
        await using var connection = new SqliteConnection(
            $"Data Source={databasePath};Pooling=false");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO blocked_attempts (timestamp_utc, domain, category, source, blocked)
            VALUES ('2026-12-06T12:00:00.0000000Z', $domain, 'adult', 'test', 1);
            """;
        command.Parameters.AddWithValue("$domain", domain);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> CountAttemptsAsync(string databasePath, string domain)
    {
        await using var connection = new SqliteConnection(
            $"Data Source={databasePath};Mode=ReadOnly;Pooling=false");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM blocked_attempts WHERE domain = $domain;";
        command.Parameters.AddWithValue("$domain", domain);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task<int[]> ReadAppliedMigrationsAsync(string databasePath)
    {
        await using var connection = new SqliteConnection(
            $"Data Source={databasePath};Mode=ReadOnly;Pooling=false");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT version FROM schema_migrations ORDER BY version;";
        var versions = new List<int>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            versions.Add(reader.GetInt32(0));
        }
        return versions.ToArray();
    }

    [Fact]
    public async Task Backup_PrunesOldBackupFiles()
    {
        await using var fixture = await RecoveryFixture.CreateAsync(
            backupCount: 2);
        await fixture.Recovery.InitializeAsync();

        await fixture.Recovery.BackupAsync();
        await fixture.Recovery.BackupAsync();
        await fixture.Recovery.BackupAsync();

        Assert.Equal(
            2,
            Directory.GetFiles(fixture.BackupDirectory, "tracking-*.db").Length);
    }

    private static async Task<int> CountTableAsync(
        string databasePath,
        string table)
    {
        await using var connection = new SqliteConnection(
            $"Data Source={databasePath};Mode=ReadOnly");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='{table}';";
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private sealed class RecoveryFixture : IAsyncDisposable
    {
        private readonly string _directory;

        public string DatabasePath { get; }
        public string BackupDirectory { get; }
        public SQLiteRecoveryService Recovery { get; }

        private RecoveryFixture(
            string directory,
            string databasePath,
            string backupDirectory,
            SQLiteRecoveryService recovery)
        {
            _directory = directory;
            DatabasePath = databasePath;
            BackupDirectory = backupDirectory;
            Recovery = recovery;
        }

        public static Task<RecoveryFixture> CreateAsync(int backupCount = 7)
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "ParentalControl.Tests",
                Guid.NewGuid().ToString("N"));
            var databasePath = Path.Combine(directory, "tracking.db");
            var backupDirectory = Path.Combine(directory, "backups");
            var recovery = new SQLiteRecoveryService(new TrackingOptions
            {
                DatabasePath = databasePath,
                BackupDirectory = backupDirectory,
                BackupCount = backupCount
            });
            return Task.FromResult(
                new RecoveryFixture(
                    directory,
                    databasePath,
                    backupDirectory,
                    recovery));
        }

        public ValueTask DisposeAsync()
        {
            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(_directory))
                {
                    Directory.Delete(_directory, recursive: true);
                }
            }
            catch (IOException)
            {
                // SQLite may release its file handles shortly after disposal.
            }
            return ValueTask.CompletedTask;
        }
    }
}
