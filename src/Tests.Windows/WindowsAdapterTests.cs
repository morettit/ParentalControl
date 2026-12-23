using System.Diagnostics;
using System.Globalization;
using System.Security.AccessControl;
using System.Security.Principal;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Windows;

namespace ParentalControl.Tests;

// The Windows adapters: the commands given to sc.exe, schtasks.exe and netsh, the security of
// the folders and the sessions of the signed-in users.
public sealed class WindowsAdapterTests
{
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
    public async Task TaskScheduler_InstallAndRemoveRunTheCliElevated()
    {
        using var directory = new TemporaryDirectory();
        var cli = directory.Combine(TaskSchedulerService.CliExecutableName);
        await File.WriteAllTextAsync(cli, "");
        var started = new List<ProcessStartInfo>();
        var scheduler = new TaskSchedulerService(cli, (startInfo, _) =>
        {
            started.Add(startInfo);
            // Neither the service nor the task is found: only the CLI succeeds.
            return Task.FromResult(startInfo.FileName == cli ? 0 : 1);
        });

        await scheduler.InstallAsync();
        await scheduler.RemoveAsync();

        var cliRuns = started.Where(info => info.FileName == cli).ToArray();
        Assert.Equal(["--install-task", "--uninstall-task"], cliRuns.Select(info => info.Arguments).ToArray());
        Assert.All(cliRuns, info =>
        {
            Assert.Equal("runas", info.Verb);
            Assert.True(info.UseShellExecute);
        });
    }

    // Windows returns 1223 when the elevation is declined, and only the exit code of an elevated
    // command: a failure has no output to show.
    [Fact]
    public async Task TaskScheduler_TellsADeclinedElevationFromAFailedCli()
    {
        using var directory = new TemporaryDirectory();
        var cli = directory.Combine(TaskSchedulerService.CliExecutableName);
        await File.WriteAllTextAsync(cli, "");
        var exitCode = 1223;
        var scheduler = new TaskSchedulerService(cli, (startInfo, _) =>
            Task.FromResult(startInfo.FileName == cli ? exitCode : 1));

        await Assert.ThrowsAsync<AuthenticationCancelledException>(() => scheduler.InstallAsync());
        exitCode = 1;
        var failure = await Assert.ThrowsAsync<CliCommandException>(() => scheduler.RemoveAsync());
        Assert.Equal(("--uninstall-task", 1, ""), (failure.Command, failure.ExitCode, failure.Output));
    }

    [Theory]
    [InlineData(0, 1, ProtectionInstallation.Service, "--uninstall-service")]
    [InlineData(0, 0, ProtectionInstallation.Service, "--uninstall-service")]
    [InlineData(1060, 0, ProtectionInstallation.Task, "--uninstall-task")]
    [InlineData(1060, 1, ProtectionInstallation.None, "--uninstall-task")]
    public async Task TaskScheduler_DetectsTheServiceOrTheStartupTask(
        int serviceQueryExitCode,
        int taskQueryExitCode,
        ProtectionInstallation expected,
        string expectedRemoval)
    {
        using var directory = new TemporaryDirectory();
        var cli = directory.Combine(TaskSchedulerService.CliExecutableName);
        await File.WriteAllTextAsync(cli, "");
        var removal = "";
        var scheduler = new TaskSchedulerService(cli, (startInfo, _) =>
        {
            if (startInfo.FileName == cli)
            {
                removal = startInfo.Arguments;
                return Task.FromResult(0);
            }
            return Task.FromResult(startInfo.FileName.EndsWith("sc.exe", StringComparison.OrdinalIgnoreCase)
                ? serviceQueryExitCode
                : taskQueryExitCode);
        });

        Assert.Equal(expected, await scheduler.GetInstallationAsync());
        await scheduler.RemoveAsync();
        Assert.Equal(expectedRemoval, removal);
    }

    [Fact]
    public async Task TaskScheduler_MissingCliFailsWithoutStartingAnyProcess()
    {
        using var directory = new TemporaryDirectory();
        var started = false;
        var scheduler = new TaskSchedulerService(
            directory.Combine(TaskSchedulerService.CliExecutableName),
            (_, _) =>
            {
                started = true;
                return Task.FromResult(0);
            });

        await Assert.ThrowsAsync<FileNotFoundException>(() => scheduler.InstallAsync());
        await Assert.ThrowsAsync<FileNotFoundException>(() => scheduler.RemoveAsync());
        Assert.False(started);
    }

    [Fact]
    public async Task TaskScheduler_QueriesTheServiceAndTheTaskFromTheSystemDirectory()
    {
        var queries = new List<ProcessStartInfo>();
        var scheduler = new TaskSchedulerService(
            "ParentalControl.exe",
            (startInfo, _) =>
            {
                queries.Add(startInfo);
                return Task.FromResult(1);
            });

        Assert.Equal(ProtectionInstallation.None, await scheduler.GetInstallationAsync());
        Assert.Collection(
            queries,
            service =>
            {
                Assert.Equal(Path.Combine(Environment.SystemDirectory, "sc.exe"), service.FileName);
                Assert.Equal("query \"ParentalControl\"", service.Arguments);
            },
            task =>
            {
                Assert.Equal(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), task.FileName);
                Assert.Equal("/Query /TN \"ParentalControl Startup\"", task.Arguments);
            });
        Assert.All(queries, query => Assert.False(query.UseShellExecute));
    }

    [Fact]
    public async Task TaskScheduler_DefaultRunnerQueriesWithoutThrowing()
    {
        var scheduler = new TaskSchedulerService("ParentalControl.exe");

        var exception = await Record.ExceptionAsync(() => scheduler.GetInstallationAsync());

        Assert.Null(exception);
    }

    [Theory]
    [InlineData("netsh.exe", "netsh.exe")]
    [InlineData("ipconfig", "ipconfig.exe")]
    [InlineData("powershell.exe", "WindowsPowerShell\\v1.0\\powershell.exe")]
    public void SystemTools_ResolvesBareNamesToTheSystemDirectory(
        string fileName,
        string expectedRelativePath)
    {
        Assert.Equal(
            Path.Combine(Environment.SystemDirectory, expectedRelativePath),
            SystemTools.Resolve(fileName));
    }

    [Fact]
    public void InstallationPaths_ReportReadOnlyWhenTheDirectoryRejectsNewFiles()
    {
        using var directory = new TemporaryDirectory();
        var info = new DirectoryInfo(directory.Path);
        var security = info.GetAccessControl();
        var deny = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles,
            AccessControlType.Deny);
        security.AddAccessRule(deny);
        info.SetAccessControl(security);
        try
        {
            // Same situation as the installed settings for a user without administrator rights.
            Assert.False(InstallationPaths.CanModifySettings(directory.Combine("appsettings.json")));
        }
        finally
        {
            security.RemoveAccessRule(deny);
            info.SetAccessControl(security);
        }
    }

    [Fact]
    public void WindowsSessions_ListTheSessionOfThisProcess()
    {
        var sessionId = Process.GetCurrentProcess().SessionId;

        Assert.Contains(WindowsUserSessions.EnumerateSessions(), session => session.SessionId == sessionId);
        var current = new WindowsUserSessions()
            .GetSessions()
            .SingleOrDefault(session => session.SessionId == sessionId.ToString(CultureInfo.InvariantCulture));
        // Under a service account (session 0) the session has no user and is not listed.
        if (current is not null &&
            string.Equals(current.UserName, Environment.UserName, StringComparison.OrdinalIgnoreCase))
        {
            Assert.Equal(WindowsIdentity.GetCurrent().User?.Value, current.UserSid);
        }
    }
}
