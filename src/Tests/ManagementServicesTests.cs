using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Data.Sqlite;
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
            // Neither the service nor the task is found: only the CLI succeeds.
            return Task.FromResult(startInfo.FileName == cli ? 0 : 1);
        });

        Assert.True(await scheduler.InstallAsync());
        Assert.True(await scheduler.RemoveAsync());

        var cliRuns = started.Where(info => info.FileName == cli).ToArray();
        Assert.Equal(["--install-task", "--uninstall-task"], cliRuns.Select(info => info.Arguments).ToArray());
        Assert.All(cliRuns, info =>
        {
            Assert.Equal("runas", info.Verb);
            Assert.True(info.UseShellExecute);
        });
    }

    [Theory]
    [InlineData(0, 1, ProtectionInstallation.Service, "--uninstall-service")]
    [InlineData(0, 0, ProtectionInstallation.Service, "--uninstall-service")]
    [InlineData(1060, 0, ProtectionInstallation.Task, "--uninstall-task")]
    [InlineData(1060, 1, ProtectionInstallation.None, "--uninstall-task")]
    public async Task TaskScheduler_DetectsTheServiceOrTheStartupTask(
        int serviceQueryExitCode,
        int taskQueryExitCode,
        ProtectionInstallation expected,
        string expectedRemoval)
    {
        using var directory = new TemporaryDirectory();
        var cli = directory.Combine(TaskSchedulerService.CliExecutableName);
        await File.WriteAllTextAsync(cli, "");
        var removal = "";
        var scheduler = new TaskSchedulerService(cli, (startInfo, _) =>
        {
            if (startInfo.FileName == cli)
            {
                removal = startInfo.Arguments;
                return Task.FromResult(0);
            }
            return Task.FromResult(startInfo.FileName.EndsWith("sc.exe", StringComparison.OrdinalIgnoreCase)
                ? serviceQueryExitCode
                : taskQueryExitCode);
        });

        Assert.Equal(expected, await scheduler.GetInstallationAsync());
        Assert.True(await scheduler.RemoveAsync());
        Assert.Equal(expectedRemoval, removal);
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
    public async Task TaskScheduler_QueriesTheServiceAndTheTaskFromTheSystemDirectory()
    {
        var queries = new List<ProcessStartInfo>();
        var scheduler = new TaskSchedulerService(
            "ParentalControl.exe",
            (startInfo, _) =>
            {
                queries.Add(startInfo);
                return Task.FromResult(1);
            });

        Assert.Equal(ProtectionInstallation.None, await scheduler.GetInstallationAsync());
        Assert.Collection(
            queries,
            service =>
            {
                Assert.Equal(Path.Combine(Environment.SystemDirectory, "sc.exe"), service.FileName);
                Assert.Equal("query \"ParentalControl\"", service.Arguments);
            },
            task =>
            {
                Assert.Equal(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), task.FileName);
                Assert.Equal("/Query /TN \"ParentalControl Startup\"", task.Arguments);
            });
        Assert.All(queries, query => Assert.False(query.UseShellExecute));
    }

    [Fact]
    public async Task TaskScheduler_DefaultRunnerQueriesWithoutThrowing()
    {
        var scheduler = new TaskSchedulerService("ParentalControl.exe");

        var exception = await Record.ExceptionAsync(() => scheduler.GetInstallationAsync());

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
        Assert.Empty(await service.ReadUsersAsync());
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
                new TrackingRecord(timestamp, "one.example", "adult", "oisd", true, "S-1-5-21-1-2-3-1002", "Marco"),
                new TrackingRecord(timestamp, "two.example", "social", "hagezi", true)
            ]);
        }
        var backupsBefore = Directory.GetFiles(options.BackupDirectory).Length;
        var service = new TrackingQueryService(options);
        var filter = new HistoryFilter(timestamp.AddMinutes(-1), DateTimeOffset.UtcNow);

        var result = await service.QueryAsync(filter, 25, 0);
        var export = await service.ExportAsync(filter with { Category = "social" });
        var categories = await service.ReadFilterOptionsAsync("category");
        var users = await service.ReadUsersAsync();

        Assert.Equal(2, result.Summary.Total);
        Assert.Equal("two.example", Assert.Single(export).Domain);
        Assert.Equal(["adult", "social"], categories);
        Assert.Equal(new HistoryUser("S-1-5-21-1-2-3-1002", "Marco"), Assert.Single(users));
        Assert.Equal(backupsBefore, Directory.GetFiles(options.BackupDirectory).Length);
    }

    [Fact]
    public async Task TrackingQuery_ReadsADatabaseTheProtectionHasNotUpgradedYet()
    {
        using var directory = new TemporaryDirectory();
        var options = CreateOptions(directory);
        Directory.CreateDirectory(Path.GetDirectoryName(options.DatabasePath)!);
        var timestamp = DateTimeOffset.UtcNow.AddMinutes(-5);
        await using (var legacy = new SqliteConnection($"Data Source={options.DatabasePath};Pooling=false"))
        {
            await legacy.OpenAsync();
            await using var command = legacy.CreateCommand();
            command.CommandText = """
                CREATE TABLE blocked_attempts (id INTEGER PRIMARY KEY AUTOINCREMENT, timestamp_utc TEXT NOT NULL, domain TEXT NOT NULL, category TEXT NOT NULL, source TEXT NOT NULL, blocked INTEGER NOT NULL);
                INSERT INTO blocked_attempts (timestamp_utc, domain, category, source, blocked)
                VALUES ($timestamp, 'old.example', 'adult', 'hosts-blocklist', 1);
                """;
            command.Parameters.AddWithValue("$timestamp", timestamp.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
            await command.ExecuteNonQueryAsync();
        }
        var service = new TrackingQueryService(options);
        var filter = new HistoryFilter(timestamp.AddMinutes(-1), DateTimeOffset.UtcNow);

        var result = await service.QueryAsync(filter, 25, 0);
        var export = await service.ExportAsync(filter);
        var byUser = await service.QueryAsync(filter with { UserSid = "S-1-5-21-1-2-3-1002" }, 25, 0);

        // Until the protection applies migration 003, the blocks simply have no user.
        Assert.Equal("old.example", Assert.Single(result.Records).Domain);
        Assert.Equal("", Assert.Single(export).UserSid);
        Assert.Equal(0, byUser.Summary.Total);
        Assert.Empty(await service.ReadUsersAsync());
        await using var check = new SqliteConnection($"Data Source={options.DatabasePath};Pooling=false");
        await check.OpenAsync();
        await using var columns = check.CreateCommand();
        columns.CommandText = "SELECT COUNT(*) FROM pragma_table_info('blocked_attempts') WHERE name = 'user_sid';";
        Assert.Equal(0L, await columns.ExecuteScalarAsync());
    }

    private static TrackingOptions CreateOptions(TemporaryDirectory directory)
    {
        return new TrackingOptions
        {
            DatabasePath = directory.Combine(Path.Combine("data", "tracking.db")),
            BackupDirectory = directory.Combine("backups")
        };
    }

    [Fact]
    public void InstallationPaths_ResolveTheStatusFileNextToTheSettings()
    {
        var settings = Path.Combine(Path.GetTempPath(), "installed", "appsettings.json");

        Assert.Equal(
            Path.Combine(Path.GetTempPath(), "installed", "status.json"),
            InstallationPaths.ResolveStatusPath(settings));
    }

    [Fact]
    public void InstallationPaths_DetectWhetherTheSettingsCanBeReplaced()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");

        Assert.True(InstallationPaths.CanModifySettings(settings));
        File.WriteAllText(settings, "{}");
        Assert.True(InstallationPaths.CanModifySettings(settings));
        Assert.False(InstallationPaths.CanModifySettings(directory.Combine(Path.Combine("missing", "appsettings.json"))));

        File.SetAttributes(settings, FileAttributes.ReadOnly);
        try
        {
            Assert.False(InstallationPaths.CanModifySettings(settings));
        }
        finally
        {
            File.SetAttributes(settings, FileAttributes.Normal);
        }
        Assert.Empty(Directory.GetFiles(directory.Path, ".write-test-*"));
    }

    [Fact]
    public void InstallationPaths_ReportReadOnlyWhenTheDirectoryRejectsNewFiles()
    {
        using var directory = new TemporaryDirectory();
        var info = new DirectoryInfo(directory.Path);
        var security = info.GetAccessControl();
        var deny = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles,
            AccessControlType.Deny);
        security.AddAccessRule(deny);
        info.SetAccessControl(security);
        try
        {
            // Same situation as the installed settings for a user without administrator rights.
            Assert.False(InstallationPaths.CanModifySettings(directory.Combine("appsettings.json")));
        }
        finally
        {
            security.RemoveAccessRule(deny);
            info.SetAccessControl(security);
        }
    }

    [Fact]
    public void ServiceStatusFile_RoundTripsAndToleratesMissingOrInvalidFiles()
    {
        using var directory = new TemporaryDirectory();
        var file = new ServiceStatusFile(directory.Combine("status.json"));
        Assert.Null(file.Read());

        var status = new ServiceStatus
        {
            SettingsLoadedAt = DateTimeOffset.UtcNow.AddSeconds(-2),
            SettingsAppliedAt = DateTimeOffset.UtcNow,
            ListsUpdatedAt = DateTimeOffset.UtcNow,
            BlockedDomains = 42
        };
        file.Write(status);

        Assert.Equal(status, file.Read());
        Assert.False(File.Exists(file.Path + ".tmp"));

        File.WriteAllText(file.Path, "{ not json");
        Assert.Null(file.Read());
    }

    [Fact]
    public void ServiceStatus_SettingsCountAsAppliedOnlyAfterBeingReadAgain()
    {
        var savedAt = DateTimeOffset.UtcNow;

        Assert.False(new ServiceStatus().HasLoaded(savedAt));
        // A periodic refresh that ended after the save does not prove the new file was read.
        Assert.False(new ServiceStatus
        {
            SettingsLoadedAt = savedAt.AddMinutes(-5),
            SettingsAppliedAt = savedAt.AddSeconds(1)
        }.HasApplied(savedAt));

        var loaded = new ServiceStatus { SettingsLoadedAt = savedAt.AddSeconds(1) };
        Assert.True(loaded.HasLoaded(savedAt));
        Assert.False(loaded.HasApplied(savedAt));
        Assert.True((loaded with { SettingsAppliedAt = savedAt.AddSeconds(3) }).HasApplied(savedAt));
    }

    [Fact]
    public async Task DnsProbe_RecognizesAnAnsweringFilter()
    {
        using var server = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        server.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        var responder = Task.Run(async () =>
        {
            var buffer = new byte[512];
            var received = await server.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0));
            var query = buffer.AsSpan(0, received.ReceivedBytes).ToArray();
            // An unrelated packet first, then the real answer (SERVFAIL still proves the filter runs).
            await server.SendToAsync(new byte[] { 1, 2, 3 }, SocketFlags.None, received.RemoteEndPoint);
            await server.SendToAsync(DnsMessage.BuildFailureDnsResponse(query), SocketFlags.None, received.RemoteEndPoint);
            return query;
        });

        Assert.True(await new DnsProbe().IsRespondingAsync((IPEndPoint)server.LocalEndPoint!));

        var probe = await responder;
        Assert.Equal(DnsProbe.ProbeName, DnsMessage.TryReadDnsName(probe));
    }

    [Fact]
    public async Task DnsProbe_ReportsASilentOrMissingFilter()
    {
        using var silent = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        silent.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        var closedPort = new IPEndPoint(IPAddress.Loopback, TestNetwork.FindClosedUdpPort());
        var probe = new DnsProbe(TimeSpan.FromMilliseconds(300));

        Assert.False(await probe.IsRespondingAsync((IPEndPoint)silent.LocalEndPoint!));
        Assert.False(await probe.IsRespondingAsync(closedPort));
    }

    [Fact]
    public async Task DnsProbe_PropagatesCallerCancellation()
    {
        using var silent = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        silent.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new DnsProbe().IsRespondingAsync((IPEndPoint)silent.LocalEndPoint!, cancellation.Token));
    }

    [Fact]
    public void DnsProbe_QueryCarriesTheTransactionIdAndOneQuestion()
    {
        var query = DnsProbe.BuildQuery(0xBEEF);

        Assert.Equal(0xBE, query[0]);
        Assert.Equal(0xEF, query[1]);
        Assert.True(DnsMessage.TryReadQuestion(query, out var question));
        Assert.Equal(DnsProbe.ProbeName, question.Name);
        Assert.Equal(DnsMessage.TypeA, question.Type);
    }
}
