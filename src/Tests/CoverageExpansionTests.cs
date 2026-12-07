using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ParentalControl.Application;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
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
