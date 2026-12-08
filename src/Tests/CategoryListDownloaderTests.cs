using Xunit;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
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

    [Fact]
    public async Task DownloadAsync_SuccessAndCachedFallback()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var url = $"http://127.0.0.1:{port}/list.txt";
        var category = $"test-{Guid.NewGuid():N}";
        var downloader = new CategoryListDownloader(
            NullLogger<CategoryListDownloader>.Instance);

        var serverTask = ServeResponseAsync(
            listener,
            "||example.com^\n||www.other.example^");
        var domains = await downloader.DownloadAsync(
            category,
            url,
            CancellationToken.None);
        await serverTask;

        Assert.Contains("example.com", domains);
        Assert.Contains("www.other.example", domains);

        listener.Stop();
        var cached = await downloader.DownloadAsync(
            category,
            url,
            CancellationToken.None);

        Assert.Contains("example.com", cached);
        Assert.Contains("www.other.example", cached);

        var cacheDirectory = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.CommonApplicationData),
            "ParentalControl",
            "lists");
        if (Directory.Exists(cacheDirectory))
        {
            foreach (var file in Directory.GetFiles(cacheDirectory,
                         category + "-*.txt"))
            {
                File.Delete(file);
            }
        }
    }

    [Fact]
    public async Task DownloadAsync_InvalidContentThrowsAndMissingCacheRethrows()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serverTask = ServeResponseAsync(listener, "# no domains");
        var downloader = new CategoryListDownloader(
            NullLogger<CategoryListDownloader>.Instance);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            downloader.DownloadAsync(
                $"invalid-{Guid.NewGuid():N}",
                $"http://127.0.0.1:{port}/invalid.txt",
                CancellationToken.None));
        await serverTask;
        listener.Stop();
    }

    private static async Task ServeResponseAsync(
        TcpListener listener,
        string content)
    {
        using var client = await listener.AcceptTcpClientAsync();
        await using var stream = client.GetStream();
        var buffer = new byte[4096];
        var requestLength = 0;
        while (requestLength < buffer.Length)
        {
            var read = await stream.ReadAsync(
                buffer.AsMemory(requestLength, buffer.Length - requestLength));
            if (read == 0)
            {
                break;
            }
            requestLength += read;
            if (Encoding.ASCII.GetString(buffer, 0, requestLength)
                .Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                break;
            }
        }
        var bytes = Encoding.UTF8.GetBytes(content);
        var headers = Encoding.ASCII.GetBytes(
            "HTTP/1.1 200 OK\r\n" +
            "Content-Type: text/plain\r\n" +
            $"Content-Length: {bytes.Length}\r\n" +
            "Connection: close\r\n\r\n");
        await stream.WriteAsync(headers);
        await stream.WriteAsync(bytes);
    }
}
