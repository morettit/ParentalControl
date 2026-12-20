using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Tracking;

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
        if (!await TryApplyCachedListsAsync(settings.CurrentValue, stoppingToken))
        {
            return;
        }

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
                UpdateStatus(status => status with { SettingsLoadedAt = DateTimeOffset.UtcNow });
            }

            // A shorter refresh interval is honoured at once.
            var sourcesChanged = applied is not null && !HaveSameBlockSources(applied, config);
            if (applied is null || sourcesChanged || DateTimeOffset.UtcNow - lastApplied >= interval)
            {
                // Saved sites and categories take effect at once with the lists already
                // downloaded: the downloads below can take minutes on a slow source.
                if (sourcesChanged && !await TryApplyCachedListsAsync(config, stoppingToken))
                {
                    break;
                }

                try
                {
                    if (await ApplyAsync(config, stoppingToken) is { } blockedDomains)
                    {
                        UpdateStatus(status => status with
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
                UpdateStatus(status => status with { SettingsAppliedAt = DateTimeOffset.UtcNow });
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

    // At start-up and after a save the DNS filter receives the lists kept by the last downloads,
    // with the sites added by hand, before anything is downloaded again: with exempt accounts
    // the hosts file only holds the categories blocked for everyone, so the other blocks would
    // otherwise wait for the downloads. False when the protection is stopping.
    private async Task<bool> TryApplyCachedListsAsync(ProtectionOptions config, CancellationToken stoppingToken)
    {
        try
        {
            var cached = await composer.ComposeCachedAsync(config, stoppingToken);
            if (cached.Count > 0)
            {
                var previous = tracking.BlockedDomains;
                tracking.UpdateBlockedDomains(cached);
                await FlushChangedBlocksAsync(previous, cached, hostsChanged: false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            // The downloads still apply the protection.
            logger.LogError(ex, "Failed to apply the cached block lists.");
        }
        return true;
    }

    // Returns the number of blocked domains now in effect, or null when the previous blocks
    // were kept because every configured source is unavailable.
    public async Task<int?> ApplyAsync(ProtectionOptions config, CancellationToken cancellationToken)
    {
        var blocked = await composer.ComposeAsync(config, cancellationToken);
        if (blocked.Count == 0 && config.HasBlockSources())
        {
            // Keep the previous hosts entries and DNS map: every configured source is
            // temporarily unreachable and has no cached copy.
            logger.LogWarning("No blocked domains are currently available.");
            return null;
        }

        // The DNS proxy map is updated first: it also covers subdomains and keeps blocking
        // even if the hosts file is temporarily locked (for example by an antivirus).
        var previous = tracking.BlockedDomains;
        tracking.UpdateBlockedDomains(blocked);
        var hostsChanged = false;
        try
        {
            hostsChanged = config.UpdateHostsFile &&
                           await UpdateHostsFileAsync(hostsBlocker, config, blocked);
        }
        finally
        {
            await FlushChangedBlocksAsync(previous, blocked, hostsChanged);
        }
        return blocked.Count;
    }

    // The hosts file applies to every account: with exempt users it keeps only the categories
    // blocked for everyone, and the DNS filter blocks the others per user.
    public static Task<bool> UpdateHostsFileAsync(
        HostsBlocker hostsBlocker,
        ProtectionOptions config,
        BlockedDomainMap blocked)
    {
        var domains = SelectHostsDomains(config, blocked);
        return domains.Count == 0
            ? hostsBlocker.ClearAsync()
            : hostsBlocker.ApplyAsync(domains);
    }

    public static IReadOnlyCollection<string> SelectHostsDomains(
        ProtectionOptions config,
        BlockedDomainMap blocked)
    {
        return config.Users.HasExemptions
            ? blocked.DomainsIn(config.Users.AppliesToEveryone).ToArray()
            : blocked.Domains.ToArray();
    }

    // The system keeps the answers it received in its DNS cache. A changed hosts file already
    // clears it; otherwise it is cleared here, so new blocks apply at once and removed blocks
    // stop at once, as the categories outside the hosts file change only the DNS filter.
    private async Task FlushChangedBlocksAsync(
        BlockedDomainMap previous,
        BlockedDomainMap current,
        bool hostsChanged)
    {
        if (hostsChanged || current.HasSameBlocks(previous))
        {
            return;
        }

        try
        {
            await hostsBlocker.FlushDnsCache();
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            logger.LogWarning(ex, "Could not clear the DNS cache after the blocks changed.");
        }
    }

    // Only the block sources require downloading and applying the lists again: saving the
    // language or the tracking settings alone does not. The users settings change what the
    // hosts file contains.
    public static bool HaveSameBlockSources(ProtectionOptions first, ProtectionOptions second)
    {
        return string.Equals(
            DescribeBlockSources(first),
            DescribeBlockSources(second),
            StringComparison.Ordinal);
    }

    private static string DescribeBlockSources(ProtectionOptions config)
    {
        var exemptions = config.Users.HasExemptions;
        return JsonSerializer.Serialize(new
        {
            config.BlockedDomains,
            config.CategoryLists,
            config.UpdateHostsFile,
            Exemptions = exemptions,
            Everyone = exemptions
                ? config.Users.Everyone
                    .Where(category => !string.IsNullOrWhiteSpace(category))
                    .Select(category => category.Trim().ToLowerInvariant())
                    .Order(StringComparer.Ordinal)
                    .ToArray()
                : []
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

    // The status file is informational: failing to write it never stops the protection. The
    // browser policy monitor reports through the same file, so only the protection's part of
    // the status is changed here.
    private void UpdateStatus(Func<ServiceStatus, ServiceStatus> change)
    {
        if (statusFile is null)
        {
            _status = change(_status);
            return;
        }

        try
        {
            _status = statusFile.Update(change);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status = statusFile.Current;
            logger.LogWarning(ex, "Could not write the service status file.");
        }
    }
}
