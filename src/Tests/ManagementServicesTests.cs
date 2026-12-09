using System.Diagnostics;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Tracking;

namespace ParentalControl.Tests;

public sealed class ManagementServicesTests
{
    [Fact]
    public async Task TaskScheduler_InstallAndRemoveRunTheCliElevated()
    {
        using var directory = new TemporaryDirectory();
        var cli = directory.Combine(TaskSchedulerService.CliExecutableName);
        await File.WriteAllTextAsync(cli, "");
        var started = new List<ProcessStartInfo>();
        var scheduler = new TaskSchedulerService(cli, (startInfo, _) =>
        {
            started.Add(startInfo);
            return Task.FromResult(0);
        });

        Assert.True(await scheduler.InstallAsync());
        Assert.True(await scheduler.RemoveAsync());

        Assert.Equal(["--install-task", "--uninstall-task"], started.Select(info => info.Arguments).ToArray());
        Assert.All(started, info =>
        {
            Assert.Equal(cli, info.FileName);
            Assert.Equal("runas", info.Verb);
            Assert.True(info.UseShellExecute);
        });
    }

    [Fact]
    public async Task TaskScheduler_MissingCliFailsWithoutStartingAnyProcess()
    {
        using var directory = new TemporaryDirectory();
        var started = false;
        var scheduler = new TaskSchedulerService(
            directory.Combine(TaskSchedulerService.CliExecutableName),
            (_, _) =>
            {
                started = true;
                return Task.FromResult(0);
            });

        await Assert.ThrowsAsync<FileNotFoundException>(() => scheduler.InstallAsync());
        await Assert.ThrowsAsync<FileNotFoundException>(() => scheduler.RemoveAsync());
        Assert.False(started);
    }

    [Fact]
    public async Task TaskScheduler_QueriesSchtasksFromTheSystemDirectory()
    {
        ProcessStartInfo? query = null;
        var scheduler = new TaskSchedulerService(
            "ParentalControl.exe",
            (startInfo, _) =>
            {
                query = startInfo;
                return Task.FromResult(1);
            });

        Assert.False(await scheduler.IsInstalledAsync());
        Assert.NotNull(query);
        Assert.Equal(
            Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
            query.FileName);
        Assert.Equal("/Query /TN \"ParentalControl Startup\"", query.Arguments);
    }

    [Fact]
    public async Task TaskScheduler_DefaultRunnerQueriesWithoutThrowing()
    {
        var scheduler = new TaskSchedulerService("ParentalControl.exe");

        var exception = await Record.ExceptionAsync(() => scheduler.IsInstalledAsync());

        Assert.Null(exception);
    }

    [Theory]
    [InlineData("netsh.exe", "netsh.exe")]
    [InlineData("ipconfig", "ipconfig.exe")]
    [InlineData("powershell.exe", "WindowsPowerShell\\v1.0\\powershell.exe")]
    public void SystemTools_ResolvesBareNamesToTheSystemDirectory(
        string fileName,
        string expectedRelativePath)
    {
        Assert.Equal(
            Path.Combine(Environment.SystemDirectory, expectedRelativePath),
            SystemTools.Resolve(fileName));
    }

    [Fact]
    public void SystemTools_KeepsExplicitPaths()
    {
        const string explicitPath = @"C:\Tools\custom.exe";

        Assert.Equal(explicitPath, SystemTools.Resolve(explicitPath));
    }

    [Fact]
    public async Task TrackingQuery_ReturnsAnEmptyResultWithoutCreatingTheDatabase()
    {
        using var directory = new TemporaryDirectory();
        var options = CreateOptions(directory);
        var service = new TrackingQueryService(options);
        var filter = new HistoryFilter(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow);

        var result = await service.QueryAsync(filter, 25, 0);

        Assert.Equal(0, result.Summary.Total);
        Assert.Empty(await service.ExportAsync(filter));
        Assert.Empty(await service.ReadFilterOptionsAsync("category"));
        Assert.False(File.Exists(options.DatabasePath));
    }

    [Fact]
    public async Task TrackingQuery_ReadsHistoryWithoutCreatingBackups()
    {
        using var directory = new TemporaryDirectory();
        var options = CreateOptions(directory);
        var timestamp = DateTimeOffset.UtcNow.AddMinutes(-5);
        await using (var store = new SQLiteTrackingStore(options))
        {
            await store.InitializeAsync();
            await store.WriteAsync([
                new TrackingRecord(timestamp, "one.example", "adult", "oisd", true),
                new TrackingRecord(timestamp, "two.example", "social", "hagezi", true)
            ]);
        }
        var backupsBefore = Directory.GetFiles(options.BackupDirectory).Length;
        var service = new TrackingQueryService(options);
        var filter = new HistoryFilter(timestamp.AddMinutes(-1), DateTimeOffset.UtcNow);

        var result = await service.QueryAsync(filter, 25, 0);
        var export = await service.ExportAsync(filter with { Category = "social" });
        var categories = await service.ReadFilterOptionsAsync("category");

        Assert.Equal(2, result.Summary.Total);
        Assert.Equal("two.example", Assert.Single(export).Domain);
        Assert.Equal(["adult", "social"], categories);
        Assert.Equal(backupsBefore, Directory.GetFiles(options.BackupDirectory).Length);
    }

    private static TrackingOptions CreateOptions(TemporaryDirectory directory)
    {
        return new TrackingOptions
        {
            DatabasePath = directory.Combine(Path.Combine("data", "tracking.db")),
            BackupDirectory = directory.Combine("backups")
        };
    }
}
