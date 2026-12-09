using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Application;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Tracking;
using ParentalControl.Windows;

namespace ParentalControl.Tests;

public sealed class BlocklistComposerTests
{
    [Fact]
    public async Task ComposeAsync_SkipsUnreachableSourcesAndKeepsOtherBlocks()
    {
        using var cache = new TemporaryDirectory();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = TestNetwork.ServeHttpOnceAsync(listener, "0.0.0.0 casino.example\n");
        var composer = CreateComposer(cache);

        var map = await composer.ComposeAsync(new ProtectionOptions
        {
            BlockedDomains = ["Configured.Example."],
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new()
                {
                    Enabled = true,
                    Urls = [$"http://127.0.0.1:{TestNetwork.FindClosedTcpPort()}/list.txt"]
                },
                ["gambling"] = new()
                {
                    Enabled = true,
                    Urls = [$"http://127.0.0.1:{port}/list.txt"]
                }
            }
        }, CancellationToken.None);
        await server;
        listener.Stop();

        Assert.Equal(BlocklistComposer.ConfiguredCategory, map["configured.example"]);
        Assert.Equal("gambling", map["casino.example"]);
        Assert.Equal(2, map.Count);
    }

    [Fact]
    public async Task ComposeAsync_SkipsMalformedSourceUrls()
    {
        using var cache = new TemporaryDirectory();
        var composer = CreateComposer(cache);

        var map = await composer.ComposeAsync(new ProtectionOptions
        {
            BlockedDomains = ["configured.example"],
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new()
                {
                    Enabled = true,
                    Urls = ["htps://typo.example/list.txt", "no-scheme.example/list", "http://"]
                }
            }
        }, CancellationToken.None);

        Assert.Equal(BlocklistComposer.ConfiguredCategory, Assert.Single(map).Value);
    }

    [Fact]
    public async Task ComposeAsync_DoesNotDownloadDisabledCategories()
    {
        using var cache = new TemporaryDirectory();
        var composer = CreateComposer(cache);

        var map = await composer.ComposeAsync(new ProtectionOptions
        {
            BlockedDomains = ["configured.example"],
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new()
                {
                    Enabled = false,
                    Urls = ["https://example.invalid/list"]
                }
            }
        }, CancellationToken.None);

        Assert.Single(map);
        Assert.Empty(Directory.GetFiles(cache.Path));
    }

    [Fact]
    public void NormalizeDomains_TrimsWildcardsDeduplicatesAndDropsInvalidEntries()
    {
        var domains = BlocklistComposer.NormalizeDomains([
            "",
            ".Example.COM.",
            "*",
            "*.example.com",
            "Example.com",
            "  www.other.example  ",
            "https://bad.example/path"
        ]);

        Assert.Equal(["example.com", "www.other.example"], domains);
    }

    [Fact]
    public async Task ProtectionWorker_UpdatesTheDnsMapEvenWhenASourceFails()
    {
        using var cache = new TemporaryDirectory();
        var options = TestOptionsMonitor.Create(new ProtectionOptions
        {
            Tracking = new TrackingOptions { Enabled = false }
        });
        var tracking = new TrackingWorker(NullLogger<TrackingWorker>.Instance, options);
        var worker = new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            options,
            new HostsBlocker(NullLogger<HostsBlocker>.Instance),
            CreateComposer(cache),
            tracking);

        await worker.ApplyAsync(new ProtectionOptions
        {
            BlockedDomains = ["configured.example"],
            UpdateHostsFile = false,
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new()
                {
                    Enabled = true,
                    Urls = [$"http://127.0.0.1:{TestNetwork.FindClosedTcpPort()}/list.txt"]
                }
            }
        }, CancellationToken.None);

        Assert.Equal("configured", tracking.FindCategory("www.configured.example"));
        Assert.Null(tracking.FindCategory("unlisted.example"));
    }

    [Fact]
    public async Task ProtectionWorker_KeepsThePreviousBlocksWhenEveryConfiguredSourceIsUnreachable()
    {
        using var cache = new TemporaryDirectory();
        var options = TestOptionsMonitor.Create(new ProtectionOptions());
        var tracking = new TrackingWorker(NullLogger<TrackingWorker>.Instance, options);
        tracking.UpdateBlockedDomains(new Dictionary<string, string>
        {
            ["previous.example"] = "adult"
        });
        var worker = new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            options,
            new HostsBlocker(NullLogger<HostsBlocker>.Instance),
            CreateComposer(cache),
            tracking);

        await worker.ApplyAsync(new ProtectionOptions
        {
            UpdateHostsFile = false,
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new()
                {
                    Enabled = true,
                    Urls = [$"http://127.0.0.1:{TestNetwork.FindClosedTcpPort()}/list.txt"]
                }
            }
        }, CancellationToken.None);

        Assert.Equal("adult", tracking.FindCategory("previous.example"));
    }

    [Fact]
    public async Task ProtectionWorker_ClearsTheBlocksWhenNothingIsConfiguredAnyMore()
    {
        using var directory = new TemporaryDirectory();
        var hostsPath = directory.Combine("hosts");
        await File.WriteAllTextAsync(hostsPath, HostsBlocker.MergeManagedHostsContent(
            "127.0.0.1 localhost\r\n",
            HostsBlocker.BuildHostEntries(["previous.example"])));
        var flushes = 0;
        var options = TestOptionsMonitor.Create(new ProtectionOptions());
        var tracking = new TrackingWorker(NullLogger<TrackingWorker>.Instance, options);
        tracking.UpdateBlockedDomains(new Dictionary<string, string>
        {
            ["previous.example"] = "adult"
        });
        var worker = new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            options,
            new HostsBlocker(NullLogger<HostsBlocker>.Instance)
            {
                HostsPath = hostsPath,
                FlushDnsCache = () =>
                {
                    flushes++;
                    return Task.CompletedTask;
                }
            },
            CreateComposer(directory),
            tracking);

        await worker.ApplyAsync(new ProtectionOptions(), CancellationToken.None);

        Assert.Null(tracking.FindCategory("previous.example"));
        Assert.DoesNotContain("previous.example", await File.ReadAllTextAsync(hostsPath));
        Assert.Contains("localhost", await File.ReadAllTextAsync(hostsPath));
        Assert.Equal(1, flushes);
    }

    [Fact]
    public async Task ProtectionWorker_AppliesSavedSettingsWithoutRestarting()
    {
        using var cache = new TemporaryDirectory();
        var options = TestOptionsMonitor.Create(new ProtectionOptions
        {
            BlockedDomains = ["first.example"],
            UpdateHostsFile = false,
            Tracking = new TrackingOptions { Enabled = false }
        });
        var tracking = new TrackingWorker(NullLogger<TrackingWorker>.Instance, options);
        var worker = new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            options,
            new HostsBlocker(NullLogger<HostsBlocker>.Instance),
            CreateComposer(cache),
            tracking);

        await worker.StartAsync(CancellationToken.None);
        try
        {
            Assert.True(await WaitUntilAsync(() => tracking.FindCategory("first.example") is not null));

            options.Set(new ProtectionOptions
            {
                BlockedDomains = ["second.example"],
                UpdateHostsFile = false,
                Tracking = new TrackingOptions { Enabled = false }
            });

            Assert.True(await WaitUntilAsync(() => tracking.FindCategory("second.example") is not null));
            Assert.Null(tracking.FindCategory("first.example"));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void ProtectionWorker_OnlyBlockSourceChangesRequireANewDownload()
    {
        var applied = new ProtectionOptions
        {
            BlockedDomains = ["configured.example"],
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new() { Enabled = true, Urls = ["https://example.org/adult.txt"] }
            }
        };

        Assert.True(ProtectionWorker.HaveSameBlockSources(applied, new ProtectionOptions
        {
            BlockedDomains = ["configured.example"],
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new() { Enabled = true, Urls = ["https://example.org/adult.txt"] }
            },
            RefreshIntervalMinutes = 15,
            Tracking = new TrackingOptions { Enabled = false },
            Ui = new UiOptions { Language = "en-US" }
        }));
        Assert.False(ProtectionWorker.HaveSameBlockSources(applied, new ProtectionOptions
        {
            BlockedDomains = ["configured.example"],
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new() { Enabled = false, Urls = ["https://example.org/adult.txt"] }
            }
        }));
        Assert.False(ProtectionWorker.HaveSameBlockSources(applied, new ProtectionOptions
        {
            BlockedDomains = ["other.example"],
            CategoryLists = applied.CategoryLists
        }));
    }

    [Fact]
    public async Task ProtectionWorker_AppliesTheProtectionWhenStartedAndStopsCleanly()
    {
        using var cache = new TemporaryDirectory();
        var options = TestOptionsMonitor.Create(new ProtectionOptions
        {
            BlockedDomains = ["configured.example"],
            UpdateHostsFile = false,
            Tracking = new TrackingOptions { Enabled = false }
        });
        var tracking = new TrackingWorker(NullLogger<TrackingWorker>.Instance, options);
        var worker = new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            options,
            new HostsBlocker(NullLogger<HostsBlocker>.Instance),
            CreateComposer(cache),
            tracking);

        await worker.StartAsync(CancellationToken.None);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (tracking.FindCategory("configured.example") is null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal("configured", tracking.FindCategory("configured.example"));
        Assert.True(worker.ExecuteTask?.IsCompleted);
    }

    private static BlocklistComposer CreateComposer(TemporaryDirectory cache)
    {
        return new BlocklistComposer(
            new CategoryListDownloader(
                NullLogger<CategoryListDownloader>.Instance,
                cache.Path),
            NullLogger<BlocklistComposer>.Instance);
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                return false;
            }
            await Task.Delay(20);
        }
        return true;
    }
}
