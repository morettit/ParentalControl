using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Tracking;
using ParentalControl.Windows;

namespace ParentalControl.Tests;

public sealed class CoverageExpansionTests
{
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
            TrackingWorker.FindCategoryForDomain(map, "deep.other.example."));
        Assert.Null(
            TrackingWorker.FindCategoryForDomain(map, "unlisted.test"));
        Assert.Null(
            TrackingWorker.FindCategoryForDomain(map, "example"));
    }

    [Fact]
    public void TrackingWorker_UpdatesAndClearsTheBlockedDomainMap()
    {
        var worker = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            Options.Create(new ProtectionOptions()));

        worker.UpdateBlockedDomains(new Dictionary<string, string>
        {
            ["example.com"] = "adult"
        });
        Assert.Equal("adult", worker.FindCategory("cdn.Example.com"));

        worker.UpdateBlockedDomains(new Dictionary<string, string>());
        Assert.Null(worker.FindCategory("cdn.example.com"));
        Assert.True(worker.TryEnqueue(new TrackingRecord(
            DateTimeOffset.UtcNow,
            "unlisted.example",
            "none",
            "test",
            false)));
    }

    [Fact]
    public async Task ProcessRunner_TryRunIgnoresFailingCommands()
    {
        var exception = await Record.ExceptionAsync(() =>
            ProcessRunner.TryRunAsync("cmd.exe", "/c exit 7"));

        Assert.Null(exception);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ProcessRunner.RunAsync("cmd.exe", "/c exit 7"));
        Assert.Contains("code 7", failure.Message);
    }

    [Fact]
    public async Task ProcessRunner_ReadsLargeStandardErrorWithoutDeadlocking()
    {
        var output = await ProcessRunner
            .RunAsync(
                "cmd.exe",
                "/c (for /L %i in (1,1,3000) do @echo stderr-line-%i 1>&2) & echo done")
            .WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Contains("done", output);
    }

    [Fact]
    public void CategoryListOptions_DefaultsToDisabledWithEmptyUrls()
    {
        var category = new CategoryListOptions();

        Assert.False(category.Enabled);
        Assert.Empty(category.Urls);
    }
}
