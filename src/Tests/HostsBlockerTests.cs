using Xunit;
using ParentalControl.Windows;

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
}
