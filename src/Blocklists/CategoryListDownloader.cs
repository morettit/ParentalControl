using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ParentalControl.Blocklists;

public sealed class CategoryListDownloader(ILogger<CategoryListDownloader> logger)
{
    private static readonly Action<ILogger, string, int, Exception?> DownloadedLog =
        LoggerMessage.Define<string, int>(
            LogLevel.Information,
            new EventId(1, "DownloadedCategory"),
            "Downloaded category {Category}: {Count} domains.");
    private static readonly Action<ILogger, string, Exception?> DownloadWarningLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(2, "DownloadCategoryFailed"),
            "Could not download category {Category}; trying the cached copy.");
    private static readonly Action<ILogger, string, int, Exception?> CachedLog =
        LoggerMessage.Define<string, int>(
            LogLevel.Information,
            new EventId(3, "LoadedCachedCategory"),
            "Loaded cached category {Category}: {Count} domains.");

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(3)
    };

    private static readonly string CacheDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "ParentalControl",
        "lists");

    public async Task<IReadOnlyCollection<string>> DownloadAsync(
        string category,
        string url,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(CacheDirectory);
        var urlHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..12];
        var safeCategory = string.Concat(category.Select(
            character => char.IsLetterOrDigit(character) ? character : '-'));
        var cachePath = Path.Combine(CacheDirectory, safeCategory + "-" + urlHash + ".txt");

        try
        {
            using var response = await Http.GetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var domains = ParseDomains(content);
            if (domains.Count == 0)
            {
                throw new InvalidDataException("The category list did not contain any valid domains.");
            }

            await File.WriteAllLinesAsync(cachePath, domains, cancellationToken);
            DownloadedLog(logger, category, domains.Count, null);
            return domains;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
        {
            DownloadWarningLog(logger, category, ex);

            if (!File.Exists(cachePath))
            {
                throw;
            }

            var cached = await File.ReadAllLinesAsync(cachePath, cancellationToken);
            CachedLog(logger, category, cached.Length, null);
            return cached
                .Where(IsDomain)
                .Select(NormalizeDomain)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    public static IReadOnlyCollection<string> ParseDomains(string content)
    {
        var domains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawLine in content.Split(
                     ['\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith('!'))
            {
                continue;
            }

            string? candidate = null;
            if (line.StartsWith("||", StringComparison.Ordinal) &&
                line.Contains('^', StringComparison.Ordinal))
            {
                candidate = line[2..line.IndexOf('^')];
            }
            else if (line.StartsWith("*.", StringComparison.Ordinal))
            {
                candidate = line[2..];
            }
            else
            {
                var fields = line.Split(
                    (char[]?)null,
                    StringSplitOptions.RemoveEmptyEntries);
                candidate = fields.Length switch
                {
                    1 => fields[0],
                    >= 2 => fields[^1],
                    _ => null
                };

                if (candidate?.Contains('/') == true)
                {
                    candidate = null;
                }
            }

            candidate = candidate?.Trim().TrimStart('.');
            if (candidate is not null && IsDomain(candidate))
            {
                domains.Add(NormalizeDomain(candidate));
            }
        }

        return domains;
    }

    public static bool IsDomain(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var domain = value.Trim().TrimStart('.');
        if (domain.Length > 253 ||
            domain.Contains('*') ||
            domain.Contains('/') ||
            domain.Contains('\\') ||
            domain is "localhost" or "localhost.localdomain" or "0.0.0.0" or "127.0.0.1")
        {
            return false;
        }

        return domain.Contains('.') &&
               domain.Split('.', StringSplitOptions.RemoveEmptyEntries).All(
                   label => label.Length <= 63 &&
                            label.All(character =>
                                char.IsLetterOrDigit(character) ||
                                character is '-' or '_'));
    }

    public static string NormalizeDomain(string value)
    {
        return value.Trim().TrimStart('.').TrimEnd('.').ToLowerInvariant();
    }
}
