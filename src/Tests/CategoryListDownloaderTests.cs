using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Blocklists;

namespace ParentalControl.Tests;

public sealed class CategoryListDownloaderTests
{
    [Theory]
    [InlineData("example.com", true)]
    [InlineData("sub.example.co.uk", true)]
    [InlineData("bad_label.example", true)]
    [InlineData("localhost", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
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

    [Fact]
    public async Task DownloadAsync_SuccessAndCachedFallback()
    {
        using var cache = new TemporaryDirectory();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/list.txt";
        var downloader = new CategoryListDownloader(
            NullLogger<CategoryListDownloader>.Instance,
            cache.Path);

        var serverTask = TestNetwork.ServeHttpOnceAsync(
            listener,
            "||example.com^\n||www.other.example^");
        var domains = await downloader.DownloadAsync("adult", url, CancellationToken.None);
        await serverTask;
        listener.Stop();

        var cached = await downloader.DownloadAsync("adult", url, CancellationToken.None);

        Assert.Contains("example.com", domains);
        Assert.Contains("www.other.example", domains);
        Assert.Equal(domains.Order(), cached.Order());
        Assert.Single(Directory.GetFiles(cache.Path, "adult-*.txt"));
    }

    // The list servers send a compressed list when asked: a quarter of the bytes for GitHub.
    [Fact]
    public async Task DownloadAsync_AsksForCompressedLists()
    {
        using var cache = new TemporaryDirectory();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/list.txt";
        using var compressed = new MemoryStream();
        await using (var gzip = new GZipStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            await gzip.WriteAsync(Encoding.UTF8.GetBytes("0.0.0.0 compressed.example\n"));
        }

        var server = TestNetwork.ServeHttpOnceAsync(listener, compressed.ToArray(), "Content-Encoding: gzip\r\n");
        var domains = await new CategoryListDownloader(NullLogger<CategoryListDownloader>.Instance, cache.Path)
            .DownloadAsync("adult", url, CancellationToken.None);
        var request = await server;
        listener.Stop();

        Assert.Equal(["compressed.example"], domains);
        Assert.Contains("gzip", request.Split("\r\n")
            .Single(line => line.StartsWith("Accept-Encoding:", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task DownloadAsync_InvalidContentWithoutCacheThrows()
    {
        using var cache = new TemporaryDirectory();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serverTask = TestNetwork.ServeHttpOnceAsync(listener, "# no domains");
        var downloader = new CategoryListDownloader(
            NullLogger<CategoryListDownloader>.Instance,
            cache.Path);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            downloader.DownloadAsync(
                "invalid",
                $"http://127.0.0.1:{port}/invalid.txt",
                CancellationToken.None));
        await serverTask;
        listener.Stop();
    }

    [Fact]
    public async Task DownloadAsync_ReturnsTheFreshListWhenTheCacheCannotBeWritten()
    {
        using var cache = new TemporaryDirectory();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/list.txt";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..12];
        var cachePath = cache.Combine($"adult-{hash}.txt");
        await File.WriteAllTextAsync(cachePath, "stale.example");
        var downloader = new CategoryListDownloader(
            NullLogger<CategoryListDownloader>.Instance,
            cache.Path);

        IReadOnlyCollection<string> domains;
        await using (new FileStream(cachePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var server = TestNetwork.ServeHttpOnceAsync(listener, "fresh.example");
            domains = await downloader.DownloadAsync("adult", url, CancellationToken.None);
            await server;
        }
        listener.Stop();

        Assert.Equal(["fresh.example"], domains);
    }

    [Fact]
    public async Task DownloadAsync_CancellationIsNotHiddenByTheCache()
    {
        using var cache = new TemporaryDirectory();
        var downloader = new CategoryListDownloader(
            NullLogger<CategoryListDownloader>.Instance,
            cache.Path);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            downloader.DownloadAsync(
                "adult",
                $"http://127.0.0.1:{TestNetwork.FindClosedTcpPort()}/list.txt",
                cancelled.Token));
    }
}
