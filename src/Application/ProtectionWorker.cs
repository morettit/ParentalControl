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
    BlocklistComposer composer,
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
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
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
        var categoryByDomain = await composer.ComposeAsync(config, cancellationToken);
        if (categoryByDomain.Count == 0)
        {
            // Keep the previous hosts entries and DNS map: an empty result usually means
            // that every source is temporarily unreachable.
            logger.LogWarning("No blocked domains are configured or available.");
            return;
        }

        // The DNS proxy map is updated first: it also covers subdomains and keeps blocking
        // even if the hosts file is temporarily locked (for example by an antivirus).
        tracking.UpdateBlockedDomains(categoryByDomain);
        if (config.UpdateHostsFile)
        {
            await hostsBlocker.ApplyAsync(categoryByDomain.Keys.ToArray());
        }
    }
}
