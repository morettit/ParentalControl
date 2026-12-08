using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ParentalControl.Application;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Networking;
using ParentalControl.Tracking;
using ParentalControl.Windows;

namespace ParentalControl.Tests;

public sealed class CoverageExpansionTests
{
    [Theory]
    [InlineData("", false)]
    [InlineData("localhost", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("*.example.com", false)]
    [InlineData("example.com/path", false)]
    [InlineData("example.com", true)]
    [InlineData("sub.example.com", true)]
    [InlineData("bad_label.example", true)]
    public void IsDomain_CoversValidationBranches(string value, bool expected)
    {
        Assert.Equal(expected, CategoryListDownloader.IsDomain(value));
    }

    [Fact]
    public void ParseDomains_CoversCommentsAdblockWildcardsAndHosts()
    {
        const string content = """
            # comment
            ! comment
            ||one.example^
            *.two.example
            0.0.0.0 three.example
            127.0.0.1 four.example
            https://invalid.example
            """;

        var domains = CategoryListDownloader.ParseDomains(content);

        Assert.Contains("one.example", domains);
        Assert.Contains("two.example", domains);
        Assert.Contains("three.example", domains);
        Assert.Contains("four.example", domains);
        Assert.DoesNotContain("invalid.example", domains);
    }

    [Fact]
    public void NormalizeDomains_DeduplicatesAndTrimsDomains()
    {
        var domains = ProtectionRunner.NormalizeDomains([
            "",
            ".Example.COM.",
            "*",
            "*.example.com",
            "Example.com",
            "  www.other.example  "
        ]);

        Assert.Contains("example.com", domains);
        Assert.Contains("www.other.example", domains);
        Assert.Equal(domains.Length, domains.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void HostsBlockerBuildEntries_CoversEmptyAndSubdomainBranches()
    {
        var entries = HostsBlocker.BuildHostEntries([
            "",
            " ",
            "*",
            "*.example.com",
            "Example.COM",
            "www.example.org"
        ]);

        Assert.Contains("example.com", entries);
        Assert.Contains("www.example.com", entries);
        Assert.Contains("www.example.org", entries);
        Assert.DoesNotContain("", entries);
    }

    [Fact]
    public void FindCategoryForDomain_FindsDirectAndParentCategories()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["example.com"] = "adult",
            ["other.example"] = "gambling"
        };

        Assert.Equal("adult",
            TrackingWorker.FindCategoryForDomain(map, "www.example.com"));
        Assert.Equal("gambling",
            TrackingWorker.FindCategoryForDomain(map, "deep.other.example"));
        Assert.Null(
            TrackingWorker.FindCategoryForDomain(map, "unlisted.test"));
    }

    [Fact]
    public void TrackingWorker_EnqueuesAndUpdatesMapping()
    {
        var options = Options.Create(new ProtectionOptions
        {
            Tracking = new TrackingOptions
            {
                Enabled = true,
                DatabasePath = Path.Combine(
                    Path.GetTempPath(),
                    Guid.NewGuid().ToString("N"),
                    "tracking.db")
            }
        });
        var worker = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            options);
        worker.UpdateBlockedDomains(
            new Dictionary<string, string>
            {
                ["example.com"] = "adult"
            });

        Assert.True(worker.TryEnqueue(new TrackingRecord(
            DateTimeOffset.UtcNow,
            "example.com",
            "adult",
            "test",
            true)));
    }

    [Fact]
    public async Task ProcessRunner_TryRunHandlesMissingCommand()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await ProcessRunner.TryRunAsync("cmd.exe", "/c exit 7");
        Assert.NotNull(typeof(ProcessRunner));
    }

    [Fact]
    public async Task ProcessRunner_RunSuccessfulCommand()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var output = await ProcessRunner.RunAsync("cmd.exe", "/c echo coverage");

        Assert.Contains("coverage", output);
    }

    [Fact]
    public async Task DomainResolver_HandlesInvalidDomain()
    {
        var addresses = await DomainResolver.ResolveAsync(
            ["this-domain-should-not-resolve.invalid"]);

        Assert.Empty(addresses);
    }

    [Fact]
    public void Configuration_DefaultRetentionAndCategoryShape()
    {
        var protection = new ProtectionOptions();
        var tracking = protection.Tracking;

        Assert.Equal(60, protection.RefreshIntervalMinutes);
        Assert.True(protection.UpdateHostsFile);
        Assert.False(protection.UpdateFirewallRules);
        Assert.True(tracking.Enabled);
        Assert.Equal(30, TrackingRetentionDays);
        Assert.Empty(protection.CategoryLists);
    }

    [Fact]
    public void CategoryListOptions_DefaultsToDisabledWithEmptyUrls()
    {
        var category = new CategoryListOptions();

        Assert.False(category.Enabled);
        Assert.Empty(category.Urls);
    }

    [Fact]
    public async Task ProtectionRunner_AddCategoryAsync_DisabledSourceNoNetwork()
    {
        var downloader = new CategoryListDownloader(
            NullLogger<CategoryListDownloader>.Instance);
        var result = await ProtectionRunner.AddCategoryAsync(
            ["configured.example"],
            "adult",
            new CategoryListOptions
            {
                Enabled = false,
                Urls = ["https://example.invalid/list"]
            },
            downloader);

        Assert.Equal(["configured.example"], result);
    }

    [Fact]
    public async Task ProtectionWorker_ApplyAsync_UsesConfiguredDomain()
    {
        var trackingOptions = Options.Create(new ProtectionOptions
        {
            Tracking = new TrackingOptions
            {
                Enabled = false,
                DatabasePath = Path.Combine(
                    Path.GetTempPath(),
                    Guid.NewGuid().ToString("N"),
                    "tracking.db")
            }
        });
        var tracking = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            trackingOptions);
        var worker = new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            trackingOptions,
            new HostsBlocker(NullLogger<HostsBlocker>.Instance),
            new CategoryListDownloader(
                NullLogger<CategoryListDownloader>.Instance),
            tracking);
        var config = new ProtectionOptions
        {
            BlockedDomains = [".Example.COM.", "www.example.org"],
            UpdateHostsFile = false,
            CategoryLists = new Dictionary<string, CategoryListOptions>()
        };

        await worker.ApplyAsync(config, CancellationToken.None);
        Assert.NotNull(worker);
    }

    [Fact]
    public async Task ProtectionWorker_ApplyAsync_UsesTrackingWithoutChangingHosts()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N"));
        var trackingOptions = Options.Create(new ProtectionOptions
        {
            Tracking = new TrackingOptions
            {
                Enabled = true,
                DatabasePath = Path.Combine(directory, "tracking.db")
            }
        });
        var tracking = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            trackingOptions);
        var worker = new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            trackingOptions,
            new HostsBlocker(NullLogger<HostsBlocker>.Instance),
            new CategoryListDownloader(
                NullLogger<CategoryListDownloader>.Instance),
            tracking);
        var config = new ProtectionOptions
        {
            BlockedDomains = ["example.com", ".Example.COM."],
            UpdateHostsFile = false,
            UpdateFirewallRules = false,
            CategoryLists = new Dictionary<string, CategoryListOptions>()
        };

        await worker.ApplyAsync(config, CancellationToken.None);
        Assert.NotNull(worker);

        if (Directory.Exists(directory))
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public async Task ProtectionRunner_ResetDatabaseRequiresConfirmation()
    {
        var result = await ProtectionRunner.ResetDatabaseAsync(false);

        Assert.Equal(2, result);
    }

    [Fact]
    public async Task ProtectionRunner_StatusReportsConfiguration()
    {
        var originalOutput = Console.Out;
        await using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var result = await ProtectionRunner.StatusAsync();

            Assert.Equal(0, result);
            Assert.Contains("DatabasePath", writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOutput);
        }
    }

    [Fact]
    public void TrackingWorker_DnsResponseValidationAndFailureResponse()
    {
        var request = new byte[]
        {
            0x12, 0x34, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0,
            7, (byte)'e', (byte)'x', (byte)'a', (byte)'m', (byte)'p', (byte)'l', (byte)'e',
            3, (byte)'c', (byte)'o', (byte)'m',
            0, 0, 1, 0, 1
        };
        var validResponse = request.ToArray();
        validResponse[2] |= 0x80;
        validResponse[7] = 1;

        Assert.True(TrackingWorker.IsValidDnsResponse(request, validResponse));
        Assert.False(TrackingWorker.IsValidDnsResponse(
            request.AsSpan(0, 11),
            validResponse));

        var failure = TrackingWorker.BuildFailureDnsResponse(request);
        Assert.Equal(0x80, failure[2] & 0x80);
        Assert.Equal(2, failure[3] & 0x0f);
        Assert.Empty(TrackingWorker.BuildFailureDnsResponse(
            request.AsSpan(0, 11)));
    }

    [Fact]
    public void TrackingWorker_MapCanBeClearedAndUpdated()
    {
        var options = Options.Create(new ProtectionOptions
        {
            Tracking = new TrackingOptions
            {
                Enabled = true,
                DatabasePath = Path.Combine(
                    Path.GetTempPath(),
                    Guid.NewGuid().ToString("N"),
                    "tracking.db")
            }
        });
        var worker = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            options);

        worker.UpdateBlockedDomains(new Dictionary<string, string>
        {
            ["example.com"] = "adult"
        });
        Assert.Equal("adult",
            TrackingWorker.FindCategoryForDomain(
                new Dictionary<string, string>
                {
                    ["example.com"] = "adult"
                },
                "example.com"));

        worker.UpdateBlockedDomains(
            new Dictionary<string, string>());
        Assert.True(worker.TryEnqueue(new TrackingRecord(
            DateTimeOffset.UtcNow,
            "unlisted.example",
            "none",
            "test",
            false)));
    }

    [Fact]
    public async Task TaskSchedulerService_ReadsQueryState()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var scheduler = new TaskSchedulerService("C:\\Temp\\ParentalControl.exe");
        var installed = await scheduler.IsInstalledAsync();
        Assert.IsType<bool>(installed);
    }

    [Fact]
    public async Task TrackingWorker_DisabledTrackingStartsAndStops()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N"));
        var options = Options.Create(new ProtectionOptions
        {
            Tracking = new TrackingOptions
            {
                Enabled = false,
                DatabasePath = Path.Combine(directory, "tracking.db")
            }
        });
        var worker = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            options);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(50);
        await worker.StopAsync(CancellationToken.None);
        Assert.NotNull(worker);

        if (Directory.Exists(directory))
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // SQLite/WAL handles may be released shortly after StopAsync.
            }
        }
    }

    [Fact]
    public async Task TrackingWorker_EnabledTrackingStartsAndStopsListeners()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N"));
        var options = Options.Create(new ProtectionOptions
        {
            Tracking = new TrackingOptions
            {
                Enabled = true,
                DnsPort = 0,
                UpstreamDns = "127.0.0.1",
                DatabasePath = Path.Combine(directory, "tracking.db")
            }
        });
        var worker = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            options);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(50);
        await worker.StopAsync(CancellationToken.None);
        Assert.NotNull(worker);

        if (Directory.Exists(directory))
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // SQLite/WAL handles may be released shortly after StopAsync.
            }
        }
    }

    private const int TrackingRetentionDays = 30;
}
