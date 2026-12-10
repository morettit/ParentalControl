using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Tracking;
using ParentalControl.Windows;

namespace ParentalControl.Application;

public sealed class ProtectionWorker(
    ILogger<ProtectionWorker> logger,
    IOptionsMonitor<ProtectionOptions> settings,
    HostsBlocker hostsBlocker,
    BlocklistComposer composer,
    TrackingWorker tracking,
    ServiceStatusFile? statusFile = null) : BackgroundService
{
    private readonly SemaphoreSlim _refreshRequested = new(0, 1);
    private ServiceStatus _status = new();

    public ServiceStatus Status => _status;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var subscription = settings.OnChange((_, _) => RequestRefresh());
        ProtectionOptions? applied = null;
        ProtectionOptions? loaded = null;
        var lastApplied = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            var config = settings.CurrentValue;
            var interval = TimeSpan.FromMinutes(Math.Clamp(config.RefreshIntervalMinutes, 5, 1440));

            // The monitor publishes a new instance for every changed settings file.
            var settingsChanged = !ReferenceEquals(config, loaded);
            if (settingsChanged)
            {
                loaded = config;
                UpdateStatus(_status with { SettingsLoadedAt = DateTimeOffset.UtcNow });
            }

            // A shorter refresh interval is honoured at once.
            if (applied is null ||
                !HaveSameBlockSources(applied, config) ||
                DateTimeOffset.UtcNow - lastApplied >= interval)
            {
                try
                {
                    if (await ApplyAsync(config, stoppingToken) is { } blockedDomains)
                    {
                        UpdateStatus(_status with
                        {
                            ListsUpdatedAt = DateTimeOffset.UtcNow,
                            BlockedDomains = blockedDomains
                        });
                    }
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

            if (settingsChanged)
            {
                UpdateStatus(_status with { SettingsAppliedAt = DateTimeOffset.UtcNow });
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

    // Returns the number of blocked domains now in effect, or null when the previous blocks
    // were kept because every configured source is unavailable.
    public async Task<int?> ApplyAsync(ProtectionOptions config, CancellationToken cancellationToken)
    {
        var categoryByDomain = await composer.ComposeAsync(config, cancellationToken);
        if (categoryByDomain.Count == 0 && config.HasBlockSources())
        {
            // Keep the previous hosts entries and DNS map: every configured source is
            // temporarily unreachable and has no cached copy.
            logger.LogWarning("No blocked domains are currently available.");
            return null;
        }

        // The DNS proxy map is updated first: it also covers subdomains and keeps blocking
        // even if the hosts file is temporarily locked (for example by an antivirus).
        tracking.UpdateBlockedDomains(categoryByDomain);
        if (config.UpdateHostsFile)
        {
            if (categoryByDomain.Count == 0)
            {
                await hostsBlocker.ClearAsync();
            }
            else
            {
                await hostsBlocker.ApplyAsync(categoryByDomain.Keys.ToArray());
            }
        }
        return categoryByDomain.Count;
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

    // The status file is informational: failing to write it never stops the protection.
    private void UpdateStatus(ServiceStatus status)
    {
        _status = status;
        if (statusFile is null)
        {
            return;
        }

        try
        {
            statusFile.Write(status);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not write the service status file.");
        }
    }
}
