using Xunit;
using ParentalControl.Windows;

namespace ParentalControl.Tests;

public sealed class HostsBlockerTests
{
    [Fact]
    public void BuildHostEntries_NormalizesAndDeduplicatesDomains()
    {
        var entries = HostsBlocker.BuildHostEntries(
            new[] { "Example.COM", "example.com", "www.example.org", "invalid/path" });

        Assert.Contains("example.com", entries);
        Assert.Contains("www.example.com", entries);
        Assert.Contains("www.example.org", entries);
        Assert.Equal(entries.Count, entries.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void BuildHostEntries_SortsDeterministically()
    {
        var entries = HostsBlocker.BuildHostEntries(
            new[] { "z.example", "a.example", "m.example" });
        var ordered = entries.ToArray();

        Assert.Equal(ordered.Order(StringComparer.OrdinalIgnoreCase), ordered);
    }

    [Fact]
    public void BuildHostEntries_DoesNotAddDuplicateForExplicitSubdomain()
    {
        var entries = HostsBlocker.BuildHostEntries(
            new[] { "www.example.com", "example.com" });

        Assert.Single(
            entries,
            entry => entry.Equals(
                "www.example.com",
                StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void BuildHostEntries_IgnoresEmptyAndInvalidDomain()
    {
        var entries = HostsBlocker.BuildHostEntries(
            new[] { "", " ", "*." });

        Assert.Empty(entries);
    }
}
