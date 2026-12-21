using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Linux;
using ParentalControl.MacOS;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Tests.Emulators;

namespace ParentalControl.Tests;

public sealed class PlatformTests
{
    [Fact]
    public void DefaultHistoryPaths_LieInTheDataFoldersOfThisSystem()
    {
        var layout = InstallationLayout.Current;
        var tracking = new TrackingOptions();

        Assert.Equal(Path.Combine(layout.DataDirectory, "tracking.db"), tracking.DatabasePath);
        Assert.Equal(layout.BackupDirectory, tracking.BackupDirectory);
        Assert.True(Path.IsPathRooted(tracking.DatabasePath));
    }

    [Fact]
    public void WindowsLayout_KeepsTheProgramAndItsSettingsApartFromTheData()
    {
        var layout = InstallationLayout.ForWindows("PF", "PD", "SYS");

        Assert.Equal(Path.Combine("PF", "ParentalControl"), layout.ApplicationDirectory);
        Assert.Equal(layout.ApplicationDirectory, layout.SettingsDirectory);
        Assert.Equal(layout.ApplicationDirectory, layout.StateDirectory);
        Assert.Equal(Path.Combine("PD", "ParentalControl", "data"), layout.DataDirectory);
        Assert.Equal(Path.Combine("PD", "ParentalControl", "backups"), layout.BackupDirectory);
        Assert.Equal(Path.Combine("PD", "ParentalControl", "lists"), layout.CacheDirectory);
        Assert.Equal(Path.Combine("SYS", "drivers", "etc", "hosts"), layout.HostsPath);
    }

    [Fact]
    public void CurrentLayout_IsTheLayoutOfThisSystem()
    {
        var expected = OperatingSystem.IsLinux()
            ? InstallationLayout.Linux
            : OperatingSystem.IsMacOS() ? InstallationLayout.MacOS : null;

        if (expected is null)
        {
            Assert.Equal("ParentalControl.exe", InstallationLayout.Current.CliExecutableName);
        }
        else
        {
            Assert.Same(expected, InstallationLayout.Current);
        }
    }

    [Fact]
    public void InstalledCli_ReadsTheSettingsWhereTheSystemKeepsThem()
    {
        var layout = InstallationLayout.Linux;

        Assert.Equal("/etc/parentalcontrol", InstallationPaths.ResolveSettingsDirectory("/opt/parentalcontrol", layout));
        Assert.Equal("/opt/parentalcontrol", InstallationPaths.ResolveSettingsDirectory("/opt/parentalcontrol", InstallationLayout.MacOS));
        using var directory = new TemporaryDirectory();
        Assert.Equal(directory.Path, InstallationPaths.ResolveSettingsDirectory(directory.Path, layout));
    }

    [Fact]
    public void StatusOfTheInstalledSettings_GoesToTheStateFolder()
    {
        var layout = InstallationLayout.Linux;

        Assert.Equal(
            Path.Combine("/var/lib/parentalcontrol", InstallationPaths.StatusFileName),
            InstallationPaths.ResolveStatusPath("/etc/parentalcontrol/appsettings.json", layout));
        using var directory = new TemporaryDirectory();
        Assert.Equal(
            directory.Combine(InstallationPaths.StatusFileName),
            InstallationPaths.ResolveStatusPath(directory.Combine(InstallationPaths.SettingsFileName), layout));
    }

    [Fact]
    public void Paths_DifferInCaseOnlyOnLinux()
    {
        using var directory = new TemporaryDirectory();
        var otherCase = directory.Combine("Folder");

        Assert.Equal(
            !OperatingSystem.IsLinux(),
            InstallationPaths.IsSamePath(otherCase, otherCase.ToLowerInvariant()));
        Assert.True(InstallationPaths.IsSamePath(otherCase + Path.DirectorySeparatorChar, otherCase));
    }

    [OSFact("linux")]
    public void SystemTools_AreNamedByAbsolutePathOnLinux()
    {
        Assert.Equal("/usr/sbin/nft", SystemTools.Resolve("/usr/sbin/nft"));
        Assert.Throws<ArgumentException>(() => SystemTools.Resolve("nft"));
    }

    [OSFact("macos")]
    public void SystemTools_AreNamedByAbsolutePathOnMacOS()
    {
        Assert.Equal("/usr/sbin/networksetup", SystemTools.Resolve("/usr/sbin/networksetup"));
        Assert.Throws<ArgumentException>(() => SystemTools.Resolve("networksetup"));
    }

    [Fact]
    public async Task WindowsDnsCache_IsClearedByIpconfigAndAFailureIsReported()
    {
        var commands = new RecordingCommands();
        await new WindowsDnsCacheFlusher(commands).FlushAsync();
        Assert.Equal(["ipconfig.exe /flushdns"], commands.Calls);

        commands.Returning("ipconfig.exe /flushdns", new CommandResult(1, "", "denied"));
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new WindowsDnsCacheFlusher(commands).FlushAsync());
        Assert.Contains("denied", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LinuxDnsCache_IsClearedInTheResolversThatAreInstalled()
    {
        var both = new RecordingCommands();
        await new LinuxDnsCacheFlusher(both, _ => true).FlushAsync();
        Assert.Equal(["/usr/bin/resolvectl flush-caches", "/usr/sbin/nscd --invalidate=hosts"], both.Calls);

        // systemd-resolved installed but stopped: its failure stops nothing.
        var resolvedOnly = new RecordingCommands()
            .Returning("/usr/bin/resolvectl flush-caches", new CommandResult(1, "", "not running"));
        await new LinuxDnsCacheFlusher(resolvedOnly, path => path == LinuxDnsCacheFlusher.Resolvectl).FlushAsync();
        Assert.Equal(["/usr/bin/resolvectl flush-caches"], resolvedOnly.Calls);

        var none = new RecordingCommands();
        await new LinuxDnsCacheFlusher(none, _ => false).FlushAsync();
        Assert.Empty(none.Calls);
    }

    [Fact]
    public async Task MacDnsCache_IsClearedInTheDirectoryServiceAndMDNSResponder()
    {
        var commands = new RecordingCommands();
        await new MacDnsCacheFlusher(commands).FlushAsync();

        Assert.Equal(["/usr/bin/dscacheutil -flushcache", "/usr/bin/killall -HUP mDNSResponder"], commands.Calls);
    }

    [Fact]
    public void UnixSids_CarryTheUid()
    {
        Assert.Equal("S-1-22-1-1000", UnixAccounts.SidFor(1000));
        Assert.True(UnixAccounts.TryGetUid("s-1-22-1-501", out var uid));
        Assert.Equal(501u, uid);
        Assert.False(UnixAccounts.TryGetUid("S-1-5-21-1-2-3-1001", out _));
        Assert.False(UnixAccounts.TryGetUid("S-1-22-1-x", out _));
        Assert.False(UnixAccounts.TryGetUid(null, out _));
    }

    [Fact]
    public void Passwd_ListsTheAccountsPeopleSignInWith()
    {
        const string passwd = """
            root:x:0:0:root:/root:/bin/bash
            daemon:x:1:1:daemon:/usr/sbin:/usr/sbin/nologin
            marco:x:1000:1000:Marco Rossi,,,:/home/marco:/bin/bash
            anna:x:1001:1001::/home/anna:/bin/zsh
            backup:x:1002:1002::/home/backup:/bin/false
            nobody:x:65534:65534:nobody:/nonexistent:/usr/sbin/nologin
            broken line
            """;

        Assert.Equal(
            [
                new UserAccountEntry("S-1-22-1-1000", "marco", "Marco Rossi"),
                new UserAccountEntry("S-1-22-1-1001", "anna", "anna")
            ],
            UnixAccounts.ParsePasswd(passwd));
    }

    [Fact]
    public void Dscl_ListsTheAccountsPeopleSignInWith()
    {
        const string dscl = "_amavisd                 83\nroot                     0\nrunner                   501\nnobody                   -2\nanna 502\n";

        Assert.Equal(
            [
                new UserAccountEntry("S-1-22-1-501", "runner", "runner"),
                new UserAccountEntry("S-1-22-1-502", "anna", "anna")
            ],
            UnixAccounts.ParseDsclUsers(dscl));
    }

    [Fact]
    public void SessionsThatCannotBeRead_KeepEveryBlockForEveryone()
    {
        var options = new UserFilterOptions
        {
            Exempt = [new ExemptUserOptions { Sid = UnixAccounts.SidFor(1000), Name = "Mamma" }]
        };

        Assert.True(UserFilterPolicy.Decide(options, new NoUserSessions().GetSessions()).IsComplete);
    }

    [Fact]
    public void PlatformServices_AreTheAdaptersOfThisSystem()
    {
        using var directory = new TemporaryDirectory();
        var services = new ServiceCollection().AddPlatformServices(directory.Path);

        var flusher = Assert.Single(services, service => service.ServiceType == typeof(IDnsCacheFlusher));
        var sessions = Assert.Single(services, service => service.ServiceType == typeof(IUserSessionSource));
        var hosted = services.Where(service => service.ServiceType == typeof(IHostedService)).ToArray();
        if (OperatingSystem.IsWindows())
        {
            Assert.IsType<WindowsDnsCacheFlusher>(flusher.ImplementationInstance);
            Assert.Equal("WindowsUserSessions", sessions.ImplementationType?.Name);
            Assert.Single(services, service => service.ServiceType == typeof(IBrowserPolicyEnforcer));
            Assert.Contains(hosted, service => service.ImplementationType == typeof(BrowserPolicyMonitor));
        }
        else if (OperatingSystem.IsLinux())
        {
            Assert.IsType<LinuxDnsCacheFlusher>(flusher.ImplementationInstance);
            using var provider = services.BuildServiceProvider();
            Assert.Equal("LogindUserSessions", provider.GetRequiredService<IUserSessionSource>().GetType().Name);
            Assert.IsType<NftablesDnsRedirect>(
                Assert.Single(services, service => service.ServiceType == typeof(ISystemDnsRedirect)).ImplementationInstance);
            // A protection started from a terminal leaves the DNS of the computer alone.
            Assert.DoesNotContain(hosted, service => service.ImplementationType == typeof(DnsRedirectWorker));
            Assert.DoesNotContain(services, service => service.ServiceType == typeof(IBrowserPolicyEnforcer));
        }
        else
        {
            Assert.IsType<MacDnsCacheFlusher>(flusher.ImplementationInstance);
            Assert.Equal("MacConsoleSessions", sessions.ImplementationType?.Name);
            Assert.IsType<NetworkSetupDnsRedirect>(
                Assert.Single(services, service => service.ServiceType == typeof(ISystemDnsRedirect)).ImplementationInstance);
            // A protection started from a terminal leaves the DNS of the computer alone.
            Assert.Empty(hosted);
            Assert.DoesNotContain(services, service => service.ServiceType == typeof(IBrowserPolicyEnforcer));
        }
    }

    [Theory]
    [InlineData("--install-service", true)]
    [InlineData("--uninstall-task", true)]
    [InlineData("--status", false)]
    public void InstallationCommands_AreRecognised(string command, bool installs)
    {
        Assert.Equal(installs, CliCommandDispatcher.IsInstallationCommand(command));
    }
}
