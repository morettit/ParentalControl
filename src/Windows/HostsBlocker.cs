using Microsoft.Extensions.Logging;
using ParentalControl.Blocklists;

namespace ParentalControl.Windows;

public sealed class HostsBlocker(ILogger<HostsBlocker> logger)
{
    private const string StartMarker = "# BEGIN PARENTAL-CONTROL";
    private const string EndMarker = "# END PARENTAL-CONTROL";
    private static readonly string HostsPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            @"drivers\etc\hosts");

    public async Task ApplyAsync(IReadOnlyCollection<string> domains)
    {
        var contents = await File.ReadAllTextAsync(HostsPath);
        var start = contents.IndexOf(StartMarker, StringComparison.Ordinal);
        var end = start >= 0 ? contents.IndexOf(EndMarker, start, StringComparison.Ordinal) : -1;

        if (start >= 0 && end >= 0)
        {
            contents = contents.Remove(start, end + EndMarker.Length - start);
        }

        var blockedHosts = BuildHostEntries(domains);
        var lines = blockedHosts.Select(host => $"0.0.0.0 {host}");

        contents = contents.TrimEnd() + Environment.NewLine +
                   StartMarker + Environment.NewLine +
                   string.Join(Environment.NewLine, lines) + Environment.NewLine +
                   EndMarker + Environment.NewLine;

        await File.WriteAllTextAsync(HostsPath, contents);
        await ClearDnsCacheAsync();
        logger.LogInformation("Updated hosts entries for {Count} unique hosts.", blockedHosts.Count);
    }

    public async Task RemoveAsync()
    {
        if (!File.Exists(HostsPath))
        {
            return;
        }

        var contents = await File.ReadAllTextAsync(HostsPath);
        var start = contents.IndexOf(StartMarker, StringComparison.Ordinal);
        var end = start >= 0 ? contents.IndexOf(EndMarker, start, StringComparison.Ordinal) : -1;

        if (start >= 0 && end >= 0)
        {
            contents = contents.Remove(start, end + EndMarker.Length - start).TrimEnd() +
                       Environment.NewLine;
            await File.WriteAllTextAsync(HostsPath, contents);
            await ClearDnsCacheAsync();
        }
    }

    private static Task ClearDnsCacheAsync()
    {
        return ProcessRunner.RunAsync("ipconfig", "/flushdns");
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

    private static string NormalizeDomain(string domain)
    {
        return domain
            .Trim()
            .TrimStart('*', '.')
            .TrimEnd('.')
            .ToLowerInvariant();
    }
}
