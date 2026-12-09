using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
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
    public void FirewallHelpers_BuildNamesArgumentsAndFilterStateNames()
    {
        var address = IPAddress.Parse("192.0.2.10");
        var name = FirewallBlocker.BuildRuleName(address);
        var arguments = FirewallBlocker.BuildRuleArguments(name, address);
        var managed = FirewallBlocker.FilterManagedRuleNames([
            "ParentalControl-InterNetwork-192.0.2.10",
            "other-rule"
        ]);

        Assert.Contains("ParentalControl-", name);
        Assert.Contains("192.0.2.10", name);
        Assert.Contains("remoteip=192.0.2.10", arguments);
        Assert.Contains("action=block", arguments);
        Assert.Single(managed);
    }

    [Fact]
    public void TaskSchedulerHelpers_BuildSafeArgumentStrings()
    {
        var query = TaskSchedulerService.BuildQueryArguments("Test Task");
        var install = TaskSchedulerService.BuildInstallArguments(
            "Test Task",
            "C:\\Program Files\\ParentalControl\\ParentalControl.exe");
        var remove = TaskSchedulerService.BuildRemoveArguments("Test Task");

        Assert.Equal("/Query /TN \"Test Task\"", query);
        Assert.Contains("/Create /TN \"Test Task\"", install);
        Assert.Contains("--run", install);
        Assert.Equal("/Delete /TN \"Test Task\" /F", remove);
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
        var request = BuildDnsRequest(0x1234, "example.com");

        Assert.Equal("example.com",
            TrackingWorker.TryReadDnsName(request));
        Assert.Null(TrackingWorker.TryReadDnsName(request.AsSpan(0, 11)));
        Assert.Null(TrackingWorker.TryReadDnsName([0, 1, 2]));

        var response = TrackingWorker.BuildBlockedDnsResponse(request);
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
        var directory = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N"));
        var options = Options.Create(new ProtectionOptions
        {
            BlockedDomains = [],
            UpdateHostsFile = false,
            UpdateFirewallRules = false,
            CategoryLists = new Dictionary<string, CategoryListOptions>
            {
                ["adult"] = new CategoryListOptions
                {
                    Enabled = false,
                    Urls = []
                }
            },
            Tracking = new TrackingOptions
            {
                Enabled = false,
                DatabasePath = Path.Combine(directory, "tracking.db")
            }
        });
        var tracking = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            options);
        var worker = new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            options,
            new HostsBlocker(NullLogger<HostsBlocker>.Instance),
            new CategoryListDownloader(
                NullLogger<CategoryListDownloader>.Instance),
            tracking);

        await worker.ApplyAsync(
            options.Value,
            CancellationToken.None);
        await worker.ApplyAsync(
            new ProtectionOptions
            {
                BlockedDomains = [".Example.COM.", "www.example.org"],
                UpdateHostsFile = false,
                UpdateFirewallRules = false,
                CategoryLists = new Dictionary<string, CategoryListOptions>
                {
                    ["adult"] = new CategoryListOptions
                    {
                        Enabled = true,
                        Urls = []
                    }
                }
            },
            CancellationToken.None);

        Assert.True(worker is not null);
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

    private static byte[] BuildDnsRequest(ushort transactionId, string domain)
    {
        var labels = domain.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var packet = new byte[12 + domain.Length + 2 + 4];
        packet[0] = (byte)(transactionId >> 8);
        packet[1] = (byte)transactionId;
        packet[2] = 0x01;
        packet[5] = 0x01;

        var offset = 12;
        foreach (var label in labels)
        {
            packet[offset++] = (byte)label.Length;
            System.Text.Encoding.ASCII.GetBytes(
                label,
                packet.AsSpan(offset, label.Length));
            offset += label.Length;
        }

        packet[offset++] = 0;
        packet[offset++] = 0;
        packet[offset++] = 1;
        packet[offset++] = 0;
        packet[offset++] = 1;
        return packet;
    }
}
