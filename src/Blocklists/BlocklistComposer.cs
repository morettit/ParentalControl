using Microsoft.Extensions.Logging;
using ParentalControl.Configuration;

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

    // Builds the domain -> category map from the configured domains and every enabled
    // category. A failing source is skipped, so it cannot prevent the other blocks.
    public async Task<IReadOnlyDictionary<string, string>> ComposeAsync(
        ProtectionOptions options,
        CancellationToken cancellationToken)
    {
        var categoryByDomain = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var domain in NormalizeDomains(options.BlockedDomains))
        {
            categoryByDomain[domain] = ConfiguredCategory;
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
                    foreach (var domain in await downloader.DownloadAsync(
                                 category,
                                 url,
                                 cancellationToken))
                    {
                        categoryByDomain[domain] = category;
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

        return categoryByDomain;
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
