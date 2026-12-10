using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Application;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Tracking;
using ParentalControl.UI.WPF;
using ParentalControl.Windows;
using Microsoft.Extensions.Logging;

namespace ParentalControl.Tests;

public sealed class SafeCoverageExpansionTests
{
    [Fact]
    public void HostsHelpers_MergeReplaceAndRemoveManagedSection()
    {
        const string original = "127.0.0.1 localhost\n";
        var merged = HostsBlocker.MergeManagedHostsContent(
            original,
            ["example.com", "www.example.com"]);

        Assert.Contains("# BEGIN PARENTAL-CONTROL", merged);
        Assert.Contains("0.0.0.0 example.com", merged);
        Assert.Contains("0.0.0.0 www.example.com", merged);
        Assert.Contains("# END PARENTAL-CONTROL", merged);

        var replaced = HostsBlocker.MergeManagedHostsContent(
            merged,
            ["other.example"]);
        Assert.DoesNotContain("0.0.0.0 example.com", replaced);
        Assert.Contains("0.0.0.0 other.example", replaced);

        var removed = HostsBlocker.RemoveManagedHostsContent(replaced);
        Assert.DoesNotContain("# BEGIN PARENTAL-CONTROL", removed);
        Assert.Contains("127.0.0.1 localhost", removed);
        Assert.Equal(original, HostsBlocker.RemoveManagedHostsContent(original));
    }

    [Fact]
    public void FirewallHelpers_KeepOnlyManagedRuleNamesWithoutQuotes()
    {
        var managed = FirewallBlocker.FilterManagedRuleNames([
            "ParentalControl-InterNetwork-192.0.2.10",
            "ParentalControl-x\" dir=in action=allow",
            "other-rule"
        ]);

        Assert.Equal(["ParentalControl-InterNetwork-192.0.2.10"], managed);
    }

    [Fact]
    public void TaskSchedulerHelpers_BuildSafeStartInformation()
    {
        var query = TaskSchedulerService.BuildQueryArguments("Test Task");
        var queryStart = TaskSchedulerService.BuildQueryStartInfo();
        var install = TaskSchedulerService.BuildElevatedCliStartInfo(
            "C:\\Program Files\\ParentalControl\\ParentalControl.exe",
            "--install-task");

        Assert.Equal("/Query /TN \"Test Task\"", query);
        Assert.False(queryStart.UseShellExecute);
        Assert.True(Path.IsPathRooted(queryStart.FileName));
        Assert.Equal("--install-task", install.Arguments);
        Assert.Equal("runas", install.Verb);
        Assert.Equal("C:\\Program Files\\ParentalControl", install.WorkingDirectory);
    }

    [Fact]
    public void WindowsRegistrationHelpers_BuildAllCommandAndScriptStrings()
    {
        var create = WindowsRegistration.BuildServiceCreateArguments(
            "C:\\ProgramData\\ParentalControl\\ParentalControl.exe");
        var description = WindowsRegistration.BuildServiceDescriptionArguments();
        var config = WindowsRegistration.BuildServiceConfigArguments();
        var failure = WindowsRegistration.BuildServiceFailureArguments();
        var task = WindowsRegistration.BuildTaskCreateArguments(
            "C:\\ProgramData\\ParentalControl\\ParentalControl.exe");
        var firewall = WindowsRegistration.BuildDnsFirewallRuleArguments(
            "ParentalControl-DNS-Inbound-UDP",
            "in",
            "UDP",
            "localip=127.0.0.1 localport=53 remoteip=127.0.0.1");
        var acl = WindowsRegistration.BuildAclArguments(
            "C:\\Program Files\\ParentalControl");

        Assert.Contains("binPath=", create);
        Assert.Contains("Parental internet protection", description);
        Assert.Contains("delayed-auto", config);
        Assert.Contains("restart/5000", failure);
        Assert.Contains("/Create /TN", task);
        Assert.Contains("ParentalControl-DNS-Inbound-UDP", firewall);
        Assert.Contains("127.0.0.1", firewall);
        Assert.Contains("S-1-5-18", acl);

        Assert.Contains("127.0.0.1",
            WindowsRegistration.BuildConfigureLoopbackDnsScript());
        Assert.Contains("ResetServerAddresses",
            WindowsRegistration.BuildResetLoopbackDnsScript());
        Assert.Contains("LocalPort 53",
            WindowsRegistration.BuildVerifyDnsProxyScript());
    }

    [Fact]
    public void WindowsRegistration_DnsFirewallRulesFollowTheConfiguredUpstream()
    {
        var rules = WindowsRegistration.BuildDnsFirewallRules(new TrackingOptions
        {
            DnsPort = 53,
            UpstreamDns = "9.9.9.9:5353"
        });
        var withoutUpstream = WindowsRegistration.BuildDnsFirewallRules(new TrackingOptions
        {
            UpstreamDns = "dns.google"
        });

        Assert.Equal(4, rules.Count);
        Assert.Contains(rules, rule =>
            rule.Direction == "in" && rule.Endpoints.Contains("localport=53"));
        Assert.All(rules.Where(rule => rule.Direction == "out"), rule =>
            Assert.Equal("remoteip=9.9.9.9 remoteport=5353", rule.Endpoints));
        Assert.All(withoutUpstream, rule => Assert.Equal("in", rule.Direction));
    }

    [Fact]
    public void CopyApplicationFiles_SeedsTheSettingsOnceAndKeepsThemOnReinstall()
    {
        using var directory = new TemporaryDirectory();
        var source = Directory.CreateDirectory(directory.Combine("source")).FullName;
        var installed = directory.Combine("installed");
        File.WriteAllText(Path.Combine(source, "ParentalControl.exe"), "v1");
        File.WriteAllText(Path.Combine(source, "appsettings.json"), "initial");
        Directory.CreateDirectory(Path.Combine(source, "Localization"));
        File.WriteAllText(Path.Combine(source, "Localization", "it-IT.json"), "{}");

        WindowsRegistration.CopyApplicationFiles(source, installed);

        Assert.Equal("initial", File.ReadAllText(Path.Combine(installed, "appsettings.json")));
        Assert.True(File.Exists(Path.Combine(installed, "Localization", "it-IT.json")));

        // Settings saved from the UI after the installation survive a reinstall or an update.
        File.WriteAllText(Path.Combine(installed, "appsettings.json"), "edited");
        File.WriteAllText(Path.Combine(source, "ParentalControl.exe"), "v2");
        WindowsRegistration.CopyApplicationFiles(source, installed);

        Assert.Equal("v2", File.ReadAllText(Path.Combine(installed, "ParentalControl.exe")));
        Assert.Equal("edited", File.ReadAllText(Path.Combine(installed, "appsettings.json")));
    }

    [Theory]
    [InlineData("status.json", true)]
    [InlineData("status.json.tmp", true)]
    [InlineData("appsettings.json.tmp", true)]
    [InlineData("appsettings.json.backup-20261210-101500-000", true)]
    [InlineData("appsettings.json", false)]
    [InlineData("ParentalControl.exe", false)]
    [InlineData("Localization\\status.json", false)]
    public void CopyApplicationFiles_NeverDeploysFilesProducedAtRuntime(string relativePath, bool expected)
    {
        Assert.Equal(expected, WindowsRegistration.IsRuntimeFile(relativePath));
    }

    [Fact]
    public void CopyApplicationFiles_SkipsTheStatusAndTheSettingsBackupsOfADevelopmentRun()
    {
        using var directory = new TemporaryDirectory();
        var source = Directory.CreateDirectory(directory.Combine("source")).FullName;
        var installed = directory.Combine("installed");
        File.WriteAllText(Path.Combine(source, "ParentalControl.exe"), "v1");
        File.WriteAllText(Path.Combine(source, "status.json"), "{}");
        File.WriteAllText(Path.Combine(source, "appsettings.json.backup-20261210-101500-000"), "{}");

        WindowsRegistration.CopyApplicationFiles(source, installed);

        Assert.Equal("ParentalControl.exe", Path.GetFileName(Assert.Single(Directory.GetFiles(installed))));
    }

    [Fact]
    public void MainWindowNavigation_TestsValidAndInvalidTags()
    {
        Assert.True(MainWindow.TryGetNavigationIndex("0", out var dashboard));
        Assert.Equal(0, dashboard);
        Assert.True(MainWindow.TryGetNavigationIndex("4", out var history));
        Assert.Equal(4, history);

        Assert.False(MainWindow.TryGetNavigationIndex("-1", out var negative));
        Assert.Equal(-1, negative);
        Assert.False(MainWindow.TryGetNavigationIndex("5", out var tooHigh));
        Assert.Equal(-1, tooHigh);
        Assert.False(MainWindow.TryGetNavigationIndex(null, out var missing));
        Assert.Equal(-1, missing);
        Assert.False(MainWindow.TryGetNavigationIndex(1, out var wrongType));
        Assert.Equal(-1, wrongType);
    }

    [Fact]
    public void TrackingDnsHelpers_ParseNamesAndBuildBlockedResponses()
    {
        var request = TestDns.BuildQuery(0x1234, "example.com");

        Assert.Equal("example.com",
            DnsMessage.TryReadDnsName(request));
        Assert.Null(DnsMessage.TryReadDnsName(request.AsSpan(0, 11)));
        Assert.Null(DnsMessage.TryReadDnsName([0, 1, 2]));

        var response = DnsMessage.BuildBlockedDnsResponse(request);
        Assert.NotEmpty(response);
        Assert.Equal(request[0], response[0]);
        Assert.Equal(request[1], response[1]);
        Assert.Equal(0x80, response[2] & 0x80);
        Assert.Equal(1, response[7]);
    }

    [Fact]
    public void ProtectionRunner_BuildsStatusSnapshotWithoutSystemChanges()
    {
        var tempFile = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N") + ".db");
        File.WriteAllText(tempFile, "");
        try
        {
            var options = new ProtectionOptions
            {
                Tracking = new TrackingOptions
                {
                    Enabled = true,
                    DatabasePath = tempFile
                },
                UpdateHostsFile = true,
                RefreshIntervalMinutes = 30
            };
            var snapshot = ProtectionRunner.BuildStatusSnapshot(
                options,
                tempFile);

            Assert.True(snapshot.TrackingEnabled);
            Assert.True(snapshot.DatabaseExists);
            Assert.True(snapshot.UpdateHostsFile);
            Assert.Equal(30, snapshot.RefreshIntervalMinutes);
            Assert.Equal(tempFile, snapshot.DatabasePath);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Theory]
    [InlineData("--help", true)]
    [InlineData("--status", true)]
    [InlineData("--reset-db", true)]
    [InlineData("--unknown", false)]
    [InlineData("", false)]
    public void CliCommandDispatcher_ResolvesSupportedCommands(
        string argument,
        bool expected)
    {
        var args = string.IsNullOrEmpty(argument)
            ? Array.Empty<string>()
            : new[] { argument };

        Assert.Equal(expected,
            CliCommandDispatcher.TryResolve(args, out var command));
        if (expected)
        {
            Assert.Equal(argument.ToLowerInvariant(), command);
        }
    }

    [Fact]
    public void CliCommandDispatcher_DetectsResetConfirmation()
    {
        Assert.True(CliCommandDispatcher.HasResetConfirmation(
            ["--reset-db", "--YES"]));
        Assert.False(CliCommandDispatcher.HasResetConfirmation(
            ["--reset-db"]));
    }

    [Theory]
    [InlineData(null, "dashboard", 0)]
    [InlineData("protezione", "protezione", 1)]
    [InlineData("impostazioni", "impostazioni", 2)]
    [InlineData("database", "database", 3)]
    [InlineData("cronologia", "cronologia", 4)]
    [InlineData("unknown", "dashboard", 0)]
    public void App_CaptureTabHelpers(
        string? tab,
        string expectedName,
        int expectedIndex)
    {
        Assert.Equal(expectedName, App.ResolveCaptureTab(tab));
        Assert.Equal(expectedIndex, App.ResolveCaptureTabIndex(tab));
    }

    [Fact]
    public async Task ProtectionWorker_EmptyAndDisabledCategoriesAreSafe()
    {
        using var cache = new TemporaryDirectory();
        var options = TestOptionsMonitor.Create(new ProtectionOptions
        {
            Tracking = new TrackingOptions { Enabled = false }
        });
        var tracking = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            options);
        var worker = new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            options,
            new HostsBlocker(NullLogger<HostsBlocker>.Instance),
            new BlocklistComposer(
                new CategoryListDownloader(
                    NullLogger<CategoryListDownloader>.Instance,
                    cache.Path),
                NullLogger<BlocklistComposer>.Instance),
            tracking);

        await worker.ApplyAsync(
            new ProtectionOptions
            {
                UpdateHostsFile = false,
                CategoryLists = new Dictionary<string, CategoryListOptions>
                {
                    ["adult"] = new CategoryListOptions { Enabled = false, Urls = [] }
                }
            },
            CancellationToken.None);
        Assert.Null(tracking.FindCategory("example.com"));

        await worker.ApplyAsync(
            new ProtectionOptions
            {
                BlockedDomains = [".Example.COM.", "www.example.org"],
                UpdateHostsFile = false,
                CategoryLists = new Dictionary<string, CategoryListOptions>
                {
                    ["adult"] = new CategoryListOptions { Enabled = true, Urls = [] }
                }
            },
            CancellationToken.None);

        Assert.Equal("configured", tracking.FindCategory("www.example.com"));
        Assert.Equal("configured", tracking.FindCategory("www.example.org"));
    }
}
