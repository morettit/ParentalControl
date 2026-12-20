using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Application;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Tracking;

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

        Assert.Equal(BlocklistComposer.ConfiguredCategory, Assert.Single(map.GetCategories("configured.example")));
        Assert.Equal("gambling", Assert.Single(map.GetCategories("casino.example")));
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

        Assert.Equal("configured.example", Assert.Single(map.Domains));
        Assert.Equal(BlocklistComposer.ConfiguredCategory, Assert.Single(map.GetCategories("configured.example")));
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

        Assert.Single(map.Domains);
        Assert.Empty(Directory.GetFiles(cache.Path));
    }

    [Fact]
    public async Task ComposeCachedAsync_UsesOnlyTheCopiesOfPreviousDownloads()
    {
        using var cache = new TemporaryDirectory();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/adult.txt";
        var server = TestNetwork.ServeHttpOnceAsync(listener, "0.0.0.0 cached.example\n");
        await new CategoryListDownloader(NullLogger<CategoryListDownloader>.Instance, cache.Path)
            .DownloadAsync("adult", url, CancellationToken.None);
        await server;
        listener.Stop();

        var map = await CreateComposer(cache).ComposeCachedAsync(new ProtectionOptions
        {
            BlockedDomains = ["configured.example"],
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new() { Enabled = true, Urls = [url] },
                ["gambling"] = new()
                {
                    Enabled = true,
                    Urls = [$"http://127.0.0.1:{TestNetwork.FindClosedTcpPort()}/list.txt"]
                }
            }
        }, CancellationToken.None);

        // The list server is closed: the domains come from the copy, and a source that was never
        // downloaded adds nothing.
        Assert.Equal("adult", Assert.Single(map.GetCategories("cached.example")));
        Assert.Equal(BlocklistComposer.ConfiguredCategory, Assert.Single(map.GetCategories("configured.example")));
        Assert.Equal(2, map.Count);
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
            TestHosts.CreateBlocker(),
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
        tracking.UpdateBlockedDomains(BlockedDomainMap.FromCategories(new Dictionary<string, string>
        {
            ["previous.example"] = "adult"
        }));
        var worker = new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            options,
            TestHosts.CreateBlocker(),
            CreateComposer(cache),
            tracking);

        var result = await worker.ApplyAsync(new ProtectionOptions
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

        Assert.Null(result);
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
        tracking.UpdateBlockedDomains(BlockedDomainMap.FromCategories(new Dictionary<string, string>
        {
            ["previous.example"] = "adult"
        }));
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

        var result = await worker.ApplyAsync(new ProtectionOptions(), CancellationToken.None);

        Assert.Equal(0, result);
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
            TestHosts.CreateBlocker(),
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
    public async Task ProtectionWorker_ReportsWhenSavedSettingsHaveBeenApplied()
    {
        using var directory = new TemporaryDirectory();
        var statusFile = new ServiceStatusFile(directory.Combine("status.json"));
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
            TestHosts.CreateBlocker(),
            CreateComposer(directory),
            tracking,
            statusFile);

        var startedAt = DateTimeOffset.UtcNow;
        await worker.StartAsync(CancellationToken.None);
        try
        {
            Assert.True(await WaitUntilAsync(() => statusFile.Read()?.HasApplied(startedAt) == true));
            var initial = statusFile.Read()!;
            Assert.Equal(1, initial.BlockedDomains);
            Assert.NotNull(initial.ListsUpdatedAt);

            var savedAt = DateTimeOffset.UtcNow;
            options.Set(new ProtectionOptions
            {
                BlockedDomains = ["first.example", "second.example"],
                UpdateHostsFile = false,
                Tracking = new TrackingOptions { Enabled = false }
            });

            Assert.True(await WaitUntilAsync(() => statusFile.Read()?.HasApplied(savedAt) == true));
            Assert.Equal(2, statusFile.Read()!.BlockedDomains);
            Assert.Equal(statusFile.Read(), worker.Status);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task ProtectionWorker_KeepsProtectingWhenTheStatusCannotBeWritten()
    {
        using var directory = new TemporaryDirectory();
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
            TestHosts.CreateBlocker(),
            CreateComposer(directory),
            tracking,
            new ServiceStatusFile(directory.Combine(Path.Combine("missing", "status.json"))));

        await worker.StartAsync(CancellationToken.None);
        try
        {
            Assert.True(await WaitUntilAsync(() => worker.Status.SettingsAppliedAt is not null));
            Assert.Equal("configured", tracking.FindCategory("first.example"));
            Assert.Equal(1, worker.Status.BlockedDomains);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void ProtectionOptions_DetectWhetherAnythingIsConfiguredToBeBlocked()
    {
        Assert.False(new ProtectionOptions().HasBlockSources());
        Assert.False(new ProtectionOptions
        {
            BlockedDomains = [" "],
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new() { Enabled = false, Urls = ["https://example.org/adult.txt"] },
                ["empty"] = new() { Enabled = true, Urls = [" "] }
            }
        }.HasBlockSources());
        Assert.True(new ProtectionOptions { BlockedDomains = ["example.com"] }.HasBlockSources());
        Assert.True(new ProtectionOptions
        {
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new() { Enabled = true, Urls = ["https://example.org/adult.txt"] }
            }
        }.HasBlockSources());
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
            Ui = new UiOptions { Language = "en-GB" }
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
            TestHosts.CreateBlocker(),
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

    [Fact]
    public async Task ProtectionWorker_BlocksWithTheCachedListsWhileDownloadingThemAgain()
    {
        using var cache = new TemporaryDirectory();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/adult.txt";
            var server = TestNetwork.ServeHttpOnceAsync(listener, "0.0.0.0 cached.example\n");
            await new CategoryListDownloader(NullLogger<CategoryListDownloader>.Instance, cache.Path)
                .DownloadAsync("adult", url, CancellationToken.None);
            await server;

            // From now on the list server accepts connections but never answers.
            var options = TestOptionsMonitor.Create(new ProtectionOptions
            {
                UpdateHostsFile = false,
                CategoryLists = new Dictionary<string, CategoryListOptions>
                {
                    ["adult"] = new() { Enabled = true, Urls = [url] }
                },
                Tracking = new TrackingOptions { Enabled = false }
            });
            var tracking = new TrackingWorker(NullLogger<TrackingWorker>.Instance, options);
            var flushes = 0;
            var worker = new ProtectionWorker(
                NullLogger<ProtectionWorker>.Instance,
                options,
                new HostsBlocker(NullLogger<HostsBlocker>.Instance)
                {
                    HostsPath = cache.Combine("hosts"),
                    FlushDnsCache = () =>
                    {
                        Interlocked.Increment(ref flushes);
                        // Even an unexpected failure at start-up must not stop the protection.
                        return Task.FromException(new IOException("The DNS cache could not be cleared."));
                    }
                },
                CreateComposer(cache),
                tracking);

            await worker.StartAsync(CancellationToken.None);
            try
            {
                Assert.True(await WaitUntilAsync(() => tracking.FindCategory("cached.example") is not null));
                // The answers Windows cached before the blocks were in place are cleared.
                Assert.True(await WaitUntilAsync(() => Volatile.Read(ref flushes) == 1));
                Assert.Null(worker.Status.ListsUpdatedAt);
                Assert.False(worker.ExecuteTask!.IsCompleted);
            }
            finally
            {
                await worker.StopAsync(CancellationToken.None);
            }
        }
        finally
        {
            listener.Stop();
        }
    }

    // A site the parents add is blocked at once, also when they enable at the same time a category
    // whose list takes minutes to download.
    [Fact]
    public async Task ProtectionWorker_BlocksASavedSiteWhileANewCategoryDownloads()
    {
        using var cache = new TemporaryDirectory();
        // The list server accepts connections but never answers.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/gambling.txt";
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
                TestHosts.CreateBlocker(),
                CreateComposer(cache),
                tracking);

            await worker.StartAsync(CancellationToken.None);
            try
            {
                Assert.True(await WaitUntilAsync(() => tracking.FindCategory("first.example") is not null));

                options.Set(new ProtectionOptions
                {
                    BlockedDomains = ["first.example", "second.example"],
                    UpdateHostsFile = false,
                    CategoryLists = new Dictionary<string, CategoryListOptions>
                    {
                        ["gambling"] = new() { Enabled = true, Urls = [url] }
                    },
                    Tracking = new TrackingOptions { Enabled = false }
                });

                Assert.True(await WaitUntilAsync(() => tracking.FindCategory("second.example") is not null));
                Assert.Equal("configured", tracking.FindCategory("first.example"));
            }
            finally
            {
                await worker.StopAsync(CancellationToken.None);
            }
        }
        finally
        {
            listener.Stop();
        }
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
