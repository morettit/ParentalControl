using Microsoft.Extensions.Logging;
using ParentalControl.Blocklists;
using ParentalControl.Management;

namespace ParentalControl.Platform;

// The managed block of the hosts file: the same lines of 0.0.0.0 entries on every system.
public sealed class HostsBlocker(ILogger<HostsBlocker> logger, IDnsCacheFlusher? dnsCache = null)
{
    private static readonly Action<ILogger, int, Exception?> HostsUpdatedLog =
        LoggerMessage.Define<int>(
            LogLevel.Information,
            new EventId(1, "HostsUpdated"),
            "Updated hosts entries for {Count} unique hosts.");

    private const string StartMarker = "# BEGIN PARENTAL-CONTROL";
    private const string EndMarker = "# END PARENTAL-CONTROL";
    public static string DefaultHostsPath => InstallationLayout.Current.HostsPath;

    public string HostsPath { get; init; } = DefaultHostsPath;
    public Func<Task> FlushDnsCache { get; init; } = (dnsCache ?? DnsCacheFlushers.ForCurrentOS()).FlushAsync;

    // Returns true when the hosts file changed; an unchanged block list is not rewritten
    // and does not flush the DNS cache at every refresh cycle.
    public async Task<bool> ApplyAsync(IReadOnlyCollection<string> domains)
    {
        var original = await File.ReadAllTextAsync(HostsPath);
        var blockedHosts = BuildHostEntries(domains);
        var contents = MergeManagedHostsContent(original, blockedHosts);
        var changed = !string.Equals(original, contents, StringComparison.Ordinal);

        if (changed)
        {
            await File.WriteAllTextAsync(HostsPath, contents);
            await FlushDnsCache();
        }
        HostsUpdatedLog(logger, blockedHosts.Count, null);
        return changed;
    }

    public static Task<bool> RemoveAsync()
    {
        return RemoveAsync(DefaultHostsPath, DnsCacheFlushers.ForCurrentOS().FlushAsync);
    }

    // Removes the managed block when nothing is configured to be blocked any more.
    public Task<bool> ClearAsync()
    {
        return RemoveAsync(HostsPath, FlushDnsCache);
    }

    public static async Task<bool> RemoveAsync(string hostsPath, Func<Task> flushDnsCache)
    {
        if (!File.Exists(hostsPath))
        {
            return false;
        }

        var contents = await File.ReadAllTextAsync(hostsPath);
        var updated = RemoveManagedHostsContent(contents);
        if (string.Equals(contents, updated, StringComparison.Ordinal))
        {
            return false;
        }

        await File.WriteAllTextAsync(hostsPath, updated);
        await flushDnsCache();
        return true;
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
