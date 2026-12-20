using Xunit;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Platform;

namespace ParentalControl.Tests;

public sealed class HostsBlockerTests
{
    private static readonly string[] NormalizationDomains =
        ["Example.COM", "example.com", "www.example.org", "invalid/path"];
    private static readonly string[] SortingDomains =
        ["z.example", "a.example", "m.example"];
    private static readonly string[] SubdomainDomains =
        ["www.example.com", "example.com"];
    private static readonly string[] InvalidDomains =
        ["", " ", "*."];

    [Fact]
    public void BuildHostEntries_NormalizesAndDeduplicatesDomains()
    {
        var entries = HostsBlocker.BuildHostEntries(NormalizationDomains);

        Assert.Contains("example.com", entries);
        Assert.Contains("www.example.com", entries);
        Assert.Contains("www.example.org", entries);
        Assert.Equal(entries.Count, entries.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void BuildHostEntries_SortsDeterministically()
    {
        var entries = HostsBlocker.BuildHostEntries(SortingDomains);
        var ordered = entries.ToArray();

        Assert.Equal(ordered.Order(StringComparer.OrdinalIgnoreCase), ordered);
    }

    [Fact]
    public void BuildHostEntries_DoesNotAddDuplicateForExplicitSubdomain()
    {
        var entries = HostsBlocker.BuildHostEntries(SubdomainDomains);

        Assert.Single(
            entries,
            entry => entry.Equals(
                "www.example.com",
                StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void BuildHostEntries_IgnoresEmptyAndInvalidDomain()
    {
        var entries = HostsBlocker.BuildHostEntries(InvalidDomains);

        Assert.Empty(entries);
    }

    [Fact]
    public async Task ApplyAndRemove_RewriteTheFileAndFlushDnsOnlyWhenSomethingChanges()
    {
        using var directory = new TemporaryDirectory();
        var hostsPath = directory.Combine("hosts");
        var original = "127.0.0.1 localhost" + Environment.NewLine;
        await File.WriteAllTextAsync(hostsPath, original);
        var flushes = 0;
        Task Flush()
        {
            flushes++;
            return Task.CompletedTask;
        }
        var blocker = new HostsBlocker(NullLogger<HostsBlocker>.Instance)
        {
            HostsPath = hostsPath,
            FlushDnsCache = Flush
        };

        Assert.True(await blocker.ApplyAsync(["example.com"]));
        Assert.False(await blocker.ApplyAsync(["Example.com"]));
        Assert.Contains("0.0.0.0 www.example.com", await File.ReadAllTextAsync(hostsPath));
        Assert.Equal(1, flushes);

        Assert.True(await HostsBlocker.RemoveAsync(hostsPath, Flush));
        Assert.False(await HostsBlocker.RemoveAsync(hostsPath, Flush));
        Assert.False(await HostsBlocker.RemoveAsync(directory.Combine("missing"), Flush));
        Assert.Equal(original, await File.ReadAllTextAsync(hostsPath));
        Assert.Equal(2, flushes);
    }
}
