using System.Runtime.Versioning;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Configuration;
using ParentalControl.MacOS;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Tests.Emulators;

namespace ParentalControl.Tests;

// The adapters of macOS (phase 3): the console user, the DNS of the network services, the launchd
// daemon and the browser policies, against the emulators of the tools the labs recorded. Nothing
// here changes the computer that runs the tests.
public sealed class MacAdapterTests
{
    private const string Program = "/Library/Application Support/ParentalControl/ParentalControl";
    private const string Firefox = MacBrowserPolicies.FirefoxDomain;
    private const string Legend = "An asterisk (*) denotes that a network service is disabled.";

    private static readonly string Child = UnixAccounts.SidFor(501);
    private static readonly string Parent = UnixAccounts.SidFor(502);

    [Theory]
    [InlineData(null, 0u)]
    [InlineData("", 501u)]
    [InlineData("loginwindow", 0u)]
    [InlineData("root", 0u)]
    public void ConsoleSession_IsNobodyAtTheSignInWindow(string? userName, uint uid)
    {
        Assert.Empty(MacConsoleSession.ToUserSessions(userName, uid));
    }

    [Fact]
    public void ConsoleSession_IsThePersonInFrontOfTheScreen()
    {
        Assert.Equal(
            new UserSession("console", "S-1-22-1-501", "runner", IsActive: true, IsConsole: true),
            Assert.Single(MacConsoleSession.ToUserSessions("runner", 501)));
    }

    // Reads the console of this Mac without changing anything.
    [OSFact("macos")]
    [SupportedOSPlatform("macos")]
    public void ConsoleSessions_ReadTheConsoleOfThisMac()
    {
        var sessions = new MacConsoleSessions().GetSessions();

        Assert.True(sessions.Count <= 1);
        Assert.All(sessions, session => Assert.True(UnixAccounts.TryGetUid(session.UserSid, out var uid) && uid != 0));
    }

    // Every service asks the filter, disabled ones too, and gets back the servers it had: its own
    // or those of DHCP. Checking again changes nothing, and finds a new service or a service whose
    // servers someone changed.
    [Fact]
    public async Task NetworkSetup_SendsEveryServiceToTheFilterAndGivesItsServersBack()
    {
        using var state = new TemporaryDirectory();
        var networkSetup = new EmulatedNetworkSetup("Wi-Fi", "USB 10/100/1000 LAN", "*Thunderbolt Bridge")
            .WithDns("Wi-Fi", "192.168.1.1", "1.1.1.1");
        var tools = new EmulatedTools(networkSetup);
        var redirect = new NetworkSetupDnsRedirect(tools, state.Path);
        var tracking = new TrackingOptions { DnsPort = 53 };

        await redirect.ApplyAsync(tracking);

        Assert.All(networkSetup.Services, service => Assert.Equal(["127.0.0.1"], networkSetup.DnsOf(service)));
        tools.Calls.Clear();
        await redirect.ApplyAsync(tracking);
        Assert.DoesNotContain(tools.Calls, call => call.StartsWith("networksetup -setdnsservers", StringComparison.Ordinal));

        await tools.RunAsync(NetworkSetupDnsRedirect.NetworkSetup, ["-createnetworkservice", "iPhone USB", "iPhone USB"]);
        await tools.RunAsync(NetworkSetupDnsRedirect.NetworkSetup, ["-setdnsservers", "Wi-Fi", "8.8.8.8"]);
        await redirect.ApplyAsync(tracking);
        Assert.Equal(["127.0.0.1"], networkSetup.DnsOf("iPhone USB"));
        Assert.Equal(["127.0.0.1"], networkSetup.DnsOf("Wi-Fi"));

        await redirect.RemoveAsync();

        Assert.Equal(["192.168.1.1", "1.1.1.1"], networkSetup.DnsOf("Wi-Fi"));
        Assert.Empty(networkSetup.DnsOf("USB 10/100/1000 LAN"));
        Assert.Empty(networkSetup.DnsOf("Thunderbolt Bridge"));
        Assert.Empty(networkSetup.DnsOf("iPhone USB"));
        Assert.False(File.Exists(redirect.StatePath));
    }

    // A service left at the filter by an earlier installation whose state is lost gets the servers
    // of DHCP back.
    [Fact]
    public async Task NetworkSetup_GivesDhcpBackToAServiceLeftAtTheFilter()
    {
        using var state = new TemporaryDirectory();
        var networkSetup = new EmulatedNetworkSetup("Wi-Fi", "Ethernet").WithDns("Wi-Fi", "127.0.0.1");
        var redirect = new NetworkSetupDnsRedirect(new EmulatedTools(networkSetup), state.Path);

        await redirect.RemoveAsync();
        Assert.Empty(networkSetup.DnsOf("Wi-Fi"));

        networkSetup.WithDns("Wi-Fi", "127.0.0.1");
        await redirect.ApplyAsync(new TrackingOptions { DnsPort = 53 });
        await redirect.RemoveAsync();
        Assert.Empty(networkSetup.DnsOf("Wi-Fi"));
    }

    // networksetup sends the queries to port 53 only.
    [Fact]
    public async Task NetworkSetup_RefusesAFilterOnAnotherPort()
    {
        using var state = new TemporaryDirectory();
        var tools = new EmulatedTools(new EmulatedNetworkSetup("Wi-Fi"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new NetworkSetupDnsRedirect(tools, state.Path).ApplyAsync(new TrackingOptions { DnsPort = 5353 }));

        Assert.Contains("port 53", error.Message, StringComparison.Ordinal);
        Assert.Empty(tools.Calls);
    }

    // A service that cannot get its servers back stays in the state, to be tried again.
    [Fact]
    public async Task NetworkSetup_KeepsWhatItCouldNotGiveBack()
    {
        using var state = new TemporaryDirectory();
        var tool = NetworkSetupDnsRedirect.NetworkSetup;
        var commands = new RecordingCommands()
            .Returning($"{tool} -listallnetworkservices", new CommandResult(0, $"{Legend}\nWi-Fi\nEthernet\n", ""))
            .Returning($"{tool} -setdnsservers Wi-Fi 192.168.1.1", new CommandResult(4, "", ""));
        var redirect = new NetworkSetupDnsRedirect(commands, state.Path);
        File.WriteAllText(redirect.StatePath, """{ "Wi-Fi": [ "192.168.1.1" ], "Ethernet": [] }""");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => redirect.RemoveAsync());

        Assert.Contains("Wi-Fi", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Ethernet", error.Message, StringComparison.Ordinal);
        Assert.Contains($"{tool} -setdnsservers Ethernet Empty", commands.Calls);
        var kept = JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(redirect.StatePath));
        Assert.Equal(["192.168.1.1"], Assert.Single(kept!, pair => pair.Key == "Wi-Fi").Value);
        Assert.Single(kept!);
    }

    [Fact]
    public async Task Launchd_RegistersStartsRestartsAndRemovesTheDaemon()
    {
        using var directory = new TemporaryDirectory();
        var launchctl = new EmulatedLaunchctl(plist => File.Exists(plist) ? Program : null);
        var tools = new EmulatedTools(launchctl);
        var daemon = CreateDaemon(tools, directory);
        var target = "system/" + LaunchdServiceRegistrar.Label;

        Assert.Equal(ProtectionInstallation.None, await daemon.GetInstallationAsync());
        await daemon.RegisterAsync(Program);
        Assert.Equal(LaunchdServiceRegistrar.BuildPlist(Program, daemon.OutputPath), File.ReadAllText(daemon.PlistPath));
        Assert.Equal(LaunchdServiceRegistrar.BuildNewsyslog(daemon.OutputPath), File.ReadAllText(daemon.NewsyslogPath));
        Assert.True(Directory.Exists(Path.GetDirectoryName(daemon.LogPath)));
        Assert.Equal(ProtectionInstallation.Service, await daemon.GetInstallationAsync());
        Assert.False(launchctl.IsLoaded(LaunchdServiceRegistrar.Label));
        await daemon.StartAsync();
        Assert.True(launchctl.IsLoaded(LaunchdServiceRegistrar.Label));

        // Installing again loads the plist just written, with the program just copied.
        tools.Calls.Clear();
        await daemon.RegisterAsync(Program);
        await daemon.StartAsync();
        Assert.Equal(
            [$"launchctl print {target}", $"launchctl bootout {target}", $"launchctl bootstrap system {daemon.PlistPath}"],
            tools.Calls);

        // A repair of the database stops the protection and starts it again.
        Assert.True(await daemon.StopIfLoadedAsync());
        Assert.False(launchctl.IsLoaded(LaunchdServiceRegistrar.Label));
        Assert.False(await daemon.StopIfLoadedAsync());
        await daemon.StartAsync();
        Assert.True(launchctl.IsLoaded(LaunchdServiceRegistrar.Label));

        await daemon.UninstallAsync();
        Assert.False(launchctl.IsLoaded(LaunchdServiceRegistrar.Label));
        Assert.False(File.Exists(daemon.PlistPath));
        Assert.False(File.Exists(daemon.NewsyslogPath));
        Assert.Equal(ProtectionInstallation.None, await daemon.GetInstallationAsync());
        // Removing again: unloading a daemon that is not loaded fails, and nothing else happens.
        tools.Calls.Clear();
        await daemon.UninstallAsync();
        Assert.Equal([$"launchctl bootout {target}"], tools.Calls);
    }

    [Fact]
    public async Task Launchd_ReportsADaemonThatDoesNotLoad()
    {
        using var directory = new TemporaryDirectory();
        var launchctl = LaunchdServiceRegistrar.Launchctl;
        var plist = Path.Combine(directory.Combine("LaunchDaemons"), LaunchdServiceRegistrar.Label + ".plist");
        var commands = new RecordingCommands()
            .Returning($"{launchctl} print system/{LaunchdServiceRegistrar.Label}", new CommandResult(113, "", ""))
            .Returning($"{launchctl} bootstrap system {plist}", new CommandResult(5, "", "Bootstrap failed: 5: Input/output error\n"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateDaemon(commands, directory).StartAsync());

        Assert.Contains("Input/output error", error.Message, StringComparison.Ordinal);
        Assert.Equal(5, commands.Calls.Count(call => call.Contains(" bootstrap ", StringComparison.Ordinal)));
    }

    // The daemon runs the protection with the variable that makes it change the computer, starts
    // again when it stops, and keeps its files private to root and the group of its folder.
    [Fact]
    public void Launchd_PlistRunsTheProtectionAsTheDaemon()
    {
        const string program = "/Library/Application Support/Parental & Control/ParentalControl";
        var plist = PlistValues(ParsePlist(LaunchdServiceRegistrar.BuildPlist(program, "/Library/Logs/ParentalControl/output.log")));

        Assert.Equal(LaunchdServiceRegistrar.Label, plist["Label"].Value);
        Assert.Equal([program, "--run"], plist["ProgramArguments"].Elements("string").Select(argument => argument.Value));
        Assert.Equal("/Library/Application Support/Parental & Control", plist["WorkingDirectory"].Value);
        Assert.Equal(LaunchdServiceRegistrar.ServiceVariableValue, PlistValues(plist["EnvironmentVariables"])[LaunchdServiceRegistrar.ServiceVariable].Value);
        Assert.Equal("true", plist["RunAtLoad"].Name.LocalName);
        Assert.Equal("true", plist["KeepAlive"].Name.LocalName);
        Assert.Equal(Convert.ToInt32("027", 8).ToString(System.Globalization.CultureInfo.InvariantCulture), plist["Umask"].Value);
        Assert.Equal("/Library/Logs/ParentalControl/output.log", plist["StandardOutPath"].Value);
    }

    // Firefox gets its policies through defaults; the values it had come back with the removal,
    // the policies of the parents stay.
    [Fact]
    public async Task BrowserPolicies_LockFirefoxAndGiveBackWhatItHad()
    {
        using var directory = new TemporaryDirectory();
        var defaults = new EmulatedDefaults();
        var tools = new EmulatedTools(defaults, new EmulatedProfiles());
        await tools.RunAsync(EmulatedDefaults.ToolPath, ["write", Firefox, "DisableTelemetry", "-bool", "TRUE"]);
        await tools.RunAsync(EmulatedDefaults.ToolPath, ["write", Firefox, "DNSOverHTTPS__Enabled", "-bool", "TRUE"]);
        var policies = CreatePolicies(tools, directory, "Firefox.app", "Google Chrome.app", "Opera.app");
        var users = new UserFilterOptions { Exempt = [new ExemptUserOptions { Sid = Parent, Name = "Mamma" }] };

        var status = await policies.RefreshAsync(users, [Child, Parent, null]);

        Assert.Equal([Child], status.Users);
        Assert.Empty(status.Failed);
        Assert.Equal(["Chrome", "Firefox", "Opera"], status.Browsers);
        // Chrome waits for the parents to approve the profile.
        Assert.Equal(["Chrome", "Opera"], status.Unmanaged);
        Assert.Equal(true, defaults.ValueOf(Firefox, "EnterprisePoliciesEnabled"));
        Assert.Equal(false, defaults.ValueOf(Firefox, "DNSOverHTTPS__Enabled"));
        Assert.Equal(true, defaults.ValueOf(Firefox, "DNSOverHTTPS__Locked"));
        Assert.Equal(MacBrowserPolicies.BuildProfile(), File.ReadAllText(policies.ProfilePath));

        // The next check finds everything in place.
        tools.Calls.Clear();
        await policies.RefreshAsync(users, [Child]);
        Assert.Equal([$"defaults read {Firefox}"], tools.Calls);

        var cleanup = await policies.RemoveAllAsync();

        Assert.Equal(3, cleanup.Cleaned);
        Assert.Empty(cleanup.Failed);
        Assert.Equal(true, defaults.ValueOf(Firefox, "DisableTelemetry"));
        Assert.Equal(true, defaults.ValueOf(Firefox, "DNSOverHTTPS__Enabled"));
        Assert.Null(defaults.ValueOf(Firefox, "EnterprisePoliciesEnabled"));
        Assert.Null(defaults.ValueOf(Firefox, "DNSOverHTTPS__Locked"));
        Assert.False(File.Exists(policies.ProfilePath));
        Assert.False(File.Exists(policies.StatePath));
    }

    // On most Macs Firefox has no policies: turning the lock off leaves no domain behind, and
    // turning it on again starts from nothing.
    [Fact]
    public async Task BrowserPolicies_TurnOffWhenTheParentsDoNotWantThem()
    {
        using var directory = new TemporaryDirectory();
        var defaults = new EmulatedDefaults();
        var tools = new EmulatedTools(defaults, new EmulatedProfiles());
        var policies = CreatePolicies(tools, directory, "Firefox.app");
        await policies.RefreshAsync(new UserFilterOptions(), [Child]);

        var status = await policies.RefreshAsync(new UserFilterOptions { LockBrowsers = false }, [Child]);

        Assert.Empty(status.Users);
        Assert.Empty(status.Failed);
        Assert.Equal(1, (await tools.RunAsync(EmulatedDefaults.ToolPath, ["read", Firefox])).ExitCode);
        Assert.False(File.Exists(policies.ProfilePath));
        Assert.False(File.Exists(policies.StatePath));
        // With nothing left to give back, the next checks run no tool.
        tools.Calls.Clear();
        await policies.RefreshAsync(new UserFilterOptions { LockBrowsers = false }, [Child]);
        Assert.Empty(tools.Calls);

        // Turned on again, the lock comes back.
        await policies.RefreshAsync(new UserFilterOptions(), [Child]);
        Assert.Equal(true, defaults.ValueOf(Firefox, "DNSOverHTTPS__Locked"));
    }

    // The profile waits for the parents: the installation says where to approve it, the Chromium
    // browsers count as managed once it is approved, and the removal leaves it to them.
    [Fact]
    public async Task BrowserPolicies_ManageTheChromiumBrowsersOnceTheParentsApproveTheProfile()
    {
        using var directory = new TemporaryDirectory();
        var profiles = new ApprovedProfile(new EmulatedTools(new EmulatedDefaults(), new EmulatedProfiles()));
        var now = DateTimeOffset.UnixEpoch;
        var policies = new MacBrowserPolicies(
            profiles,
            directory.Combine("state"),
            CreateApplications(directory, "Brave Browser.app", "Opera.app"),
            NullLogger<MacBrowserPolicies>.Instance)
        {
            Now = () => now
        };
        var output = new StringWriter();

        await policies.WriteInstallNoteAsync(output);

        Assert.Contains($"open \"{policies.ProfilePath}\"", output.ToString(), StringComparison.Ordinal);
        Assert.Contains(MacBrowserPolicies.ApprovalPlace, output.ToString(), StringComparison.Ordinal);
        Assert.Equal(MacBrowserPolicies.BuildProfile(), File.ReadAllText(policies.ProfilePath));
        Assert.Equal(["Brave", "Opera"], (await policies.RefreshAsync(new UserFilterOptions(), [Child])).Unmanaged);

        profiles.Approved = true;
        Assert.Equal(["Brave", "Opera"], (await policies.RefreshAsync(new UserFilterOptions(), [Child])).Unmanaged);
        // Checked again a minute later.
        now += TimeSpan.FromMinutes(1);
        Assert.Equal(["Opera"], (await policies.RefreshAsync(new UserFilterOptions(), [Child])).Unmanaged);

        output = new StringWriter();
        await policies.WriteInstallNoteAsync(output);
        Assert.Empty(output.ToString());
        await policies.RemoveAllAsync();
        await policies.WriteRemovalNoteAsync(output);
        Assert.Contains(MacBrowserPolicies.ApprovalPlace, output.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(policies.ProfilePath));
    }

    // What it had is kept before each change, so that the removal gives it back after a failure
    // halfway too.
    [Fact]
    public async Task BrowserPolicies_ReportTheAccountsWhoseBrowsersStayUnlocked()
    {
        using var directory = new TemporaryDirectory();
        var defaults = MacBrowserPolicies.Defaults;
        var commands = new RecordingCommands()
            .Returning($"{defaults} read {Firefox}", new CommandResult(1, "", $"Domain {Firefox} does not exist\n"))
            .Returning($"{defaults} write {Firefox} EnterprisePoliciesEnabled -bool TRUE", new CommandResult(1, "", ""));
        var policies = CreatePolicies(commands, directory);

        var status = await policies.RefreshAsync(new UserFilterOptions(), [Child]);

        Assert.Equal([Child], status.Failed);
        Assert.Empty(status.Users);
        Assert.Contains("EnterprisePoliciesEnabled", File.ReadAllText(policies.StatePath), StringComparison.Ordinal);
    }

    [Fact]
    public void Profile_TurnsOffTheSecureDnsOfEveryChromiumBrowserAndNeverChanges()
    {
        var text = MacBrowserPolicies.BuildProfile();
        var profile = PlistValues(ParsePlist(text));

        Assert.Equal(text, MacBrowserPolicies.BuildProfile());
        Assert.DoesNotContain('\r', text);
        Assert.Equal("Configuration", profile["PayloadType"].Value);
        Assert.Equal(MacBrowserPolicies.ProfileIdentifier, profile["PayloadIdentifier"].Value);
        Assert.Equal("System", profile["PayloadScope"].Value);
        var payloads = profile["PayloadContent"].Elements("dict").Select(PlistValues).ToArray();
        Assert.Equal(
            ["com.google.Chrome", "com.microsoft.Edge", "org.chromium.Chromium", "com.brave.Browser", "com.vivaldi.Vivaldi"],
            payloads.Select(payload => payload["PayloadType"].Value));
        Assert.All(payloads, payload => Assert.Equal("off", payload["DnsOverHttpsMode"].Value));
        Assert.Equal("com.brave.Browser", Assert.Single(payloads, payload => payload.ContainsKey("TorDisabled"))["PayloadType"].Value);
        var uuids = payloads.Select(payload => payload["PayloadUUID"].Value).Append(profile["PayloadUUID"].Value).ToArray();
        Assert.Equal(uuids.Length, uuids.Distinct(StringComparer.Ordinal).Count());
        Assert.All(uuids, uuid => Assert.Matches("^[0-9A-F]{8}-[0-9A-F]{4}-8[0-9A-F]{3}-[89AB][0-9A-F]{3}-[0-9A-F]{12}$", uuid));
    }

    // plutil of this Mac accepts the property lists that the protection writes.
    [OSFact("macos")]
    public async Task PropertyLists_PassThePlutilOfThisMac()
    {
        using var directory = new TemporaryDirectory();
        var profile = directory.Combine("ParentalControl-Browsers.mobileconfig");
        var plist = directory.Combine(LaunchdServiceRegistrar.Label + ".plist");
        File.WriteAllText(profile, MacBrowserPolicies.BuildProfile());
        File.WriteAllText(plist, LaunchdServiceRegistrar.BuildPlist(Program, "/Library/Logs/ParentalControl/output.log"));

        var result = await SystemCommandRunner.Instance.RunAsync("/usr/bin/plutil", ["-lint", profile, plist]);

        Assert.True(result.ExitCode == 0, result.StandardOutput + result.StandardError);
    }

    // On macOS the history and the lists live in subfolders of the folder of the program, which
    // keep their own rights: only the folder and its files change.
    [OSFact("linux", "macos")]
    [UnsupportedOSPlatform("windows")]
    public void ProgramFolder_SecuresTheFilesOfTheFolderOnly()
    {
        using var directory = new TemporaryDirectory();
        var program = directory.Combine("ParentalControl");
        var settings = directory.Combine("appsettings.json");
        var data = directory.Combine("data");
        var history = Path.Combine(data, "tracking.db");
        Directory.CreateDirectory(data);
        File.WriteAllText(program, "");
        File.WriteAllText(settings, "{}");
        File.WriteAllText(history, "");
        foreach (var path in new[] { program, settings, directory.Path })
        {
            File.SetUnixFileMode(path, (UnixFileMode)0b111_111_111);
        }
        File.SetUnixFileMode(data, (UnixFileMode)0b111_101_000);
        File.SetUnixFileMode(history, (UnixFileMode)0b110_100_000);

        ProgramFolder.SecureFiles(directory.Path, program);

        Assert.Equal((UnixFileMode)0b111_101_101, File.GetUnixFileMode(directory.Path));
        Assert.Equal((UnixFileMode)0b111_101_101, File.GetUnixFileMode(program));
        Assert.Equal((UnixFileMode)0b110_100_100, File.GetUnixFileMode(settings));
        Assert.Equal((UnixFileMode)0b111_101_000, File.GetUnixFileMode(data));
        Assert.Equal((UnixFileMode)0b110_100_000, File.GetUnixFileMode(history));
    }

    // The daemon writes its own log: one line per message, with its time, level and category.
    [Fact]
    public void FileLog_WritesOneLineForEachMessage()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "Logs", "service.log");
        using (var provider = new RotatingFileLoggerProvider(path) { Now = () => new DateTimeOffset(2026, 12, 21, 15, 6, 0, TimeSpan.Zero) })
        {
            var logger = provider.CreateLogger("ParentalControl.Application.ProtectionWorker");
            logger.LogInformation("Lists updated: {Count} domains.", 3);
            logger.LogError(new InvalidOperationException("nft failed"), "Could not apply.");
            logger.Log(LogLevel.None, "Never written.");
        }

        var lines = File.ReadAllText(path).Split('\n');
        Assert.Equal("2026-12-21 15:06:00 info: ParentalControl.Application.ProtectionWorker: Lists updated: 3 domains.", lines[0]);
        Assert.Equal("2026-12-21 15:06:00 fail: ParentalControl.Application.ProtectionWorker: Could not apply.", lines[1]);
        Assert.Equal("System.InvalidOperationException: nft failed", lines[2]);
        Assert.DoesNotContain("Never written", File.ReadAllText(path), StringComparison.Ordinal);
    }

    // Past its size the log moves to service.log.1, and so on; the oldest file goes away.
    [Fact]
    public void FileLog_KeepsTheLastFiles()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.Combine("service.log");
        using (var provider = new RotatingFileLoggerProvider(path) { MaxBytes = 50, KeptFiles = 3 })
        {
            var logger = provider.CreateLogger("Test");
            for (var message = 1; message <= 6; message++)
            {
                logger.LogInformation("Message {Number} of the test, long enough to fill the file.", message);
            }
        }

        Assert.Contains("Message 6 ", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Contains("Message 5 ", File.ReadAllText(path + ".1"), StringComparison.Ordinal);
        Assert.Contains("Message 4 ", File.ReadAllText(path + ".2"), StringComparison.Ordinal);
        Assert.False(File.Exists(path + ".3"));
    }

    // A log that cannot be written is reported once and never stops the protection.
    [Fact]
    public void FileLog_ReportsOnceALogItCannotWrite()
    {
        using var directory = new TemporaryDirectory();
        var blocker = directory.Combine("Logs");
        File.WriteAllText(blocker, "a file where the folder of the log should be");
        var errors = new StringWriter();
        using var provider = new RotatingFileLoggerProvider(Path.Combine(blocker, "service.log")) { Errors = errors };
        var logger = provider.CreateLogger("Test");

        logger.LogWarning("First.");
        logger.LogWarning("Second.");

        Assert.Single(errors.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("service.log", errors.ToString(), StringComparison.Ordinal);
    }

    private static LaunchdServiceRegistrar CreateDaemon(ICommandRunner commands, TemporaryDirectory directory)
    {
        return new LaunchdServiceRegistrar(
            commands,
            directory.Combine("LaunchDaemons"),
            directory.Combine("Logs"),
            directory.Combine("newsyslog.d"))
        {
            BootstrapRetryDelay = TimeSpan.Zero
        };
    }

    // The tool of the profiles answers once: the clock stands still.
    private static MacBrowserPolicies CreatePolicies(
        ICommandRunner commands,
        TemporaryDirectory directory,
        params string[] bundles)
    {
        return new MacBrowserPolicies(
            commands,
            directory.Combine("state"),
            CreateApplications(directory, bundles),
            NullLogger<MacBrowserPolicies>.Instance)
        {
            Now = () => DateTimeOffset.UnixEpoch
        };
    }

    private static string CreateApplications(TemporaryDirectory directory, params string[] bundles)
    {
        var applications = directory.Combine("Applications");
        foreach (var bundle in bundles)
        {
            Directory.CreateDirectory(Path.Combine(applications, bundle));
        }
        return applications;
    }

    // A property list read without its document type, which names a file on the web.
    private static XElement ParsePlist(string text)
    {
        using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        return XDocument.Load(reader).Root!.Element("dict")!;
    }

    // The values of a dict, by key: each key is followed by its value.
    private static Dictionary<string, XElement> PlistValues(XElement dict)
    {
        var elements = dict.Elements().ToArray();
        var values = new Dictionary<string, XElement>(StringComparer.Ordinal);
        for (var index = 0; index + 1 < elements.Length; index += 2)
        {
            values[elements[index].Value] = elements[index + 1];
        }
        return values;
    }

    // profiles lists an approved profile with its identifier, which is all the protection reads.
    // The labs could not approve one (D5): only System Settings can.
    private sealed class ApprovedProfile(ICommandRunner tools) : ICommandRunner
    {
        public bool Approved { get; set; }

        public Task<CommandResult> RunAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken = default)
        {
            return Approved && fileName == MacBrowserPolicies.Profiles
                ? Task.FromResult(new CommandResult(
                    0,
                    $"_computerlevel[1] attribute: profileIdentifier: {MacBrowserPolicies.ProfileIdentifier}\n",
                    ""))
                : tools.RunAsync(fileName, arguments, cancellationToken);
        }
    }
}
