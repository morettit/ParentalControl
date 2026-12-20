using System.Net;
using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// networksetup of macOS, answering as on the runners where the labs recorded it
// (Transcripts/macos/*/dns.txt and sonda.txt): the network services in their order, the disabled
// ones marked by '*' and noted on every DNS command, and the DNS servers of each service.
internal sealed class EmulatedNetworkSetup : IToolEmulator
{
    public const string ToolPath = "/usr/sbin/networksetup";
    private const string Legend = "An asterisk (*) denotes that a network service is disabled.";

    private static readonly HashSet<string> Commands =
    [
        "-listallnetworkservices",
        "-createnetworkservice",
        "-setnetworkserviceenabled",
        "-getdnsservers",
        "-setdnsservers"
    ];

    private readonly List<NetworkService> _services = [];

    // The services in their order; a name starting with '*' is a disabled service.
    public EmulatedNetworkSetup(params string[] services)
    {
        foreach (var service in services)
        {
            var disabled = service.StartsWith('*');
            _services.Add(new NetworkService(disabled ? service[1..] : service, !disabled));
        }
    }

    public string FileName => ToolPath;

    // The machine as the first service listing of a transcript shows it, without DNS servers;
    // without a listing, a machine without services.
    public static EmulatedNetworkSetup FromFirstListing(IEnumerable<TranscriptEntry> entries)
    {
        var listing = entries.FirstOrDefault(entry =>
            entry.Tool == "networksetup" && entry.Arguments is ["-listallnetworkservices"]);
        return listing is null
            ? new EmulatedNetworkSetup()
            : new EmulatedNetworkSetup(Transcript.Normalize(listing.Output).Split('\n').Skip(1).ToArray());
    }

    public EmulatedNetworkSetup WithDns(string service, params string[] servers)
    {
        Find(service).Servers = [.. servers];
        return this;
    }

    public IReadOnlyList<string> DnsOf(string service)
    {
        return Find(service).Servers;
    }

    public IReadOnlyList<string> Services => _services.Select(service => service.Name).ToArray();

    public bool Supports(IReadOnlyList<string> arguments)
    {
        return arguments.Count > 0 && Commands.Contains(arguments[0]) &&
               (arguments[0] == "-listallnetworkservices" || arguments.Count > 1);
    }

    // Service names may hold spaces and quotes. They end the line, except before the state of
    // -setnetworkserviceenabled, the hardware port of -createnetworkservice and the servers of
    // -setdnsservers.
    public IReadOnlyList<string> SplitRecorded(string arguments)
    {
        var words = arguments.Split(' ');
        if (words.Length == 1)
        {
            return words;
        }

        var trailing = words[0] switch
        {
            "-setnetworkserviceenabled" or "-createnetworkservice" => 1,
            "-setdnsservers" => words.Skip(2).Reverse().TakeWhile(IsServerArgument).Count(),
            _ => 0
        };
        return [words[0], string.Join(' ', words[1..^trailing]), .. words[^trailing..]];
    }

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        Assert.Equal(ToolPath, fileName);
        if (!Supports(arguments))
        {
            throw ToolEmulator.NotRecorded("networksetup", arguments);
        }

        var result = arguments[0] switch
        {
            "-listallnetworkservices" => ToolEmulator.Printed(string.Join(
                '\n',
                [Legend, .. _services.Select(service => (service.Enabled ? "" : "*") + service.Name)])),
            "-createnetworkservice" => Create(arguments[1]),
            "-setnetworkserviceenabled" => SetEnabled(Find(arguments[1]), arguments[2]),
            "-getdnsservers" => GetDns(Find(arguments[1])),
            _ => SetDns(Find(arguments[1]), arguments.Skip(2).ToArray())
        };
        return Task.FromResult(result);
    }

    private static bool IsServerArgument(string word)
    {
        return word == "Empty" || IPAddress.TryParse(word, out _);
    }

    // The note that every DNS command prints for a disabled service.
    private static string Note(NetworkService service)
    {
        return service.Enabled ? "" : $"(Please note: {service.Name} is currently disabled)";
    }

    private CommandResult Create(string name)
    {
        _services.Add(new NetworkService(name, true));
        return ToolEmulator.Printed("");
    }

    private static CommandResult SetEnabled(NetworkService service, string state)
    {
        service.Enabled = state switch
        {
            "on" => true,
            "off" => false,
            _ => throw ToolEmulator.NotRecorded("networksetup", ["-setnetworkserviceenabled", service.Name, state])
        };
        return ToolEmulator.Printed("");
    }

    private static CommandResult GetDns(NetworkService service)
    {
        var servers = service.Servers.Count == 0
            ? $"There aren't any DNS Servers set on {service.Name}."
            : string.Join('\n', service.Servers);
        return ToolEmulator.Printed(service.Enabled ? servers : Note(service) + "\n" + servers);
    }

    // "Empty" removes the servers, as networksetup(8) documents.
    private static CommandResult SetDns(NetworkService service, IReadOnlyList<string> servers)
    {
        if (servers.Count == 0 || !servers.All(IsServerArgument))
        {
            throw ToolEmulator.NotRecorded("networksetup", ["-setdnsservers", service.Name, .. servers]);
        }
        service.Servers = servers is ["Empty"] ? [] : [.. servers];
        return ToolEmulator.Printed(Note(service));
    }

    private NetworkService Find(string name)
    {
        return _services.SingleOrDefault(service => service.Name == name)
               ?? throw ToolEmulator.NotRecorded("networksetup", ["(unknown service)", name]);
    }

    private sealed class NetworkService(string name, bool enabled)
    {
        public string Name { get; } = name;

        public bool Enabled { get; set; } = enabled;

        public List<string> Servers { get; set; } = [];
    }
}
