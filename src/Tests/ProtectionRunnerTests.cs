using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Tracking;

namespace ParentalControl.Tests;

[Collection(ConsoleCollection.Name)]
public sealed class ProtectionRunnerTests
{
    [Fact]
    public async Task CliCommands_UseTheProvidedOptionsWithoutSystemChanges()
    {
        using var directory = new TemporaryDirectory();
        var options = CreateOptions(directory, ["example.com"]);

        var (exitCodes, output, error) = await CaptureConsoleAsync(async () =>
        [
            await ProtectionRunner.StatusAsync(options),
            await ProtectionRunner.IntegrityCheckAsync(options),
            await ProtectionRunner.BackupDatabaseAsync(options),
            await ProtectionRunner.RepairDatabaseAsync(options),
            await ProtectionRunner.ResetDatabaseAsync(false, options),
            await ProtectionRunner.ResetDatabaseAsync(true, options),
            await ProtectionRunner.ApplyNowAsync(options)
        ]);

        Assert.Equal([0, 0, 0, 0, 2, 0, 0], exitCodes);
        Assert.Contains("\"TrackingEnabled\": true", output);
        Assert.Contains("Database integrity: OK", output);
        Assert.Contains("Database reset: OK", output);
        Assert.Contains("Blocked domains: 1", output);
        Assert.Contains("--reset-db --yes", error);
        Assert.True(File.Exists(options.Tracking.DatabasePath));
    }

    [Fact]
    public async Task ApplyNow_WithoutDomainsReturnsMissingInput()
    {
        using var directory = new TemporaryDirectory();

        var (exitCodes, _, error) = await CaptureConsoleAsync(async () =>
            [await ProtectionRunner.ApplyNowAsync(CreateOptions(directory, []))]);

        Assert.Equal([2], exitCodes);
        Assert.Contains("No blocked domains", error);
    }

    // Only Windows refuses a file that another program keeps open without sharing it: the locks
    // of Linux and macOS are advisory, and the repair goes ahead.
    [OSFact("windows")]
    public async Task RepairDatabase_ReportsALockedDatabaseInsteadOfCrashing()
    {
        using var directory = new TemporaryDirectory();
        var options = CreateOptions(directory, []);
        Directory.CreateDirectory(Path.GetDirectoryName(options.Tracking.DatabasePath)!);
        await File.WriteAllBytesAsync(options.Tracking.DatabasePath, "corrupt"u8.ToArray());

        int[] exitCodes;
        string error;
        await using (new FileStream(
                         options.Tracking.DatabasePath,
                         FileMode.Open,
                         FileAccess.Read,
                         FileShare.None))
        {
            (exitCodes, _, error) = await CaptureConsoleAsync(async () =>
                [await ProtectionRunner.RepairDatabaseAsync(options)]);
        }

        Assert.Equal([1], exitCodes);
        Assert.Contains("Database operation failed", error);
    }

    [Theory]
    [InlineData(SQLiteRecoveryResult.Created, "created")]
    [InlineData(SQLiteRecoveryResult.Repaired, "OK")]
    [InlineData(SQLiteRecoveryResult.Restored, "backup")]
    [InlineData(SQLiteRecoveryResult.Recreated, "recreated")]
    public void DescribeRepair_ExplainsWhatHappened(
        SQLiteRecoveryResult result,
        string expected)
    {
        Assert.Contains(expected, ProtectionRunner.DescribeRepair(result));
    }

    private static ProtectionOptions CreateOptions(
        TemporaryDirectory directory,
        string[] blockedDomains)
    {
        return new ProtectionOptions
        {
            BlockedDomains = blockedDomains,
            UpdateHostsFile = false,
            Tracking = new TrackingOptions
            {
                DatabasePath = directory.Combine(Path.Combine("data", "tracking.db")),
                BackupDirectory = directory.Combine("backups"),
                BackupCount = 3
            }
        };
    }

    private static async Task<(int[] ExitCodes, string Output, string Error)> CaptureConsoleAsync(
        Func<Task<int[]>> action)
    {
        var originalOutput = Console.Out;
        var originalError = Console.Error;
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);
        try
        {
            var exitCodes = await action();
            return (exitCodes, output.ToString(), error.ToString());
        }
        finally
        {
            Console.SetOut(originalOutput);
            Console.SetError(originalError);
        }
    }
}
