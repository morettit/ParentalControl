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
    public Task<BlockedDomainMap> ComposeAsync(
        ProtectionOptions options,
        CancellationToken cancellationToken)
    {
        return ComposeAsync(options, downloader.DownloadAsync, cancellationToken);
    }

    // The same blocks from the copies kept by the last downloads, without using the network:
    // available at once when the protection starts.
    public Task<BlockedDomainMap> ComposeCachedAsync(
        ProtectionOptions options,
        CancellationToken cancellationToken)
    {
        return ComposeAsync(options, downloader.ReadCachedAsync, cancellationToken);
    }

    private async Task<BlockedDomainMap> ComposeAsync(
        ProtectionOptions options,
        Func<string, string, CancellationToken, Task<IReadOnlyCollection<string>>> readSource,
        CancellationToken cancellationToken)
    {
        var blocked = new BlockedDomainMap.Builder();
        foreach (var domain in NormalizeDomains(options.BlockedDomains))
        {
            blocked.Add(domain, ConfiguredCategory);
        }

        foreach (var (category, source) in options.CategoryLists)
        {
            if (!source.Enabled)
            {
                continue;
            }

            foreach (var url in source.Urls.Where(url => !string.IsNullOrWhiteSpace(url)))
            {
                try
                {
                    foreach (var domain in await readSource(category, url, cancellationToken))
                    {
                        blocked.Add(domain, category);
                    }
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    // Whatever the reason (network, malformed URL, unreadable cache), a single
                    // source must never stop the configured domains and the other categories.
                    SourceFailedLog(logger, url, category, ex);
                }
            }
        }

        return blocked.Build();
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
}
