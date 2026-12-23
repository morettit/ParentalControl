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
    public async Task ReadCopiesAsync_UsesOnlyTheCopiesOfPreviousDownloads()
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

        var lists = await CreateComposer(cache).ReadCopiesAsync(new ProtectionOptions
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
        // downloaded adds nothing yet.
        Assert.Equal("adult", Assert.Single(lists.Blocks.GetCategories("cached.example")));
        Assert.Equal(BlocklistComposer.ConfiguredCategory, Assert.Single(lists.Blocks.GetCategories("configured.example")));
        Assert.Equal(2, lists.Blocks.Count);
        Assert.True(lists.HasMissingLists);
    }

    // A category just enabled blocks list by list: its lists download side by side and each one
    // takes effect as soon as it arrives, while the copies of the other lists apply at once and
    // are not downloaded again.
    [Fact]
    public async Task BlocklistSet_AppliesEachMissingListAsSoonAsItArrives()
    {
        using var cache = new TemporaryDirectory();
        var adult = new TcpListener(IPAddress.Loopback, 0);
        var slow = new TcpListener(IPAddress.Loopback, 0);
        var fast = new TcpListener(IPAddress.Loopback, 0);
        adult.Start();
        slow.Start();
        fast.Start();
        try
        {
            var adultUrl = $"http://127.0.0.1:{((IPEndPoint)adult.LocalEndpoint).Port}/adult.txt";
            var copied = TestNetwork.ServeHttpOnceAsync(adult, "0.0.0.0 cached.example\n");
            await new CategoryListDownloader(NullLogger<CategoryListDownloader>.Instance, cache.Path)
                .DownloadAsync("adult", adultUrl, CancellationToken.None);
            await copied;
            var adultAgain = TestNetwork.ServeHttpOnceAsync(adult, "0.0.0.0 fresh.example\n");

            // The first gambling list answers only once the second one has taken effect, or after
            // ten seconds when the lists download one after the other.
            var fastApplied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var slowServer = TestNetwork.ServeHttpOnceAsync(
                slow,
                "0.0.0.0 slow.example\n",
                Task.WhenAny(fastApplied.Task, Task.Delay(TimeSpan.FromSeconds(10))));
            var fastServer = TestNetwork.ServeHttpOnceAsync(fast, "0.0.0.0 fast.example\n");
            var lists = await CreateComposer(cache).ReadCopiesAsync(new ProtectionOptions
            {
                BlockedDomains = ["configured.example"],
                CategoryLists = new Dictionary<string, CategoryListOptions>
                {
                    ["adult"] = new() { Enabled = true, Urls = [adultUrl] },
                    ["gambling"] = new()
                    {
                        Enabled = true,
                        Urls =
                        [
                            $"http://127.0.0.1:{((IPEndPoint)slow.LocalEndpoint).Port}/slow.txt",
                            $"http://127.0.0.1:{((IPEndPoint)fast.LocalEndpoint).Port}/fast.txt"
                        ]
                    }
                }
            }, CancellationToken.None);
            // The copy and the sites added by hand, before anything downloads.
            Assert.Equal(["cached.example", "configured.example"], lists.Blocks.Domains.Order(StringComparer.Ordinal));
            var steps = new List<string[]>();

            await lists.DownloadMissingAsync(blocked =>
            {
                steps.Add([.. blocked.Domains.Order(StringComparer.Ordinal)]);
                if (blocked.GetCategories("fast.example").Count > 0)
                {
                    fastApplied.TrySetResult();
                }
                return Task.CompletedTask;
            }, CancellationToken.None);
            await Task.WhenAll(slowServer, fastServer);

            // The second list took effect while the first one was still downloading.
            Assert.Equal(2, steps.Count);
            Assert.Equal(["cached.example", "configured.example", "fast.example"], steps[0]);
            Assert.Equal(["cached.example", "configured.example", "fast.example", "slow.example"], steps[1]);
            Assert.Equal(["gambling"], lists.Blocks.GetCategories("slow.example"));
            Assert.Equal(["adult"], lists.Blocks.GetCategories("cached.example"));
            Assert.False(adultAgain.IsCompleted);
        }
        finally
        {
            adult.Stop();
            slow.Stop();
            fast.Stop();
        }
    }

    [Fact]
    public async Task BlocklistSet_DownloadsAgainOnlyTheListsThatHadACopy()
    {
        using var cache = new TemporaryDirectory();
        var adult = new TcpListener(IPAddress.Loopback, 0);
        var gambling = new TcpListener(IPAddress.Loopback, 0);
        adult.Start();
        gambling.Start();
        try
        {
            var adultUrl = $"http://127.0.0.1:{((IPEndPoint)adult.LocalEndpoint).Port}/adult.txt";
            var copied = TestNetwork.ServeHttpOnceAsync(adult, "0.0.0.0 cached.example\n");
            await new CategoryListDownloader(NullLogger<CategoryListDownloader>.Instance, cache.Path)
                .DownloadAsync("adult", adultUrl, CancellationToken.None);
            await copied;
            var lists = await CreateComposer(cache).ReadCopiesAsync(new ProtectionOptions
            {
                CategoryLists = new Dictionary<string, CategoryListOptions>
                {
                    ["adult"] = new() { Enabled = true, Urls = [adultUrl] },
                    ["gambling"] = new()
                    {
                        Enabled = true,
                        Urls = [$"http://127.0.0.1:{((IPEndPoint)gambling.LocalEndpoint).Port}/gambling.txt"]
                    }
                }
            }, CancellationToken.None);
            var arrived = TestNetwork.ServeHttpOnceAsync(gambling, "0.0.0.0 casino.example\n");
            await lists.DownloadMissingAsync(_ => Task.CompletedTask, CancellationToken.None);
            await arrived;

            var adultAgain = TestNetwork.ServeHttpOnceAsync(adult, "0.0.0.0 fresh.example\n");
            var gamblingAgain = TestNetwork.ServeHttpOnceAsync(gambling, "0.0.0.0 again.example\n");
            await lists.DownloadCopiesAgainAsync(CancellationToken.None);
            await adultAgain;

            Assert.Equal(["casino.example", "fresh.example"], lists.Blocks.Domains.Order(StringComparer.Ordinal));
            Assert.False(gamblingAgain.IsCompleted);
        }
        finally
        {
            adult.Stop();
            gambling.Stop();
        }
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
            // At start-up the settings are reported as applied before the first refresh of the
            // lists has ended.
            Assert.True(await WaitUntilAsync(() => statusFile.Read() is { } status
                && status.HasApplied(startedAt) && status.ListsUpdatedAt is not null));
            Assert.Equal(1, statusFile.Read()!.BlockedDomains);

            var savedAt = DateTimeOffset.UtcNow;
            options.Set(new ProtectionOptions
            {
                BlockedDomains = ["first.example", "second.example"],
                UpdateHostsFile = false,
                Tracking = new TrackingOptions { Enabled = false }
            });

            Assert.True(await WaitUntilAsync(() => statusFile.Read()?.HasApplied(savedAt) == true));
            Assert.Equal(2, statusFile.Read()!.BlockedDomains);
            // The worker writes the file, then keeps what it wrote: the two agree once the update
            // has ended.
            await WaitUntilAsync(() => Equals(statusFile.Read(), worker.Status));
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

    // A save that enables a category downloads only its lists: the lists already in use are not
    // downloaded again, so the save takes effect without waiting for them.
    [Fact]
    public async Task ProtectionWorker_AppliesASaveWithoutDownloadingTheOtherListsAgain()
    {
        using var cache = new TemporaryDirectory();
        var adult = new TcpListener(IPAddress.Loopback, 0);
        var gambling = new TcpListener(IPAddress.Loopback, 0);
        adult.Start();
        gambling.Start();
        try
        {
            var adultLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new()
                {
                    Enabled = true,
                    Urls = [$"http://127.0.0.1:{((IPEndPoint)adult.LocalEndpoint).Port}/adult.txt"]
                }
            };
            // The adult list answers once: from then on its server accepts connections but never
            // answers.
            var adultServer = TestNetwork.ServeHttpOnceAsync(adult, "0.0.0.0 adult.example\n");
            var options = TestOptionsMonitor.Create(new ProtectionOptions
            {
                UpdateHostsFile = false,
                CategoryLists = adultLists,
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
                Assert.True(await WaitUntilAsync(() => worker.Status.ListsUpdatedAt is not null));
                await adultServer;
                var gamblingServer = TestNetwork.ServeHttpOnceAsync(gambling, "0.0.0.0 casino.example\n");
                var savedAt = DateTimeOffset.UtcNow;
                options.Set(new ProtectionOptions
                {
                    UpdateHostsFile = false,
                    CategoryLists = new Dictionary<string, CategoryListOptions>(adultLists)
                    {
                        ["gambling"] = new()
                        {
                            Enabled = true,
                            Urls = [$"http://127.0.0.1:{((IPEndPoint)gambling.LocalEndpoint).Port}/gambling.txt"]
                        }
                    },
                    Tracking = new TrackingOptions { Enabled = false }
                });

                Assert.True(await WaitUntilAsync(() => worker.Status.HasApplied(savedAt)));
                Assert.Equal("gambling", tracking.FindCategory("casino.example"));
                Assert.Equal("adult", tracking.FindCategory("adult.example"));
                await gamblingServer;
            }
            finally
            {
                await worker.StopAsync(CancellationToken.None);
            }
        }
        finally
        {
            adult.Stop();
            gambling.Stop();
        }
    }

    // The update of the lists can take minutes on a slow source: a save that changes the sites or
    // the categories interrupts it and takes effect at once.
    [Fact]
    public async Task ProtectionWorker_InterruptsTheUpdateOfTheListsToApplyASave()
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

            // From now on the list server accepts connections but never answers: the update of the
            // lists started with the protection does not end.
            var lists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new() { Enabled = true, Urls = [url] }
            };
            var options = TestOptionsMonitor.Create(new ProtectionOptions
            {
                UpdateHostsFile = false,
                CategoryLists = lists,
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
                Assert.True(await WaitUntilAsync(() => tracking.FindCategory("cached.example") is not null));
                var savedAt = DateTimeOffset.UtcNow;
                options.Set(new ProtectionOptions
                {
                    BlockedDomains = ["saved.example"],
                    UpdateHostsFile = false,
                    CategoryLists = lists,
                    Tracking = new TrackingOptions { Enabled = false }
                });

                Assert.True(await WaitUntilAsync(() => worker.Status.HasApplied(savedAt)));
                Assert.Equal("configured", tracking.FindCategory("saved.example"));
                Assert.Equal("adult", tracking.FindCategory("cached.example"));
                Assert.Null(worker.Status.ListsUpdatedAt);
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
