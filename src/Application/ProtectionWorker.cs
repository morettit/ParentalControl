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
    private readonly Lock _roundGate = new();
    private CancellationTokenSource? _round;
    private ProtectionOptions? _roundSettings;
    private ServiceStatus _status = new();

    public ServiceStatus Status => _status;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var subscription = settings.OnChange((options, _) => OnSettingsChanged(options));

        ProtectionOptions? applied = null;
        ProtectionOptions? loaded = null;
        var lastRefresh = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            using var round = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            var config = StartRound(round);
            var interval = TimeSpan.FromMinutes(Math.Clamp(config.RefreshIntervalMinutes, 5, 1440));

            // The monitor publishes a new instance for every changed settings file.
            var settingsChanged = !ReferenceEquals(config, loaded);
            if (settingsChanged)
            {
                loaded = config;
                UpdateStatus(status => status with { SettingsLoadedAt = DateTimeOffset.UtcNow });
            }

            var reportApplied = settingsChanged;
            var interrupted = false;
            try
            {
                BlocklistSet? newLists = null;
                if (applied is null || !HaveSameBlockSources(applied, config))
                {
                    newLists = await ApplyNewSourcesAsync(config, round.Token);
                    applied = config;
                }
                if (reportApplied)
                {
                    UpdateStatus(status => status with { SettingsAppliedAt = DateTimeOffset.UtcNow });
                    reportApplied = false;
                }

                // A shorter refresh interval is honoured at once.
                if (DateTimeOffset.UtcNow - lastRefresh >= interval)
                {
                    await RefreshListsAsync(config, newLists, round.Token);
                    lastRefresh = DateTimeOffset.UtcNow;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException) when (round.IsCancellationRequested)
            {
                // A save changed the sites or the categories: the round it requested applies
                // them first, and the lists downloaded so far are already copies.
                logger.LogInformation("Saved settings interrupted the update of the blocks.");
                interrupted = true;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to apply parental-control protection.");
                // Tried again at the next refresh, like a list that cannot be downloaded.
                applied = config;
                lastRefresh = DateTimeOffset.UtcNow;
            }
            finally
            {
                EndRound();
            }

            // Also after a failure, logged above: the interface stops waiting for the save.
            if (reportApplied && !interrupted)
            {
                UpdateStatus(status => status with { SettingsAppliedAt = DateTimeOffset.UtcNow });
            }

            var delay = lastRefresh + interval - DateTimeOffset.UtcNow;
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

    // New settings, at start-up and after a save that changes the sites or the categories: the
    // sites added by hand and the copies kept by the last downloads take effect at once, then
    // each list never downloaded as soon as it arrives, while the others are still downloading.
    // The lists with a copy are not downloaded again here: the refresh does it.
    private async Task<BlocklistSet> ApplyNewSourcesAsync(
        ProtectionOptions config,
        CancellationToken cancellationToken)
    {
        var lists = await composer.ReadCopiesAsync(config, cancellationToken);
        if (lists.HasMissingLists)
        {
            await ApplyStepAsync(lists.Blocks);
            await lists.DownloadMissingAsync(ApplyStepAsync, cancellationToken);
        }

        if (await ApplyBlocksAsync(config, lists.Blocks) is { } blockedDomains)
        {
            UpdateStatus(status => status with { BlockedDomains = blockedDomains });
        }
        return lists;
    }

    // Downloads the lists again: after new settings only those that had a copy, otherwise all.
    private async Task RefreshListsAsync(
        ProtectionOptions config,
        BlocklistSet? newLists,
        CancellationToken cancellationToken)
    {
        int? blockedDomains;
        if (newLists is null)
        {
            blockedDomains = await ApplyAsync(config, cancellationToken);
        }
        else
        {
            await newLists.DownloadCopiesAgainAsync(cancellationToken);
            blockedDomains = await ApplyBlocksAsync(config, newLists.Blocks);
        }

        if (blockedDomains is { } count)
        {
            UpdateStatus(status => status with
            {
                ListsUpdatedAt = DateTimeOffset.UtcNow,
                BlockedDomains = count
            });
        }
    }

    // A step of new settings changes only the DNS filter, which takes effect at once for every
    // account: the hosts file follows with the complete blocks. With exempt accounts the hosts
    // file only holds the categories blocked for everyone, so the other blocks need the filter.
    private async Task ApplyStepAsync(BlockedDomainMap blocked)
    {
        if (blocked.Count > 0)
        {
            var previous = tracking.BlockedDomains;
            tracking.UpdateBlockedDomains(blocked);
            await FlushChangedBlocksAsync(previous, blocked, hostsChanged: false);
        }
    }

    // Downloads every list and applies the blocks. Returns the number of blocked domains now in
    // effect, or null when the previous blocks were kept because every configured source is
    // unavailable.
    public async Task<int?> ApplyAsync(ProtectionOptions config, CancellationToken cancellationToken)
    {
        return await ApplyBlocksAsync(config, await composer.ComposeAsync(config, cancellationToken));
    }

    private async Task<int?> ApplyBlocksAsync(ProtectionOptions config, BlockedDomainMap blocked)
    {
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
        catch (Exception ex)
        {
            // Whatever the reason, the new blocks stay and the next step goes on: the cache
            // only delays them for the names already looked up.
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

    // The settings of a new round, read under the same lock as a save: a save either comes
    // before them or meets the round and, when it changes the sites or the categories,
    // interrupts it, so that new blocks never wait for the downloads of the previous settings.
    private ProtectionOptions StartRound(CancellationTokenSource round)
    {
        lock (_roundGate)
        {
            _round = round;
            _roundSettings = settings.CurrentValue;
            return _roundSettings;
        }
    }

    private void EndRound()
    {
        lock (_roundGate)
        {
            _round = null;
            _roundSettings = null;
        }
    }

    private void OnSettingsChanged(ProtectionOptions options)
    {
        lock (_roundGate)
        {
            if (_round is not null &&
                _roundSettings is not null &&
                !HaveSameBlockSources(_roundSettings, options))
            {
                _round.Cancel();
            }
        }
        RequestRefresh();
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
