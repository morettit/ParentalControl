using System.Globalization;
using System.Text.RegularExpressions;
using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// nft as the labs recorded it (M28): loading the table of the protection from a file, listing it
// in the spelling of nft and deleting it. Listing or deleting a missing table fails and marks the
// name under the command.
internal sealed partial class EmulatedNft(Func<string, string> readFile) : IToolEmulator
{
    public const string ToolPath = "/usr/sbin/nft";
    public const string Table = "parentalcontrol";

    private int? _loadedPort;

    public string FileName => ToolPath;

    public bool HasTable => _loadedPort is not null;

    // The table that the labs loaded (packaging/linux/lab/f0_nftables.sh): every DNS query of a
    // process that does not run as root goes to the port of the filter, and DNS over TLS or QUIC
    // on port 853 is refused.
    public static string LabRuleset(int port)
    {
        return $$"""
            table inet {{Table}}
            delete table inet {{Table}}
            table inet {{Table}} {
                chain redirect_dns {
                    type nat hook output priority -100; policy accept;
                    meta skuid 0 return
                    meta l4proto { tcp, udp } th dport 53 redirect to :{{port}}
                }
                chain refuse_encrypted_dns {
                    type filter hook output priority filter; policy accept;
                    meta skuid 0 return
                    meta l4proto tcp th dport 853 reject with tcp reset
                    meta l4proto udp th dport 853 reject
                }
            }
            """;
    }

    // The same table as `nft list table` prints it, with its own spelling of the rules: nftables
    // 1.0.9 and later, which the labs recorded, list the priority -100 as dstnat.
    public static string ListedTable(int port)
    {
        return "table inet parentalcontrol {\n" +
               "\tchain redirect_dns {\n" +
               "\t\ttype nat hook output priority dstnat; policy accept;\n" +
               "\t\tmeta skuid 0 return\n" +
               $"\t\tmeta l4proto {{ tcp, udp }} th dport 53 redirect to :{port}\n" +
               "\t}\n" +
               "\n" +
               "\tchain refuse_encrypted_dns {\n" +
               "\t\ttype filter hook output priority filter; policy accept;\n" +
               "\t\tmeta skuid 0 return\n" +
               "\t\ttcp dport 853 reject with tcp reset\n" +
               "\t\tudp dport 853 reject\n" +
               "\t}\n" +
               "}";
    }

    // The port of a file that holds the lab table, comments and indentation aside; null for any
    // other ruleset, which the labs never loaded.
    public static int? RecognizeRuleset(string ruleset)
    {
        var port = RedirectPort().Match(ruleset);
        if (!port.Success)
        {
            return null;
        }
        var value = int.Parse(port.Groups[1].Value, CultureInfo.InvariantCulture);
        return Canonical(ruleset) == Canonical(LabRuleset(value)) ? value : null;
    }

    public bool Supports(IReadOnlyList<string> arguments)
    {
        return arguments is ["-f", _]
            or ["list", "table", "inet", Table]
            or ["delete", "table", "inet", Table];
    }

    public IReadOnlyList<string> SplitRecorded(string arguments)
    {
        return arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        if (!Supports(arguments))
        {
            throw ToolEmulator.NotRecorded("nft", arguments);
        }

        switch (arguments)
        {
            case ["-f", var file]:
                _loadedPort = RecognizeRuleset(readFile(file)) ?? throw ToolEmulator.NotRecorded("nft", arguments);
                return Task.FromResult(new CommandResult(0, "", ""));
            case ["list", ..]:
                return Task.FromResult(_loadedPort is { } port
                    ? ToolEmulator.Printed(ListedTable(port))
                    : Missing("list"));
            default:
                if (_loadedPort is null)
                {
                    return Task.FromResult(Missing("delete"));
                }
                _loadedPort = null;
                return Task.FromResult(new CommandResult(0, "", ""));
        }
    }

    // nft repeats the command and underlines the table name.
    private static CommandResult Missing(string verb)
    {
        var command = $"{verb} table inet {Table}";
        var prefix = verb == "delete" ? "Error: Could not process rule: " : "Error: ";
        return ToolEmulator.Failed(
            $"{prefix}No such file or directory\n{command}\n{new string(' ', command.Length - Table.Length)}{new string('^', Table.Length)}",
            1);
    }

    private static string Canonical(string ruleset)
    {
        return string.Join('\n', ruleset
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Select(line => Comment().Replace(line, "").Trim())
            .Where(line => line.Length > 0)
            .Select(line => Spaces().Replace(line, " ")));
    }

    [GeneratedRegex(@"redirect to :(\d+)")]
    private static partial Regex RedirectPort();

    [GeneratedRegex("#.*$")]
    private static partial Regex Comment();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
