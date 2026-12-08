using Microsoft.Extensions.Logging;
using ParentalControl.Blocklists;

namespace ParentalControl.Windows;

public sealed class HostsBlocker(ILogger<HostsBlocker> logger)
{
    private static readonly Action<ILogger, int, Exception?> HostsUpdatedLog =
        LoggerMessage.Define<int>(
            LogLevel.Information,
            new EventId(1, "HostsUpdated"),
            "Updated hosts entries for {Count} unique hosts.");

    private const string StartMarker = "# BEGIN PARENTAL-CONTROL";
    private const string EndMarker = "# END PARENTAL-CONTROL";
    private static readonly string HostsPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            @"drivers\etc\hosts");

    public async Task ApplyAsync(IReadOnlyCollection<string> domains)
    {
        var contents = await File.ReadAllTextAsync(HostsPath);
        var blockedHosts = BuildHostEntries(domains);
        contents = MergeManagedHostsContent(contents, blockedHosts);

        await File.WriteAllTextAsync(HostsPath, contents);
        await ClearDnsCacheAsync();
        HostsUpdatedLog(logger, blockedHosts.Count, null);
    }

    public static async Task RemoveAsync()
    {
        if (!File.Exists(HostsPath))
        {
            return;
        }

        var contents = await File.ReadAllTextAsync(HostsPath);
        var updated = RemoveManagedHostsContent(contents);
        if (!string.Equals(contents, updated, StringComparison.Ordinal))
        {
            contents = updated;
            await File.WriteAllTextAsync(HostsPath, contents);
            await ClearDnsCacheAsync();
        }
    }

    private static async Task<string> ClearDnsCacheAsync()
    {
        return await ProcessRunner.RunAsync("ipconfig", "/flushdns");
    }

    public static IReadOnlyCollection<string> BuildHostEntries(
        IReadOnlyCollection<string> domains)
    {
        var blockedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var domain in domains)
        {
            var normalized = NormalizeDomain(domain);
            if (normalized.Length == 0 ||
                !CategoryListDownloader.IsDomain(normalized))
            {
                continue;
            }

            blockedHosts.Add(normalized);
            if (!normalized.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            {
                blockedHosts.Add("www." + normalized);
            }
        }

        return blockedHosts
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static string MergeManagedHostsContent(
        string contents,
        IReadOnlyCollection<string> blockedHosts)
    {
        var start = contents.IndexOf(StartMarker, StringComparison.Ordinal);
        var end = start >= 0
            ? contents.IndexOf(EndMarker, start, StringComparison.Ordinal)
            : -1;
        if (start >= 0 && end >= 0)
        {
            contents = contents.Remove(start, end + EndMarker.Length - start);
        }

        var lines = blockedHosts.Select(host => $"0.0.0.0 {host}");
        return contents.TrimEnd() + Environment.NewLine +
               StartMarker + Environment.NewLine +
               string.Join(Environment.NewLine, lines) + Environment.NewLine +
               EndMarker + Environment.NewLine;
    }

    public static string RemoveManagedHostsContent(string contents)
    {
        var start = contents.IndexOf(StartMarker, StringComparison.Ordinal);
        var end = start >= 0
            ? contents.IndexOf(EndMarker, start, StringComparison.Ordinal)
            : -1;
        if (start < 0 || end < 0)
        {
            return contents;
        }

        return contents.Remove(start, end + EndMarker.Length - start).TrimEnd() +
               Environment.NewLine;
    }

    private static string NormalizeDomain(string domain)
    {
        return domain
            .Trim()
            .TrimStart('*', '.')
            .TrimEnd('.')
            .ToLowerInvariant();
    }
}
