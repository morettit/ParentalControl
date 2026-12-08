using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Windows;
using ParentalControl.Management;
using System.Text.Json;

namespace ParentalControl.Application;

public static class ProtectionRunner
{
    private static readonly JsonSerializerOptions StatusJsonOptions = new()
    {
        WriteIndented = true
    };

    public static async Task<int> StatusAsync()
    {
        var options = LoadOptions();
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

    public static async Task<int> IntegrityCheckAsync()
    {
        var options = LoadOptions();
        var service = new TrackingMaintenanceService(options.Tracking);
        var valid = await service.IntegrityCheckAsync();
        await Console.Out.WriteLineAsync(
            valid ? "Database integrity: OK" : "Database integrity: INVALID");
        return valid ? 0 : 1;
    }

    public static async Task<int> BackupDatabaseAsync()
    {
        var options = LoadOptions();
        var service = new TrackingMaintenanceService(options.Tracking);
        var path = await service.BackupAsync();
        await Console.Out.WriteLineAsync(path);
        return 0;
    }

    public static async Task<int> RepairDatabaseAsync()
    {
        var options = LoadOptions();
        var service = new TrackingMaintenanceService(options.Tracking);
        var repaired = await service.RepairAsync();
        await Console.Out.WriteLineAsync(
            repaired ? "Database repaired: OK" : "Database repair: FAILED");
        return repaired ? 0 : 1;
    }

    public static async Task<int> ResetDatabaseAsync(bool confirmed)
    {
        if (!confirmed)
        {
            await Console.Error.WriteLineAsync(
                "Use --reset-db --yes to confirm database reset.");
            return 2;
        }

        var options = LoadOptions();
        var service = new TrackingMaintenanceService(options.Tracking);
        await service.ResetAsync();
        await Console.Out.WriteLineAsync("Database reset: OK");
        return 0;
    }

    public static async Task<int> ApplyNowAsync()
    {
        var config = LoadConfiguration();
        var options = config.GetSection(ProtectionOptions.SectionName).Get<ProtectionOptions>()
                      ?? new ProtectionOptions();
        await using var provider = BuildProvider();

        var domains = NormalizeDomains(options.BlockedDomains);
        var categoryLists = provider.GetRequiredService<CategoryListDownloader>();
        foreach (var (name, source) in options.CategoryLists)
        {
            domains = await AddCategoryAsync(domains, name, source, categoryLists);
        }

        if (domains.Length == 0)
        {
            await Console.Error.WriteLineAsync(
                "No blocked domains or category lists are configured.");
            return 2;
        }

        if (options.UpdateHostsFile)
        {
            await provider.GetRequiredService<HostsBlocker>().ApplyAsync(domains);
        }
        return 0;
    }

    public static async Task<int> RemoveNowAsync()
    {
        await HostsBlocker.RemoveAsync();
        await FirewallBlocker.RemoveAsync();
        return 0;
    }

    private static IConfigurationRoot LoadConfiguration()
    {
        var builder = new ConfigurationBuilder();
        var appSettingsPath = Path.Combine(
            AppContext.BaseDirectory,
            "appsettings.json");

        if (File.Exists(appSettingsPath))
        {
            builder.SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false);
        }
        else
        {
            using var stream = typeof(ProtectionRunner).Assembly
                .GetManifestResourceStream("ParentalControl.appsettings.json");
            if (stream is not null)
            {
                builder.AddJsonStream(stream);
            }
        }

        return builder.Build();
    }

    private static ProtectionOptions LoadOptions()
    {
        return LoadConfiguration()
            .GetSection(ProtectionOptions.SectionName)
            .Get<ProtectionOptions>()
            ?? new ProtectionOptions();
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddSimpleConsole());
        services.AddSingleton<HostsBlocker>();
        services.AddSingleton<FirewallBlocker>();
        services.AddSingleton<CategoryListDownloader>();
        return services.BuildServiceProvider();
    }

    public static string[] NormalizeDomains(IEnumerable<string> domains)
    {
        return domains
            .Where(domain => !string.IsNullOrWhiteSpace(domain))
            .Select(domain => domain.Trim().TrimStart('.', '*').Trim('.').ToLowerInvariant())
            .Where(domain => domain.Length > 0)
            .Distinct()
            .ToArray();
    }

    public static async Task<string[]> AddCategoryAsync(
        string[] domains,
        string name,
        CategoryListOptions source,
        CategoryListDownloader categoryLists)
    {
        if (!source.Enabled || source.Urls.Length == 0)
        {
            return domains;
        }

        var categoryDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var url in source.Urls.Where(url => !string.IsNullOrWhiteSpace(url)))
        {
            foreach (var domain in await categoryLists.DownloadAsync(
                         name,
                         url,
                         CancellationToken.None))
            {
                categoryDomains.Add(domain);
            }
        }
        return domains
            .Concat(categoryDomains)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
