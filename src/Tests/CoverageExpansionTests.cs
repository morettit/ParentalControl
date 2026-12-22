using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Tracking;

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
    public void BlockedDomainView_FindsDirectAndParentCategories()
    {
        var view = BlockedDomainMap.FromCategories(new Dictionary<string, string>
        {
            ["example.com"] = "adult",
            ["other.example"] = "gambling"
        }).CreateView(_ => true);

        Assert.Equal("adult", view.FindCategory("www.example.com"));
        Assert.Equal("gambling", view.FindCategory("deep.other.example."));
        Assert.Null(view.FindCategory("unlisted.test"));
        Assert.Null(view.FindCategory("example"));
    }

    [Fact]
    public void TrackingWorker_UpdatesAndClearsTheBlockedDomainMap()
    {
        var worker = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            TestOptionsMonitor.Create(new ProtectionOptions()));

        worker.UpdateBlockedDomains(BlockedDomainMap.FromCategories(new Dictionary<string, string>
        {
            ["example.com"] = "adult"
        }));
        Assert.Equal("adult", worker.FindCategory("cdn.Example.com"));

        worker.UpdateBlockedDomains(BlockedDomainMap.Empty);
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
        var (shell, exitSeven) = OperatingSystem.IsWindows()
            ? ("cmd.exe", "/c exit 7")
            : ("/bin/sh", "-c \"exit 7\"");

        var exception = await Record.ExceptionAsync(() =>
            ProcessRunner.TryRunAsync(shell, exitSeven));

        Assert.Null(exception);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ProcessRunner.RunAsync(shell, exitSeven));
        Assert.Contains("code 7", failure.Message);
        // The same command with its arguments given one by one, as the tools of Linux and macOS get them.
        var listed = await ProcessRunner.ExecuteAsync(
            shell,
            OperatingSystem.IsWindows() ? ["/c", "exit 7"] : ["-c", "exit 7"]);
        Assert.Equal(7, listed.ExitCode);
    }

    [Fact]
    public async Task ProcessRunner_ReadsLargeStandardErrorWithoutDeadlocking()
    {
        var output = await (OperatingSystem.IsWindows()
                ? ProcessRunner.RunAsync(
                    "cmd.exe",
                    "/c (for /L %i in (1,1,3000) do @echo stderr-line-%i 1>&2) & echo done")
                : ProcessRunner.RunAsync(
                    "/bin/sh",
                    ["-c", "i=1; while [ $i -le 3000 ]; do echo stderr-line-$i 1>&2; i=$((i + 1)); done; echo done"]))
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
