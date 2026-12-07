using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Tracking;
using ParentalControl.Windows;

namespace ParentalControl.Application;

public sealed class ProtectionWorker(
    ILogger<ProtectionWorker> logger,
    IOptions<ProtectionOptions> options,
    HostsBlocker hostsBlocker,
    CategoryListDownloader categoryLists,
    TrackingWorker tracking) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ApplyAsync(options.Value, stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to apply parental-control protection.");
            }

            var minutes = Math.Max(5, options.Value.RefreshIntervalMinutes);
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(minutes), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async Task ApplyAsync(ProtectionOptions config, CancellationToken cancellationToken)
    {
        var domains = config.BlockedDomains
            .Where(domain => !string.IsNullOrWhiteSpace(domain))
            .Select(domain => domain.Trim().TrimStart('.', '*').Trim('.').ToLowerInvariant())
            .Where(domain => domain.Length > 0)
            .Distinct()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var categoryByDomain = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var domain in domains)
        {
            categoryByDomain[domain] = "configured";
        }

        foreach (var (name, source) in config.CategoryLists)
        {
            await AddCategoryAsync(
                domains,
                name,
                source,
                categoryLists,
                cancellationToken,
                categoryByDomain);
        }

        if (domains.Count == 0)
        {
            logger.LogWarning("No blocked domains are configured.");
            return;
        }

        if (config.UpdateHostsFile)
        {
            await hostsBlocker.ApplyAsync(domains);
        }
        tracking.UpdateBlockedDomains(categoryByDomain);
    }

    private static async Task AddCategoryAsync(
        HashSet<string> domains,
        string name,
        CategoryListOptions source,
        CategoryListDownloader categoryLists,
        CancellationToken cancellationToken,
        IDictionary<string, string> categoryByDomain)
    {
        if (!source.Enabled)
        {
            return;
        }

        if (source.Urls.Length == 0)
        {
            return;
        }

        foreach (var url in source.Urls.Where(url => !string.IsNullOrWhiteSpace(url)))
        {
            var categoryDomains = await categoryLists.DownloadAsync(
                name,
                url,
                cancellationToken);
            foreach (var domain in categoryDomains)
            {
                domains.Add(domain);
                categoryByDomain[domain] = name;
            }
        }
    }
}
