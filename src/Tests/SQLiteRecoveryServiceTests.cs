using Microsoft.Data.Sqlite;
using ParentalControl.Configuration;
using ParentalControl.Tracking;

namespace ParentalControl.Tests;

public sealed class SQLiteRecoveryServiceTests
{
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

        Assert.True(await fixture.Recovery.RepairAsync());
        Assert.True(await fixture.Recovery.IntegrityCheckAsync());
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
                BackupCount = backupCount,
                SchemaVersion = 1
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
            try
            {
                if (Directory.Exists(_directory))
                {
                    Directory.Delete(_directory, recursive: true);
                }
            }
            catch
            {
            }
            return ValueTask.CompletedTask;
        }
    }
}
