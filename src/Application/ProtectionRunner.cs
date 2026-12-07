using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Windows;

namespace ParentalControl.Application;

public static class ProtectionRunner
{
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
            Console.Error.WriteLine("No blocked domains or category lists are configured.");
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
        await using var provider = BuildProvider();
        await provider.GetRequiredService<HostsBlocker>().RemoveAsync();
        await provider.GetRequiredService<FirewallBlocker>().RemoveAsync();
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
