using Microsoft.Extensions.Logging;
using ParentalControl.Configuration;
using ParentalControl.Tracking;

namespace ParentalControl.Blocklists;

public sealed class BlocklistComposer(
    CategoryListDownloader downloader,
    ILogger<BlocklistComposer> logger)
{
    public const string ConfiguredCategory = ProtectionOptions.ManualCategory;

    private static readonly Action<ILogger, string, string, Exception?> SourceFailedLog =
        LoggerMessage.Define<string, string>(
            LogLevel.Warning,
            new EventId(1, "CategorySourceFailed"),
            "Skipping source {Url} of category {Category}: no download and no cached copy.");

    // Builds the blocked domains from the configured domains and every enabled category, with
    // all the categories that list each domain. A failing source is skipped, so it cannot
    // prevent the other blocks.
    public async Task<BlockedDomainMap> ComposeAsync(
        ProtectionOptions options,
        CancellationToken cancellationToken)
    {
        var blocked = new BlockedDomainMap.Builder();
        foreach (var domain in NormalizeDomains(options.BlockedDomains))
        {
            blocked.Add(domain, ConfiguredCategory);
        }

        foreach (var source in EnabledSources(options))
        {
            foreach (var domain in await DownloadAsync(source, cancellationToken))
            {
                blocked.Add(domain, source.Category);
            }
        }

        return blocked.Build();
    }

    // The lists of new settings, at start-up and after a save, from the copies kept by the
    // last downloads, without using the network: their blocks are available at once.
    public async Task<BlocklistSet> ReadCopiesAsync(
        ProtectionOptions options,
        CancellationToken cancellationToken)
    {
        var sources = EnabledSources(options);
        var lists = new string[sources.Count][];
        for (var index = 0; index < sources.Count; index++)
        {
            lists[index] = BlocklistSet.ToArray(
                await ReadAsync(downloader.ReadCachedAsync, sources[index], cancellationToken));
        }
        return new BlocklistSet(this, NormalizeDomains(options.BlockedDomains), sources, lists);
    }

    internal Task<IReadOnlyCollection<string>> DownloadAsync(
        ListSource source,
        CancellationToken cancellationToken)
    {
        return ReadAsync(downloader.DownloadAsync, source, cancellationToken);
    }

    public static string[] NormalizeDomains(IEnumerable<string> domains)
    {
        return domains
            .Where(domain => !string.IsNullOrWhiteSpace(domain))
            .Select(CategoryListDownloader.NormalizeDomain)
            .Select(domain => domain.TrimStart('*', '.'))
            .Where(CategoryListDownloader.IsDomain)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    // The lists of the enabled categories in the order of the settings: a domain listed by
    // several categories reports the first of them.
    private static List<ListSource> EnabledSources(ProtectionOptions options)
    {
        return
        [
            .. options.CategoryLists
                .Where(entry => entry.Value.Enabled)
                .SelectMany(entry => entry.Value.Urls
                    .Where(url => !string.IsNullOrWhiteSpace(url))
                    .Select(url => new ListSource(entry.Key, url)))
                .Distinct()
        ];
    }

    // Whatever the reason (network, malformed URL, unreadable copy), a single source must never
    // stop the configured domains and the other categories.
    private async Task<IReadOnlyCollection<string>> ReadAsync(
        Func<string, string, CancellationToken, Task<IReadOnlyCollection<string>>> read,
        ListSource source,
        CancellationToken cancellationToken)
    {
        try
        {
            return await read(source.Category, source.Url, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            SourceFailedLog(logger, source.Url, source.Category, ex);
            return [];
        }
    }
}

internal readonly record struct ListSource(string Category, string Url);
