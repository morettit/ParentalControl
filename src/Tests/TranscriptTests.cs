using ParentalControl.Management;
using ParentalControl.Tests.Emulators;

namespace ParentalControl.Tests;

// The command emulators answer like the tools the labs recorded on real systems (M28). With
// PARENTALCONTROL_TRANSCRIPTS the same tests check a fresh recording: the Transcripts workflow
// records one every week, so a change in a tool fails there before it reaches a computer.
public sealed class TranscriptTests
{
    // Commands of each scenario that the emulators must replay, at least.
    private static readonly Dictionary<string, int> MinimumReplays = new(StringComparer.Ordinal)
    {
        ["sonda"] = 5,
        ["dns"] = 16,
        ["browser"] = 10,
        ["tools"] = 20
    };

    // The port of the filter in the table that the Linux labs loaded.
    private const int LabDnsPort = 5353;

    // The commands that the tools scenario of Linux replays, at least: getent, systemctl and nft.
    private const int MinimumLinuxToolReplays = 25;

    // The unit files and daemons that the tools scenarios write and remove with install and rm.
    private const string LocalUnits = "/etc/systemd/system/";
    private const string LaunchDaemons = "/Library/LaunchDaemons/";

    // The program of the stand-in daemon of the macOS tools scenario.
    private const string StandInProgram = "/bin/sleep";

    public static TheoryData<string, string> MacRecordings()
    {
        var recordings = new TheoryData<string, string>();
        foreach (var scenario in MinimumReplays.Keys)
        {
            foreach (var machine in Transcript.Machines("macos", scenario))
            {
                recordings.Add(machine, scenario);
            }
        }
        return recordings;
    }

    public static TheoryData<string> LinuxRecordings()
    {
        return new TheoryData<string>(Transcript.Machines("linux", "nftables"));
    }

    public static TheoryData<string> LinuxToolRecordings()
    {
        return new TheoryData<string>(Transcript.Machines("linux", "tools"));
    }

    // From the state the transcript starts in, every recorded use of networksetup, defaults,
    // profiles, dscl and launchctl gets the same output, errors and exit code from the emulator.
    // The daemon comes and goes with the install and rm commands of the lab.
    [Theory]
    [MemberData(nameof(MacRecordings))]
    public async Task MacTools_AnswerLikeTheRecordings(string machine, string scenario)
    {
        var entries = Transcript.Load("macos", machine, scenario);
        var plists = new HashSet<string>(StringComparer.Ordinal);
        var emulators = new Dictionary<string, IToolEmulator>(StringComparer.Ordinal)
        {
            ["networksetup"] = EmulatedNetworkSetup.FromFirstListing(entries),
            ["defaults"] = new EmulatedDefaults(),
            ["profiles"] = new EmulatedProfiles(),
            ["dscl"] = EmulatedDscl.FromRecording(entries),
            ["launchctl"] = new EmulatedLaunchctl(plist => plists.Contains(plist) ? StandInProgram : null)
        };

        var replayed = 0;
        foreach (var entry in entries)
        {
            // dns.sh of phase 0 gave every service its servers back without recording it, after
            // its last check through the filter (curl); format 2 records that restore.
            if (entry is { Format: 1, Tool: "curl" } && scenario == "dns")
            {
                var networkSetup = (EmulatedNetworkSetup)emulators["networksetup"];
                foreach (var service in networkSetup.Services)
                {
                    await networkSetup.RunAsync(EmulatedNetworkSetup.ToolPath, ["-setdnsservers", service, "Empty"]);
                }
            }
            TrackFiles(entry, LaunchDaemons, plists);
            if (!emulators.TryGetValue(entry.Tool, out var emulator))
            {
                continue;
            }
            var arguments = entry.Format == 2 ? entry.Arguments : emulator.SplitRecorded(entry.RecordedArguments);
            if (!emulator.Supports(arguments))
            {
                continue;
            }

            var result = await emulator.RunAsync(emulator.FileName, arguments);
            var context = $"{machine}/{scenario}: $ {entry.CommandLine}";
            if (entry.Format == 1)
            {
                // Format 1 kept the errors with the output.
                AssertSameText(entry.Output, result.StandardOutput + result.StandardError, context);
            }
            else if (entry is { Tool: "launchctl", Arguments: ["print", ..] })
            {
                AssertSameText(EmulatedLaunchctl.StableDump(entry.Output), EmulatedLaunchctl.StableDump(result.StandardOutput), context);
                AssertSameText(entry.Errors ?? "", result.StandardError, context + " [stderr]");
            }
            else
            {
                AssertSameText(entry.Output, result.StandardOutput, context);
                AssertSameText(entry.Errors ?? "", result.StandardError, context + " [stderr]");
            }
            Assert.True(entry.ExitCode is null || entry.ExitCode == result.ExitCode, $"{context}: exit {result.ExitCode}");
            replayed++;
        }

        Assert.True(
            replayed >= MinimumReplays[scenario],
            $"{machine}/{scenario}: {replayed} commands replayed, fewer than {MinimumReplays[scenario]}");
    }

    // The accounts that the protection offers in the interface, read from the recorded listings:
    // the person of each machine, never the service accounts.
    [Fact]
    public void RecordedListings_GiveThePeopleOfEachMachine()
    {
        foreach (var machine in Transcript.Machines("linux", "tools"))
        {
            var listing = Transcript.Load("linux", machine, "tools")
                .First(entry => entry.Words.SequenceEqual(["getent", "passwd"]));
            var people = UnixAccounts.ParsePasswd(listing.Output);
            var kid = Assert.Single(people, account => account.UserName == "labkid");
            // On the runner the nftables scenario creates the account first, without a full name.
            Assert.Contains(kid.DisplayName, new[] { "Lab Kid", "labkid" });
            Assert.All(people, account => Assert.True(UnixAccounts.TryGetUid(account.Sid, out var uid) && uid >= 1000, machine));
        }
        foreach (var machine in Transcript.Machines("macos", "tools"))
        {
            var listing = Transcript.Load("macos", machine, "tools")
                .First(entry => entry.Words.SequenceEqual(["dscl", ".", "-list", "/Users", "UniqueID"]));
            Assert.Equal(
                [new UserAccountEntry(UnixAccounts.SidFor(501), "runner", "runner")],
                UnixAccounts.ParseDsclUsers(listing.Output));
        }
    }

    // Debian, Fedora, Ubuntu and the WSL kernel print the loaded table alike, and the emulator of
    // nft prints it as they do: the protection of Linux can check its table by text.
    [Theory]
    [MemberData(nameof(LinuxRecordings))]
    public async Task Nftables_ListsTheLabTableAlikeOnEveryDistribution(string machine)
    {
        // The lab file is not kept: the emulator reads the table the lab wrote into it.
        var nft = new EmulatedNft(_ => EmulatedNft.LabRuleset(LabDnsPort));
        var replayed = 0;
        foreach (var entry in Transcript.Load("linux", machine, "nftables").Where(entry => entry.Tool == "nft"))
        {
            var result = await nft.RunAsync(nft.FileName, entry.Arguments);
            var context = $"{machine}/nftables: $ {entry.CommandLine}";
            AssertSameText(entry.Output, entry.Format == 1 ? result.StandardOutput + result.StandardError : result.StandardOutput, context);
            Assert.True(entry.ExitCode is null || entry.ExitCode == result.ExitCode, $"{context}: exit {result.ExitCode}");
            replayed++;
        }

        Assert.True(replayed >= 3, $"{machine}/nftables: {replayed} nft commands replayed");
        Assert.False(nft.HasTable, $"{machine}: the lab removes its table at the end");
    }

    // From the state the transcript starts in, every recorded use of getent, systemctl,
    // resolvectl and nft gets the same output, errors and exit code from the emulators. The unit
    // file comes and goes with the install and rm commands of the lab.
    [Theory]
    [MemberData(nameof(LinuxToolRecordings))]
    public async Task LinuxTools_AnswerLikeTheRecordings(string machine)
    {
        var entries = Transcript.Load("linux", machine, "tools");
        var unitFiles = new HashSet<string>(StringComparer.Ordinal);
        var resolved = entries.FirstOrDefault(entry =>
            entry.Words.SequenceEqual(["systemctl", "is-active", "systemd-resolved"]));
        var emulators = new Dictionary<string, IToolEmulator>(StringComparer.Ordinal)
        {
            ["getent"] = EmulatedGetent.FromFirstListing(entries),
            ["systemctl"] = new EmulatedSystemctl(
                EmulatedSystemctl.VersionOf(entries),
                unit => unitFiles.Contains(LocalUnits + unit) ? LocalUnits + unit : null),
            ["resolvectl"] = new EmulatedResolvectl(resolved?.Output == "active"),
            ["nft"] = new EmulatedNft(path => throw new FileNotFoundException(path))
        };

        var replayed = 0;
        foreach (var entry in entries)
        {
            TrackFiles(entry, LocalUnits, unitFiles);
            if (!emulators.TryGetValue(entry.Tool, out var emulator) || !emulator.Supports(entry.Arguments))
            {
                continue;
            }

            var result = await emulator.RunAsync(emulator.FileName, entry.Arguments);
            var context = $"{machine}/tools: $ {entry.CommandLine}";
            AssertSameText(entry.Output, result.StandardOutput, context);
            AssertSameText(entry.Errors ?? "", result.StandardError, context + " [stderr]");
            Assert.True(entry.ExitCode == result.ExitCode, $"{context}: exit {result.ExitCode}, recorded {entry.ExitCode}");
            replayed++;
        }

        Assert.True(
            replayed >= MinimumLinuxToolReplays,
            $"{machine}/tools: {replayed} commands replayed, fewer than {MinimumLinuxToolReplays}");
    }

    [Fact]
    public void Format1_KeepsOutputAndErrorsTogetherAndSkipsTheNotesOfTheLab()
    {
        var entries = Transcript.Parse(
            "system: Ubuntu\r\n" +
            "$ sudo networksetup -getdnsservers Rete \"citata\" di prova\r\n" +
            "(Please note: Rete \"citata\" di prova is currently disabled)\r\n" +
            "127.0.0.1\r\n" +
            "[exit 0]\r\n" +
            "\r\n" +
            "firefox_policy_active            PASS  note of the lab\r\n" +
            "$ nft list table inet parentalcontrol\r\n" +
            "Error: No such file or directory\r\n" +
            "\r\n" +
            "\r\n");

        Assert.Equal(2, entries.Count);
        Assert.Equal("networksetup", entries[0].Tool);
        Assert.Equal("-getdnsservers Rete \"citata\" di prova", entries[0].RecordedArguments);
        Assert.Equal("(Please note: Rete \"citata\" di prova is currently disabled)\n127.0.0.1", entries[0].Output);
        Assert.Null(entries[0].Errors);
        Assert.Equal(0, entries[0].ExitCode);
        Assert.Equal("Error: No such file or directory", entries[1].Output);
        Assert.Null(entries[1].ExitCode);
    }

    [Fact]
    public void Format2_KeepsTheArgumentsAndTheErrorsApart()
    {
        var entries = Transcript.Parse(
            Transcript.Format2Header + "\n" +
            "$ sudo networksetup -setdnsservers Rete\\ \\\"citata\\\"\\ di\\ prova 127.0.0.1\n" +
            "\n" +
            "[stderr]\n" +
            "(Please note: Rete \"citata\" di prova is currently disabled)\n" +
            "[exit 0]\n" +
            "\n" +
            "$ printf %s '' $'a\\tb' \"x \\\"y\\\"\"\n" +
            "a\tbx \"y\"\n" +
            "[exit 0]\n" +
            "\n" +
            // Written by capture() of packaging/macos/lab/common.sh with bash.
            "$ sh -c printf\\ \\\"%s\\\\n\\\"\\ \\\"\\$1\\\"\\;\\ echo\\ \\\"to\\ stderr\\\"\\ \\>\\&2\\;\\ exit\\ 3 sh Rete\\ \\\"citata\\\"\\ di\\ prova\n" +
            "Rete \"citata\" di prova\n" +
            "[stderr]\n" +
            "to stderr\n" +
            "[exit 3]\n");

        Assert.Equal(["-setdnsservers", "Rete \"citata\" di prova", "127.0.0.1"], entries[0].Arguments);
        Assert.Equal("", entries[0].Output);
        Assert.Equal("(Please note: Rete \"citata\" di prova is currently disabled)", entries[0].Errors);
        Assert.Equal(["printf", "%s", "", "a\tb", "x \"y\""], entries[1].Words);
        Assert.Null(entries[1].Errors);
        Assert.Equal(
            ["sh", "-c", "printf \"%s\\n\" \"$1\"; echo \"to stderr\" >&2; exit 3", "sh", "Rete \"citata\" di prova"],
            entries[2].Words);
        Assert.Equal(("Rete \"citata\" di prova", "to stderr", 3), (entries[2].Output, entries[2].Errors, entries[2].ExitCode));
    }

    [Fact]
    public async Task Emulators_RefuseWhatTheLabsDidNotRecord()
    {
        var networkSetup = new EmulatedNetworkSetup("Wi-Fi", "*Thunderbolt Bridge").WithDns("Wi-Fi", "192.168.1.1");

        await networkSetup.RunAsync(EmulatedNetworkSetup.ToolPath, ["-setdnsservers", "Thunderbolt Bridge", "127.0.0.1"]);
        await networkSetup.RunAsync(EmulatedNetworkSetup.ToolPath, ["-setdnsservers", "Wi-Fi", "Empty"]);

        Assert.Equal(["127.0.0.1"], networkSetup.DnsOf("Thunderbolt Bridge"));
        Assert.Empty(networkSetup.DnsOf("Wi-Fi"));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            networkSetup.RunAsync(EmulatedNetworkSetup.ToolPath, ["-listnetworkserviceorder"]));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            networkSetup.RunAsync(EmulatedNetworkSetup.ToolPath, ["-getdnsservers", "iPhone USB"]));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            new EmulatedDefaults().RunAsync(EmulatedDefaults.ToolPath, ["delete", "com.google.Chrome"]));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            new EmulatedProfiles().RunAsync(EmulatedProfiles.ToolPath, ["remove", "-all"]));

        var systemctl = new EmulatedSystemctl(255, _ => null);
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            systemctl.RunAsync(EmulatedSystemctl.ToolPath, ["enable", "--now", "parentalcontrol.service"]));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            systemctl.RunAsync(EmulatedSystemctl.ToolPath, ["mask", "parentalcontrol.service"]));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            new EmulatedNft(_ => "flush ruleset").RunAsync(EmulatedNft.ToolPath, ["-f", "rules.nft"]));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            new EmulatedGetent([]).RunAsync(EmulatedGetent.ToolPath, ["group", "sudo"]));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            new EmulatedResolvectl(true).RunAsync(EmulatedResolvectl.ToolPath, ["status"]));

        // A plist that does not exist, the old load command, and a full name with spaces, which
        // dscl prints on a line of its own.
        var launchctl = new EmulatedLaunchctl(_ => null);
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            launchctl.RunAsync(EmulatedLaunchctl.ToolPath, ["bootstrap", "system", "/Library/LaunchDaemons/lab.plist"]));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            launchctl.RunAsync(EmulatedLaunchctl.ToolPath, ["load", "-w", "/Library/LaunchDaemons/lab.plist"]));
        var dscl = new EmulatedDscl(["anna 502"], new Dictionary<string, string> { ["anna"] = "Anna Rossi" });
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            dscl.RunAsync(EmulatedDscl.ToolPath, [".", "-read", "/Users/anna", "RealName"]));
    }

    // The table the protection loads is the one the labs loaded, whatever the port, the
    // comments and the indentation.
    [Theory]
    [InlineData(53)]
    [InlineData(5353)]
    public void Nft_RecognizesOnlyTheLabTable(int port)
    {
        var commented = "# written by the protection\n" + EmulatedNft.LabRuleset(port).Replace("    ", "\t", StringComparison.Ordinal);

        Assert.Equal(port, EmulatedNft.RecognizeRuleset(commented));
        Assert.Null(EmulatedNft.RecognizeRuleset(EmulatedNft.LabRuleset(port).Replace("853", "8853", StringComparison.Ordinal)));
        Assert.Null(EmulatedNft.RecognizeRuleset("table inet parentalcontrol"));
    }

    // The labs write and remove the unit or the plist of their stand-in with install and rm.
    private static void TrackFiles(TranscriptEntry entry, string directory, HashSet<string> files)
    {
        if (entry is not { Format: 2, ExitCode: 0, Arguments.Count: > 0 } ||
            !entry.Arguments[^1].StartsWith(directory, StringComparison.Ordinal))
        {
            return;
        }
        if (entry.Tool == "install")
        {
            files.Add(entry.Arguments[^1]);
        }
        else if (entry.Tool == "rm")
        {
            files.Remove(entry.Arguments[^1]);
        }
    }

    private static void AssertSameText(string expected, string actual, string context)
    {
        var wanted = Transcript.Normalize(expected);
        var got = Transcript.Normalize(actual);
        Assert.True(wanted == got, $"{context}\n--- recorded\n{wanted}\n--- emulated\n{got}");
    }
}
