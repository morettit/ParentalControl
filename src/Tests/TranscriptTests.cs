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
        ["browser"] = 10
    };

    // The lab table as nft lists it, with its own spelling of the rules that were loaded.
    private const string ListedTable =
        "table inet parentalcontrol {\n" +
        "\tchain redirect_dns {\n" +
        "\t\ttype nat hook output priority dstnat; policy accept;\n" +
        "\t\tmeta skuid 0 return\n" +
        "\t\tmeta l4proto { tcp, udp } th dport 53 redirect to :5353\n" +
        "\t}\n" +
        "\n" +
        "\tchain refuse_encrypted_dns {\n" +
        "\t\ttype filter hook output priority filter; policy accept;\n" +
        "\t\tmeta skuid 0 return\n" +
        "\t\ttcp dport 853 reject with tcp reset\n" +
        "\t\tudp dport 853 reject\n" +
        "\t}\n" +
        "}";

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

    // From the state the transcript starts in, every recorded use of networksetup, defaults and
    // profiles gets the same output, errors and exit code from the emulator.
    [Theory]
    [MemberData(nameof(MacRecordings))]
    public async Task MacTools_AnswerLikeTheRecordings(string machine, string scenario)
    {
        var entries = Transcript.Load("macos", machine, scenario);
        var emulators = new Dictionary<string, IToolEmulator>(StringComparer.Ordinal)
        {
            ["networksetup"] = EmulatedNetworkSetup.FromFirstListing(entries),
            ["defaults"] = new EmulatedDefaults(),
            ["profiles"] = new EmulatedProfiles()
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

    // Debian, Fedora, Ubuntu and the WSL kernel print the loaded table alike: the protection of
    // Linux can check its table by text.
    [Theory]
    [MemberData(nameof(LinuxRecordings))]
    public void Nftables_ListsTheLabTableAlikeOnEveryDistribution(string machine)
    {
        var listing = Assert.Single(
            Transcript.Load("linux", machine, "nftables"),
            entry => entry.Words.SequenceEqual(["nft", "list", "table", "inet", "parentalcontrol"]));

        AssertSameText(ListedTable, listing.Output, machine);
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
    }

    private static void AssertSameText(string expected, string actual, string context)
    {
        var wanted = Transcript.Normalize(expected);
        var got = Transcript.Normalize(actual);
        Assert.True(wanted == got, $"{context}\n--- recorded\n{wanted}\n--- emulated\n{got}");
    }
}
