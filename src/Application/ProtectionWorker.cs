using System.Text.Json;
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
    IOptionsMonitor<ProtectionOptions> settings,
    HostsBlocker hostsBlocker,
    BlocklistComposer composer,
    TrackingWorker tracking) : BackgroundService
{
    private readonly SemaphoreSlim _refreshRequested = new(0, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var subscription = settings.OnChange((_, _) => RequestRefresh());
        ProtectionOptions? applied = null;
        var lastApplied = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            var config = settings.CurrentValue;
            var interval = TimeSpan.FromMinutes(Math.Clamp(config.RefreshIntervalMinutes, 5, 1440));

            // A shorter refresh interval is honoured at once.
            if (applied is null ||
                !HaveSameBlockSources(applied, config) ||
                DateTimeOffset.UtcNow - lastApplied >= interval)
            {
                try
                {
                    await ApplyAsync(config, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Failed to apply parental-control protection.");
                }
                applied = config;
                lastApplied = DateTimeOffset.UtcNow;
            }

            var delay = lastApplied + interval - DateTimeOffset.UtcNow;
            try
            {
                // Wakes up at the next refresh or as soon as the settings are saved.
                await _refreshRequested.WaitAsync(
                    delay > TimeSpan.Zero ? delay : TimeSpan.Zero,
                    stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async Task ApplyAsync(ProtectionOptions config, CancellationToken cancellationToken)
    {
        var categoryByDomain = await composer.ComposeAsync(config, cancellationToken);
        if (categoryByDomain.Count == 0 && HasBlockSources(config))
        {
            // Keep the previous hosts entries and DNS map: every configured source is
            // temporarily unreachable and has no cached copy.
            logger.LogWarning("No blocked domains are currently available.");
            return;
        }

        // The DNS proxy map is updated first: it also covers subdomains and keeps blocking
        // even if the hosts file is temporarily locked (for example by an antivirus).
        tracking.UpdateBlockedDomains(categoryByDomain);
        if (!config.UpdateHostsFile)
        {
            return;
        }

        if (categoryByDomain.Count == 0)
        {
            await hostsBlocker.ClearAsync();
        }
        else
        {
            await hostsBlocker.ApplyAsync(categoryByDomain.Keys.ToArray());
        }
    }

    private static bool HasBlockSources(ProtectionOptions config)
    {
        return config.BlockedDomains.Any(domain => !string.IsNullOrWhiteSpace(domain)) ||
               config.CategoryLists.Values.Any(category =>
                   category.Enabled &&
                   category.Urls.Any(url => !string.IsNullOrWhiteSpace(url)));
    }

    // Only the block sources require downloading and applying the lists again: saving the
    // language or the tracking settings alone does not.
    public static bool HaveSameBlockSources(ProtectionOptions first, ProtectionOptions second)
    {
        return string.Equals(
            DescribeBlockSources(first),
            DescribeBlockSources(second),
            StringComparison.Ordinal);
    }

    private static string DescribeBlockSources(ProtectionOptions config)
    {
        return JsonSerializer.Serialize(new
        {
            config.BlockedDomains,
            config.CategoryLists,
            config.UpdateHostsFile
        });
    }

    private void RequestRefresh()
    {
        // At most one pending refresh: several quick saves cause a single re-application.
        if (_refreshRequested.CurrentCount > 0)
        {
            return;
        }

        try
        {
            _refreshRequested.Release();
        }
        catch (SemaphoreFullException)
        {
            // Another save already requested the refresh.
        }
    }
}
