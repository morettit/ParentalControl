using System.Net;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Linux;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Tests.Emulators;

namespace ParentalControl.Tests;

// The adapters of Linux (phase 2): the table of nftables, the systemd unit, the sessions of
// logind and the installation, against the emulators of the tools the labs recorded. Nothing here
// changes the computer that runs the tests.
public sealed class LinuxAdapterTests
{
    private const string Program = "/opt/parentalcontrol/ParentalControl";

    [Fact]
    public async Task Nftables_LoadsTheTableOfTheLabsAndTakesItAway()
    {
        using var state = new TemporaryDirectory();
        var nft = new EmulatedNft(File.ReadAllText);
        var tools = new EmulatedTools(nft);
        var redirect = new NftablesDnsRedirect(tools, state.Combine("state"));

        await redirect.ApplyAsync(new TrackingOptions { DnsPort = PlatformDefaults.LinuxDnsPort });
        Assert.True(await redirect.IsAppliedAsync());
        Assert.Equal(
            EmulatedNft.ListedTable(PlatformDefaults.LinuxDnsPort) + "\n",
            (await tools.RunAsync(NftablesDnsRedirect.Nft, ["list", "table", "inet", "parentalcontrol"])).StandardOutput);

        // A new port replaces the table at once.
        await redirect.ApplyAsync(new TrackingOptions { DnsPort = 53 });
        Assert.Equal(
            EmulatedNft.ListedTable(53) + "\n",
            (await tools.RunAsync(NftablesDnsRedirect.Nft, ["list", "table", "inet", "parentalcontrol"])).StandardOutput);

        await redirect.RemoveAsync();
        Assert.False(nft.HasTable);
        Assert.False(File.Exists(redirect.RulesPath));
        // Removing again finds nothing to remove.
        await redirect.RemoveAsync();
        Assert.False(await redirect.IsAppliedAsync());
    }

    [Fact]
    public async Task Nftables_ReportsWhatNftRefused()
    {
        using var state = new TemporaryDirectory();
        var commands = new RecordingCommands().Returning(
            $"{NftablesDnsRedirect.Nft} -f {Path.Combine(state.Path, NftablesDnsRedirect.RulesFileName)}",
            new CommandResult(1, "", "Error: Could not process rule: No such file or directory\n"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new NftablesDnsRedirect(commands, state.Path).ApplyAsync(new TrackingOptions()));

        Assert.Contains("Could not process rule", error.Message, StringComparison.Ordinal);
    }

    // systemd 255 and 259 word their messages differently; the registrar reads only exit codes.
    [Theory]
    [InlineData(255)]
    [InlineData(259)]
    public async Task Systemd_RegistersStartsStopsAndRemovesTheUnit(int version)
    {
        using var directories = new TemporaryDirectory();
        var (systemctl, tools, registrar) = CreateSystemd(version, directories);

        Assert.Equal(ProtectionInstallation.None, await registrar.GetInstallationAsync());
        await registrar.RegisterAsync(Program);
        Assert.Equal(SystemdServiceRegistrar.BuildUnit(Program), File.ReadAllText(registrar.LocalUnit));
        Assert.Equal(ProtectionInstallation.None, await registrar.GetInstallationAsync());
        await registrar.StartAsync();
        Assert.True(systemctl.IsEnabled(SystemdServiceRegistrar.UnitName));
        Assert.True(systemctl.IsActive(SystemdServiceRegistrar.UnitName));
        Assert.Equal(ProtectionInstallation.Service, await registrar.GetInstallationAsync());

        // Installing again restarts the running protection with the program just copied.
        tools.Calls.Clear();
        await registrar.RegisterAsync(Program);
        await registrar.StartAsync();
        Assert.Equal(
            [
                "systemctl daemon-reload",
                "systemctl is-active --quiet parentalcontrol.service",
                "systemctl enable --now parentalcontrol.service",
                "systemctl restart parentalcontrol.service"
            ],
            tools.Calls);

        // A repair of the database stops the protection and starts it again.
        Assert.True(await registrar.StopIfActiveAsync());
        Assert.False(systemctl.IsActive(SystemdServiceRegistrar.UnitName));
        Assert.False(await registrar.StopIfActiveAsync());
        await registrar.StartAsync();
        Assert.True(systemctl.IsActive(SystemdServiceRegistrar.UnitName));

        await registrar.UninstallAsync();
        Assert.False(File.Exists(registrar.LocalUnit));
        Assert.Equal(ProtectionInstallation.None, await registrar.GetInstallationAsync());
        // Removing again: disabling a unit that does not exist fails, and nothing else happens.
        tools.Calls.Clear();
        await registrar.UninstallAsync();
        Assert.Equal(["systemctl disable --now parentalcontrol.service"], tools.Calls);
    }

    [Fact]
    public async Task Systemd_UsesTheUnitOfThePackageWhenThereIsOne()
    {
        using var directories = new TemporaryDirectory();
        var (systemctl, _, registrar) = CreateSystemd(257, directories);
        Directory.CreateDirectory(Path.GetDirectoryName(registrar.PackagedUnit)!);
        File.WriteAllText(registrar.PackagedUnit, SystemdServiceRegistrar.BuildUnit(Program));

        await registrar.RegisterAsync(Program);
        await registrar.StartAsync();

        Assert.False(File.Exists(registrar.LocalUnit));
        Assert.True(systemctl.IsActive(SystemdServiceRegistrar.UnitName));
        await registrar.UninstallAsync();
        Assert.True(File.Exists(registrar.PackagedUnit));
        Assert.False(systemctl.IsEnabled(SystemdServiceRegistrar.UnitName));
    }

    [Fact]
    public async Task Systemd_ReportsACommandThatFailed()
    {
        using var directories = new TemporaryDirectory();
        var commands = new RecordingCommands().Returning(
            "/usr/bin/systemctl daemon-reload",
            new CommandResult(1, "", "Failed to reload daemon: Access denied\n"));
        var registrar = new SystemdServiceRegistrar(commands, directories.Combine("etc"), directories.Combine("lib"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => registrar.RegisterAsync(Program));

        Assert.Contains("Access denied", error.Message, StringComparison.Ordinal);
    }

    // The unit that the packages install is the one the archive installation writes, and both
    // keep the line endings of Linux, also when the program is built on Windows.
    // The administrators read the history from the interface (I25): its folders take their
    // group, with the setgid bit for the files to come, and nobody else may enter them.
    [Fact]
    public async Task History_BelongsToTheGroupOfTheAdministrators()
    {
        using var state = new TemporaryDirectory();
        var tracking = new TrackingOptions
        {
            DatabasePath = state.Combine(Path.Combine("data", "tracking.db")),
            BackupDirectory = state.Combine("backups")
        };
        Directory.CreateDirectory(state.Combine("data"));
        File.WriteAllText(tracking.DatabasePath, "");
        var commands = new RecordingCommands()
            .Returning($"{HistoryAccess.Getent} group sudo", new CommandResult(2, "", ""));

        Assert.Equal("wheel", await new HistoryAccess(commands, state.Path).ShareAsync(tracking));

        Assert.Equal(
        [
            $"{HistoryAccess.Getent} group sudo",
            $"{HistoryAccess.Getent} group wheel",
            $"{HistoryAccess.Chgrp} -R wheel {state.Combine("data")}",
            $"{HistoryAccess.Chgrp} -R wheel {state.Combine("backups")}"
        ], commands.Calls);
        Assert.True(Directory.Exists(tracking.BackupDirectory));
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(
                UnixFileMode.SetGroup | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                UnixFileMode.GroupRead | UnixFileMode.GroupExecute,
                File.GetUnixFileMode(state.Combine("data")));
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead,
                File.GetUnixFileMode(tracking.DatabasePath));
        }
    }

    // A history moved elsewhere keeps the rights of its folder; without a group of administrators
    // nothing changes.
    [Fact]
    public async Task History_OutsideTheFolderOfTheProtectionKeepsItsRights()
    {
        using var state = new TemporaryDirectory();
        using var elsewhere = new TemporaryDirectory();
        var tracking = new TrackingOptions
        {
            DatabasePath = elsewhere.Combine("tracking.db"),
            BackupDirectory = state.Combine("backups")
        };
        var commands = new RecordingCommands();

        Assert.Equal("sudo", await new HistoryAccess(commands, state.Path).ShareAsync(tracking));
        Assert.Equal(
            [$"{HistoryAccess.Getent} group sudo", $"{HistoryAccess.Chgrp} -R sudo {state.Combine("backups")}"],
            commands.Calls);

        var none = new RecordingCommands()
            .Returning($"{HistoryAccess.Getent} group sudo", new CommandResult(2, "", ""))
            .Returning($"{HistoryAccess.Getent} group wheel", new CommandResult(2, "", ""));
        Assert.Null(await new HistoryAccess(none, elsewhere.Path).ShareAsync(tracking));
        Assert.Equal(2, none.Calls.Count);

        var failing = new RecordingCommands()
            .Returning($"{HistoryAccess.Chgrp} -R sudo {state.Combine("backups")}", new CommandResult(1, "", "Operation not permitted"));
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new HistoryAccess(failing, state.Path).ShareAsync(tracking));
        Assert.Contains("Operation not permitted", failure.Message);
    }

    [Fact]
    public void Systemd_PackagedUnitIsTheUnitOfTheInstalledProgram()
    {
        var packaged = File.ReadAllText(Path.Combine(RepositoryRoot(), "packaging", "linux", "parentalcontrol.service"));
        var unit = SystemdServiceRegistrar.BuildUnit(InstallationLayout.Linux.ApplicationDirectory + "/ParentalControl");

        Assert.Equal(unit, packaged.ReplaceLineEndings("\n"));
        Assert.DoesNotContain('\r', unit);
        Assert.DoesNotContain('\r', NftablesDnsRedirect.BuildRuleset(PlatformDefaults.LinuxDnsPort));
    }

    // pkexec asks for the action whose program is the one it runs, the installed CLI (M13); the
    // dialog speaks the four languages of the interface.
    [Fact]
    public void Polkit_ActionRunsTheInstalledCli()
    {
        var policy = XDocument.Load(
            Path.Combine(RepositoryRoot(), "packaging", "linux", "io.github.morettit.parentalcontrol.policy"));
        var action = Assert.Single(policy.Root!.Elements("action"));

        Assert.Equal("io.github.morettit.parentalcontrol.manage", (string?)action.Attribute("id"));
        Assert.Equal(
            $"{InstallationLayout.Linux.ApplicationDirectory}/{InstallationLayout.Linux.CliExecutableName}",
            action.Elements("annotate").Single(note => (string?)note.Attribute("key") == "org.freedesktop.policykit.exec.path").Value);
        Assert.Equal("auth_admin_keep", action.Element("defaults")!.Element("allow_active")!.Value);
        foreach (var name in new[] { "description", "message" })
        {
            Assert.Equal(
                [null, "es", "fr", "it"],
                action.Elements(name).Select(text => (string?)text.Attribute(XNamespace.Xml + "lang")).Order());
        }
    }

    [Fact]
    public void Logind_CountsThePeopleAtTheComputer()
    {
        var sessions = LogindSession.ToUserSessions(
            [
                new LogindSession("2", 1000, "user", "seat0", IsActive: true),
                new LogindSession("c1", 120, "greeter", "seat0", IsActive: false),
                new LogindSession("7", 1001, "user", null, IsActive: true),
                new LogindSession("8", 1002, "background", null, IsActive: false),
                new LogindSession("9", 1003, "user", "seat0", IsActive: false)
            ],
            uid => uid == 1000 ? "anna" : null);

        Assert.Equal(
            [
                new UserSession("2", "S-1-22-1-1000", "anna", IsActive: true, IsConsole: true),
                // Over SSH: no seat, always active.
                new UserSession("7", "S-1-22-1-1001", "1001", IsActive: true, IsConsole: false),
                // Fast user switching: the session in the background of the console.
                new UserSession("9", "S-1-22-1-1003", "1003", IsActive: false, IsConsole: true)
            ],
            sessions);
    }

    // Reads the sessions of this Linux without changing anything.
    [OSFact("linux")]
    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    public void Logind_ReadsTheSessionsOfThisComputer()
    {
        var sessions = new LogindUserSessions().GetSessions();

        Assert.All(sessions, session => Assert.True(UnixAccounts.TryGetUid(session.UserSid, out _)));
        Assert.Equal("root", UnixUserNames.Resolve(0));
    }

    // A copy from a Windows drive or a USB stick gives every file 0777: the program of root must
    // not stay writable by other users.
    [OSFact("linux", "macos")]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void ProgramFolder_TakesAwayTheRightsOfOtherUsers()
    {
        using var directory = new TemporaryDirectory();
        var program = directory.Combine("ParentalControl");
        var runtimes = directory.Combine("runtimes");
        var library = Path.Combine(runtimes, "libe_sqlite3.so");
        Directory.CreateDirectory(runtimes);
        File.WriteAllText(program, "");
        File.WriteAllText(library, "");
        foreach (var path in new[] { program, library, runtimes, directory.Path })
        {
            File.SetUnixFileMode(path, (UnixFileMode)0b111_111_111);
        }

        ProgramFolder.Secure(directory.Path, program);

        Assert.Equal((UnixFileMode)0b111_101_101, File.GetUnixFileMode(program));
        Assert.Equal((UnixFileMode)0b110_100_100, File.GetUnixFileMode(library));
        Assert.Equal((UnixFileMode)0b111_101_101, File.GetUnixFileMode(runtimes));
        Assert.Equal((UnixFileMode)0b111_101_101, File.GetUnixFileMode(directory.Path));
    }

    [Fact]
    public async Task Installer_RefusesWithoutRootAndChangesNothing()
    {
        using var directory = new TemporaryDirectory();
        var installation = new FakeInstallation(directory);

        Assert.Equal(5, await installation.Installer.InstallAsync("/tmp/release/ParentalControl", privileged: false));
        Assert.Equal(5, await installation.Installer.UninstallAsync(privileged: false));

        Assert.Empty(installation.Steps);
        Assert.Contains("sudo", installation.Errors.ToString(), StringComparison.Ordinal);
    }

    // The program and its settings go to their folders, the unit is registered, the DNS is sent
    // to the filter on the port of the settings, the protection starts and its filter answers.
    [Fact]
    public async Task Installer_DeploysRegistersRedirectsStartsAndChecks()
    {
        using var directory = new TemporaryDirectory();
        var installation = new FakeInstallation(directory) { Probe = { AnswerAfter = 3 } };

        Assert.Equal(0, await installation.Installer.InstallAsync("/tmp/release/ParentalControl", privileged: true));

        Assert.Equal(
            [
                $"deploy /tmp/release/ParentalControl to {installation.Layout.ApplicationDirectory}, settings to {installation.Layout.SettingsDirectory}",
                $"secure {installation.Layout.ApplicationDirectory} for {installation.Layout.ApplicationDirectory}/ParentalControl",
                $"link {installation.Layout.ApplicationDirectory}/ParentalControl",
                $"register {installation.Layout.ApplicationDirectory}/ParentalControl",
                "redirect 5300",
                "start",
                "after install"
            ],
            installation.Steps);
        Assert.Equal("""{ "ParentalControl": { "Tracking": { "DnsPort": 5300 } } }""", File.ReadAllText(installation.Installer.SettingsPath));
        Assert.Equal(new IPEndPoint(IPAddress.Loopback, 5300), installation.Probe.Endpoint);
        Assert.Equal(3, installation.Probe.Attempts);
        Assert.Equal("systemd service installed and started.", installation.Output.ToString().Trim());
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead,
                File.GetUnixFileMode(installation.Installer.SettingsPath));
        }
    }

    // Installing again keeps the settings the parents changed.
    [Fact]
    public async Task Installer_KeepsTheInstalledSettings()
    {
        using var directory = new TemporaryDirectory();
        var installation = new FakeInstallation(directory);
        Directory.CreateDirectory(installation.Layout.SettingsDirectory);
        File.WriteAllText(installation.Installer.SettingsPath, """{ "ParentalControl": { "Tracking": { "DnsPort": 5333 } } }""");

        Assert.Equal(0, await installation.Installer.InstallAsync("/tmp/release/ParentalControl", privileged: true));

        Assert.Contains("redirect 5333", installation.Steps);
        Assert.Contains("5333", File.ReadAllText(installation.Installer.SettingsPath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Installer_FailsWhenTheFilterDoesNotAnswer()
    {
        using var directory = new TemporaryDirectory();
        var installation = new FakeInstallation(directory) { Probe = { AnswerAfter = int.MaxValue } };

        Assert.Equal(1, await installation.Installer.InstallAsync("/tmp/release/ParentalControl", privileged: true));

        Assert.Contains("journalctl -u parentalcontrol.service", installation.Errors.ToString(), StringComparison.Ordinal);
        Assert.Equal(31, installation.Probe.Attempts);
        Assert.DoesNotContain("after install", installation.Steps);
    }

    [Fact]
    public async Task Installer_ExplainsAStepThatFailed()
    {
        using var directory = new TemporaryDirectory();
        var installation = new FakeInstallation(directory) { RedirectFailures = 1 };

        Assert.Equal(1, await installation.Installer.InstallAsync("/tmp/release/ParentalControl", privileged: true));

        Assert.Contains("did not complete: nft could not load the table", installation.Errors.ToString(), StringComparison.Ordinal);
        Assert.Contains("--uninstall-service", installation.Errors.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("start", installation.Steps);
    }

    [Fact]
    public async Task Installer_TakesEveryChangeBack()
    {
        using var directory = new TemporaryDirectory();
        var installation = new FakeInstallation(directory) { FailedBrowsers = ["/etc/firefox/policies/policies.json"] };

        Assert.Equal(0, await installation.Installer.UninstallAsync(privileged: true));

        Assert.Equal(["uninstall", "remove redirect", "remove browser policies", "remove hosts entries", "after removal"], installation.Steps);
        Assert.Contains("/etc/firefox/policies/policies.json", installation.Errors.ToString(), StringComparison.Ordinal);
        Assert.Equal("systemd service removed.", installation.Output.ToString().Trim());
    }

    // Installed from the archive, the program gets the command of the help, also in place of an
    // older link; a package brings its own command, and a file of the administrator stays.
    [OSFact("linux", "macos")]
    public void CommandLink_PutsTheCommandOfTheHelpOnThePath()
    {
        using var directory = new TemporaryDirectory();
        var program = directory.Combine(Path.Combine("opt", "ParentalControl"));
        var link = directory.Combine(Path.Combine("local", "bin", "parentalcontrol"));
        var packaged = directory.Combine(Path.Combine("usr", "bin", "parentalcontrol"));

        CommandLink.Create(program, link, packaged);
        Assert.Equal(program, new FileInfo(link).LinkTarget);

        File.Delete(link);
        File.CreateSymbolicLink(link, directory.Combine(Path.Combine("old", "ParentalControl")));
        CommandLink.Create(program, link, packaged);
        Assert.Equal(program, new FileInfo(link).LinkTarget);

        File.Delete(link);
        File.WriteAllText(link, "#!/bin/sh");
        CommandLink.Create(program, link, packaged);
        Assert.Null(new FileInfo(link).LinkTarget);
        Assert.Equal("#!/bin/sh", File.ReadAllText(link));

        File.Delete(link);
        Directory.CreateDirectory(Path.GetDirectoryName(packaged)!);
        File.WriteAllText(packaged, "package");
        CommandLink.Create(program, link, packaged);
        Assert.False(File.Exists(link));
    }

    // A multi-file build goes to the folder of the program, its settings to the folder of the
    // settings, where they are never replaced.
    [Fact]
    public void Deploy_PutsTheSettingsInTheirOwnFolder()
    {
        using var directory = new TemporaryDirectory();
        var source = directory.Combine("release");
        Directory.CreateDirectory(source);
        var executable = Path.Combine(source, InstallationLayout.Current.CliExecutableName);
        File.WriteAllText(executable, "program");
        File.WriteAllText(Path.ChangeExtension(executable, ".dll"), "assembly");
        File.WriteAllText(Path.Combine(source, "appsettings.json"), """{ "ParentalControl": {} }""");
        var programs = directory.Combine("opt");
        var settings = directory.Combine("etc");

        var installed = ApplicationFiles.Deploy(executable, programs, settings);

        Assert.Equal(Path.Combine(programs, Path.GetFileName(executable)), installed);
        Assert.True(File.Exists(Path.ChangeExtension(installed, ".dll")));
        Assert.False(File.Exists(Path.Combine(programs, "appsettings.json")));
        Assert.Equal("""{ "ParentalControl": {} }""", File.ReadAllText(Path.Combine(settings, "appsettings.json")));

        File.WriteAllText(Path.Combine(settings, "appsettings.json"), """{ "ParentalControl": { "Users": {} } }""");
        ApplicationFiles.Deploy(executable, programs, settings);
        Assert.Contains("Users", File.ReadAllText(Path.Combine(settings, "appsettings.json")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RedirectWorker_SendsTheDnsToTheFilterAgainWhenThePortChanges()
    {
        var settings = TestOptionsMonitor.Create(new ProtectionOptions { Tracking = { DnsPort = 5300 } });
        var redirect = new FakeRedirect();
        using var worker = new DnsRedirectWorker(NullLogger<DnsRedirectWorker>.Instance, settings, redirect);
        var attempts = new SemaphoreSlim(0);
        worker.Attempted += (_, _) => attempts.Release();

        await worker.StartAsync(CancellationToken.None);
        Assert.True(await attempts.WaitAsync(TimeSpan.FromSeconds(10)));
        // Another change of the settings keeps the table.
        settings.Set(new ProtectionOptions { RefreshIntervalMinutes = 30, Tracking = { DnsPort = 5300 } });
        settings.Set(new ProtectionOptions { Tracking = { DnsPort = 5301 } });
        Assert.True(await attempts.WaitAsync(TimeSpan.FromSeconds(10)));
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal([5300, 5301], redirect.Ports);
        Assert.Equal(0, redirect.Removals);
    }

    [Fact]
    public async Task RedirectWorker_TriesAgainAfterAFailure()
    {
        var settings = TestOptionsMonitor.Create(new ProtectionOptions());
        var redirect = new FakeRedirect { Failures = 1 };
        using var worker = new DnsRedirectWorker(NullLogger<DnsRedirectWorker>.Instance, settings, redirect)
        {
            RetryInterval = TimeSpan.FromMilliseconds(20)
        };
        var outcomes = new List<bool>();
        var attempts = new SemaphoreSlim(0);
        worker.Attempted += (_, applied) =>
        {
            outcomes.Add(applied);
            attempts.Release();
        };

        await worker.StartAsync(CancellationToken.None);
        Assert.True(await attempts.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(await attempts.WaitAsync(TimeSpan.FromSeconds(10)));
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal([false, true], outcomes.Take(2));
    }

    // On macOS a new network service starts with the DNS of DHCP: the redirect is applied again
    // and again, and the log says so only the first time.
    [Fact]
    public async Task RedirectWorker_AppliesTheRedirectAgainQuietly()
    {
        var settings = TestOptionsMonitor.Create(new ProtectionOptions { Tracking = { DnsPort = 53 } });
        var redirect = new FakeRedirect();
        var logger = new RecordingLogger<DnsRedirectWorker>();
        using var worker = new DnsRedirectWorker(logger, settings, redirect)
        {
            RecheckInterval = TimeSpan.FromMilliseconds(20)
        };
        var attempts = new SemaphoreSlim(0);
        worker.Attempted += (_, _) => attempts.Release();

        await worker.StartAsync(CancellationToken.None);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            Assert.True(await attempts.WaitAsync(TimeSpan.FromSeconds(10)));
        }
        await worker.StopAsync(CancellationToken.None);

        Assert.True(redirect.Ports.Count >= 3);
        Assert.All(redirect.Ports, port => Assert.Equal(53, port));
        Assert.Single(logger.Messages, message => message.Contains("sent to the filter", StringComparison.Ordinal));
    }

    // Saving other settings again and again does not put the next check off.
    [Fact]
    public async Task RedirectWorker_ChecksAgainWhileOtherSettingsChange()
    {
        var settings = TestOptionsMonitor.Create(new ProtectionOptions { Tracking = { DnsPort = 53 } });
        using var worker = new DnsRedirectWorker(NullLogger<DnsRedirectWorker>.Instance, settings, new FakeRedirect())
        {
            RecheckInterval = TimeSpan.FromMilliseconds(200)
        };
        var attempts = new SemaphoreSlim(0);
        worker.Attempted += (_, _) => attempts.Release();
        using var saving = new CancellationTokenSource();

        await worker.StartAsync(CancellationToken.None);
        Assert.True(await attempts.WaitAsync(TimeSpan.FromSeconds(10)));
        var saves = Task.Run(async () =>
        {
            while (!saving.IsCancellationRequested)
            {
                settings.Set(new ProtectionOptions { RefreshIntervalMinutes = 30, Tracking = { DnsPort = 53 } });
                await Task.Delay(20, CancellationToken.None);
            }
        });
        var rechecked = await attempts.WaitAsync(TimeSpan.FromSeconds(10));
        await saving.CancelAsync();
        await saves;
        await worker.StopAsync(CancellationToken.None);

        Assert.True(rechecked);
    }

    // A change of the settings that follows a retry is applied: the wait that the retry left
    // behind used to take it.
    [Fact]
    public async Task RedirectWorker_AppliesAChangeThatFollowsARetry()
    {
        var settings = TestOptionsMonitor.Create(new ProtectionOptions { Tracking = { DnsPort = 5300 } });
        var redirect = new FakeRedirect { Failures = 1 };
        using var worker = new DnsRedirectWorker(NullLogger<DnsRedirectWorker>.Instance, settings, redirect)
        {
            RetryInterval = TimeSpan.FromMilliseconds(20)
        };
        var attempts = new SemaphoreSlim(0);
        worker.Attempted += (_, _) => attempts.Release();

        await worker.StartAsync(CancellationToken.None);
        Assert.True(await attempts.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(await attempts.WaitAsync(TimeSpan.FromSeconds(10)));
        settings.Set(new ProtectionOptions { Tracking = { DnsPort = 5301 } });
        Assert.True(await attempts.WaitAsync(TimeSpan.FromSeconds(10)));
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal([5300, 5301], redirect.Ports);
    }

    [Fact]
    public void Help_NamesTheProgramTheServiceAndTheSettingsOfEachSystem()
    {
        var linux = CliHelp.Unix("systemd service", "/etc/parentalcontrol/appsettings.json");

        Assert.Contains("parentalcontrol --install-service Install as a systemd service", linux, StringComparison.Ordinal);
        Assert.Contains("--install-task    The same as --install-service", linux, StringComparison.Ordinal);
        Assert.Contains("/etc/parentalcontrol/appsettings.json", linux, StringComparison.Ordinal);
        Assert.DoesNotContain(".exe", linux, StringComparison.Ordinal);
        Assert.Contains("ParentalControl.exe --install-service Install as an automatic Windows service", CliHelp.Windows, StringComparison.Ordinal);
        Assert.Equal(OperatingSystem.IsWindows(), CliHelp.ForCurrentOS().Contains(".exe", StringComparison.Ordinal));
    }

    private static (EmulatedSystemctl Systemctl, EmulatedTools Tools, SystemdServiceRegistrar Registrar) CreateSystemd(
        int version,
        TemporaryDirectory directories)
    {
        var local = directories.Combine("etc");
        var packaged = directories.Combine("lib");
        var systemctl = new EmulatedSystemctl(version, unit =>
            new[] { Path.Combine(local, unit), Path.Combine(packaged, unit) }.FirstOrDefault(File.Exists));
        var tools = new EmulatedTools(systemctl);
        return (systemctl, tools, new SystemdServiceRegistrar(tools, local, packaged));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ParentalControl.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new DirectoryNotFoundException("The repository was not found.");
    }

    // An installation whose every step is recorded instead of done.
    private sealed class FakeInstallation
    {
        public FakeInstallation(TemporaryDirectory directory)
        {
            Layout = InstallationLayout.Linux with
            {
                ApplicationDirectory = directory.Combine("opt"),
                SettingsDirectory = directory.Combine("etc"),
                StateDirectory = directory.Combine("var")
            };
            var registrar = new FakeRegistrar(Steps);
            _redirect = new FakeRedirect(Steps);
            Installer = new UnixInstaller
            {
                Layout = Layout,
                Registrar = registrar,
                Redirect = _redirect,
                Probe = Probe,
                ServiceDescription = "systemd service",
                LogCommand = "journalctl -u " + SystemdServiceRegistrar.UnitName,
                OpenDefaultSettings = () => new MemoryStream(Encoding.UTF8.GetBytes(
                    """{ "ParentalControl": { "Tracking": { "DnsPort": 5300 } } }""")),
                Deploy = (executable, programs, settings) =>
                {
                    Steps.Add($"deploy {executable} to {programs}, settings to {settings}");
                    return programs + "/ParentalControl";
                },
                SecureProgramFolder = (folder, program) => Steps.Add($"secure {folder} for {program}"),
                LinkCommand = program => Steps.Add($"link {program}"),
                RemoveBrowserPolicies = () =>
                {
                    Steps.Add("remove browser policies");
                    return Task.FromResult(new BrowserPolicyCleanup(0, FailedBrowsers));
                },
                RemoveHostsEntries = () =>
                {
                    Steps.Add("remove hosts entries");
                    return Task.CompletedTask;
                },
                AfterInstall = _ =>
                {
                    Steps.Add("after install");
                    return Task.CompletedTask;
                },
                AfterRemoval = _ =>
                {
                    Steps.Add("after removal");
                    return Task.CompletedTask;
                },
                Output = Output,
                Errors = Errors,
                Delay = _ => Task.CompletedTask
            };
        }

        private readonly FakeRedirect _redirect;

        public InstallationLayout Layout { get; }
        public List<string> Steps { get; } = [];
        public FakeProbe Probe { get; } = new();
        public IReadOnlyList<string> FailedBrowsers { get; init; } = [];
        public int RedirectFailures { init => _redirect.Failures = value; }
        public StringWriter Output { get; } = new();
        public StringWriter Errors { get; } = new();
        public UnixInstaller Installer { get; }
    }

    private sealed class FakeRegistrar(List<string> steps) : IServiceRegistrar
    {
        public Task<ProtectionInstallation> GetInstallationAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(ProtectionInstallation.None);
        }

        public Task RegisterAsync(string executable, CancellationToken cancellationToken = default)
        {
            steps.Add($"register {executable}");
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            steps.Add("start");
            return Task.CompletedTask;
        }

        public Task UninstallAsync(CancellationToken cancellationToken = default)
        {
            steps.Add("uninstall");
            return Task.CompletedTask;
        }
    }

    private sealed class FakeRedirect(List<string>? steps = null) : ISystemDnsRedirect
    {
        public List<int> Ports { get; } = [];
        public int Removals { get; private set; }
        public int Failures { get; set; }

        public Task ApplyAsync(TrackingOptions tracking, CancellationToken cancellationToken = default)
        {
            if (Failures > 0)
            {
                Failures--;
                throw new InvalidOperationException("nft could not load the table");
            }
            Ports.Add(tracking.DnsPort);
            steps?.Add($"redirect {tracking.DnsPort}");
            return Task.CompletedTask;
        }

        public Task RemoveAsync(CancellationToken cancellationToken = default)
        {
            Removals++;
            steps?.Add("remove redirect");
            return Task.CompletedTask;
        }
    }

    // Answers from the given attempt on.
    private sealed class FakeProbe : IDnsProbe
    {
        public int AnswerAfter { get; set; } = 1;
        public int Attempts { get; private set; }
        public IPEndPoint? Endpoint { get; private set; }

        public Task<bool> IsRespondingAsync(IPEndPoint endpoint, CancellationToken cancellationToken = default)
        {
            Endpoint = endpoint;
            Attempts++;
            return Task.FromResult(Attempts >= AnswerAfter);
        }
    }

    // Keeps the messages written to the log.
    private sealed class RecordingLogger<T> : ILogger<T>
    {
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_messages)
                {
                    return _messages.ToArray();
                }
            }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            lock (_messages)
            {
                _messages.Add(formatter(state, exception));
            }
        }
    }
}
