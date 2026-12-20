using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Tracking;
using ParentalControl.Windows;

namespace ParentalControl.Application;

public static class ProtectionRunner
{
    private const int FailureExitCode = 1;
    private const int MissingInputExitCode = 2;
    private const int AdministratorRequiredExitCode = 5;

    private static readonly JsonSerializerOptions StatusJsonOptions = new()
    {
        WriteIndented = true
    };

    public static async Task<int> StatusAsync(ProtectionOptions? options = null)
    {
        options ??= LoadOptions();
        var databasePath = Path.GetFullPath(options.Tracking.DatabasePath);
        var status = BuildStatusSnapshot(options, databasePath);
        await Console.Out.WriteLineAsync(
            JsonSerializer.Serialize(status, StatusJsonOptions));
        return 0;
    }

    public static ProtectionStatusSnapshot BuildStatusSnapshot(
        ProtectionOptions options,
        string databasePath)
    {
        return new ProtectionStatusSnapshot(
            options.Tracking.Enabled,
            databasePath,
            File.Exists(databasePath),
            options.UpdateHostsFile,
            options.RefreshIntervalMinutes);
    }

    public static Task<int> IntegrityCheckAsync(ProtectionOptions? options = null)
    {
        return RunMaintenanceAsync(options, async service =>
        {
            var valid = await service.IntegrityCheckAsync();
            await Console.Out.WriteLineAsync(
                valid ? "Database integrity: OK" : "Database integrity: INVALID");
            return valid ? 0 : FailureExitCode;
        });
    }

    public static Task<int> BackupDatabaseAsync(ProtectionOptions? options = null)
    {
        return RunMaintenanceAsync(options, async service =>
        {
            await Console.Out.WriteLineAsync(await service.BackupAsync());
            return 0;
        });
    }

    public static Task<int> RepairDatabaseAsync(ProtectionOptions? options = null)
    {
        return RunMaintenanceAsync(options, async service =>
        {
            var result = await service.RepairAsync();
            await Console.Out.WriteLineAsync(DescribeRepair(result));
            return 0;
        });
    }

    public static async Task<int> ResetDatabaseAsync(
        bool confirmed,
        ProtectionOptions? options = null)
    {
        if (!confirmed)
        {
            await Console.Error.WriteLineAsync(
                "Use --reset-db --yes to confirm database reset.");
            return MissingInputExitCode;
        }

        return await RunMaintenanceAsync(options, async service =>
        {
            await service.ResetAsync();
            await Console.Out.WriteLineAsync("Database reset: OK");
            return 0;
        });
    }

    public static string DescribeRepair(SQLiteRecoveryResult result)
    {
        return result switch
        {
            SQLiteRecoveryResult.Created => "Database repaired: OK (missing database created)",
            SQLiteRecoveryResult.Restored => "Database repaired: OK (restored from the newest valid backup)",
            SQLiteRecoveryResult.Recreated => "Database repaired: OK (no valid backup, empty database recreated)",
            _ => "Database repaired: OK"
        };
    }

    public static async Task<int> ApplyNowAsync(ProtectionOptions? options = null)
    {
        options ??= LoadOptions();
        await using var provider = BuildProvider();

        var blocked = await provider
            .GetRequiredService<BlocklistComposer>()
            .ComposeAsync(options, CancellationToken.None);
        if (blocked.Count == 0)
        {
            await Console.Error.WriteLineAsync(
                "No blocked domains or category lists are configured.");
            return MissingInputExitCode;
        }

        if (options.UpdateHostsFile)
        {
            try
            {
                await ProtectionWorker.UpdateHostsFileAsync(
                    provider.GetRequiredService<HostsBlocker>(),
                    options,
                    blocked);
            }
            catch (UnauthorizedAccessException)
            {
                await Console.Error.WriteLineAsync(
                    "Run this command in an elevated terminal.");
                return AdministratorRequiredExitCode;
            }
        }

        await Console.Out.WriteLineAsync(
            $"Blocked domains: {blocked.Count}");
        return 0;
    }

    public static async Task<int> RemoveNowAsync()
    {
        try
        {
            await HostsBlocker.RemoveAsync();
        }
        catch (UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync(
                "Run this command in an elevated terminal.");
            return AdministratorRequiredExitCode;
        }

        // Only older Windows versions created firewall rules.
        if (OperatingSystem.IsWindows())
        {
            await FirewallBlocker.RemoveAsync();
        }
        return 0;
    }

    private static async Task<int> RunMaintenanceAsync(
        ProtectionOptions? options,
        Func<TrackingMaintenanceService, Task<int>> operation)
    {
        options ??= LoadOptions();
        try
        {
            return await operation(new TrackingMaintenanceService(options.Tracking));
        }
        catch (Exception ex) when (
            ex is IOException or UnauthorizedAccessException or SqliteException)
        {
            await Console.Error.WriteLineAsync(
                $"Database operation failed: {ex.Message} " +
                "If the service or startup task is running, stop it and retry from an elevated terminal.");
            return FailureExitCode;
        }
    }

    private static ProtectionOptions LoadOptions()
    {
        return AppConfiguration.LoadOptions(
            InstallationPaths.ResolveSettingsDirectory(AppContext.BaseDirectory));
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddSimpleConsole());
        services.AddSingleton<HostsBlocker>();
        services.AddSingleton<CategoryListDownloader>();
        services.AddSingleton<BlocklistComposer>();
        return services.BuildServiceProvider();
    }
}
