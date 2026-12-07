using Xunit;
using ParentalControl.Blocklists;

namespace ParentalControl.Tests;

public sealed class CategoryListDownloaderTests
{
    [Theory]
    [InlineData("example.com", true)]
    [InlineData("sub.example.co.uk", true)]
    [InlineData("localhost", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("*.example.com", false)]
    [InlineData("example.com/path", false)]
    [InlineData("", false)]
    public void IsDomain_ValidatesDomainNames(string value, bool expected)
    {
        Assert.Equal(expected, CategoryListDownloader.IsDomain(value));
    }

    [Fact]
    public void NormalizeDomain_TrimsAndLowercases()
    {
        Assert.Equal(
            "example.com",
            CategoryListDownloader.NormalizeDomain(".Example.COM."));
    }

    [Fact]
    public void ParseDomains_HandlesHostsFormat()
    {
        const string content = """
            # comment
            0.0.0.0 example.com
            127.0.0.1 www.example.org
            """;

        var domains = CategoryListDownloader.ParseDomains(content);

        Assert.Contains("example.com", domains);
        Assert.Contains("www.example.org", domains);
        Assert.DoesNotContain("localhost", domains);
    }

    [Fact]
    public void ParseDomains_HandlesAdblockFormat()
    {
        const string content = """
            [Adblock Plus]
            ! comment
            ||facebook.com^
            ||www.instagram.com^
            """;

        var domains = CategoryListDownloader.ParseDomains(content);

        Assert.Contains("facebook.com", domains);
        Assert.Contains("www.instagram.com", domains);
    }

    [Fact]
    public void ParseDomains_HandlesWildcardFormat()
    {
        const string content = """
            # wildcard list
            *.example.com
            *.gambling.example
            """;

        var domains = CategoryListDownloader.ParseDomains(content);

        Assert.Contains("example.com", domains);
        Assert.Contains("gambling.example", domains);
    }

    [Fact]
    public void ParseDomains_RemovesDuplicateDomains()
    {
        const string content = """
            example.com
            example.com
            0.0.0.0 example.com
            """;

        var domains = CategoryListDownloader.ParseDomains(content);

        Assert.Single(domains);
        Assert.Contains("example.com", domains);
    }
}
