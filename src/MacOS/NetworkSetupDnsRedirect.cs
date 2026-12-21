using System.Net;
using System.Text.Json;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;

namespace ParentalControl.MacOS;

// Every network service of macOS asks the local filter for its names (M15). The servers a service
// had are kept before it changes, so that the removal puts them back; a service without servers of
// its own gets those of DHCP back. Disabled services change too, so that they already ask the
// filter when they are turned on. The setting survives a restart of the computer; the service
// checks it every minute, for a new service such as an iPhone or a USB adapter (DnsRedirectWorker).
public sealed class NetworkSetupDnsRedirect(ICommandRunner commands, string stateDirectory) : ISystemDnsRedirect
{
    public const string NetworkSetup = "/usr/sbin/networksetup";
    public const string StateFileName = "dns-servers.json";
    public const string Filter = "127.0.0.1";

    // networksetup sends the queries to port 53 of the servers it is given.
    public const int FilterPort = 53;

    private const string NoServers = "There aren't any DNS Servers set on ";
    private const string DisabledNote = "(Please note: ";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public string StatePath => Path.Combine(stateDirectory, StateFileName);

    public async Task ApplyAsync(TrackingOptions tracking, CancellationToken cancellationToken = default)
    {
        if (tracking.DnsPort != FilterPort)
        {
            throw new InvalidOperationException(
                $"On macOS the filter must listen on port {FilterPort}, where the network services send the queries, not on {tracking.DnsPort}.");
        }

        var previous = ReadState();
        foreach (var service in await ListServicesAsync(cancellationToken))
        {
            var servers = await GetServersAsync(service, cancellationToken);
            var redirected = servers is [Filter];
            if (!previous.ContainsKey(service))
            {
                // Kept before the change. A service that already asks the filter, left so by an
                // earlier installation, gets the servers of DHCP back.
                previous[service] = redirected ? [] : [.. servers];
                WriteState(previous);
            }
            if (!redirected)
            {
                await RunAsync(["-setdnsservers", service, Filter], cancellationToken);
            }
        }
    }

    // Every service that asks the filter gets back the servers it had, or those of DHCP when they
    // were not kept. A service that fails stays in the state, to be tried again.
    public async Task RemoveAsync(CancellationToken cancellationToken = default)
    {
        var previous = ReadState();
        var failed = new List<string>();
        foreach (var service in await ListServicesAsync(cancellationToken))
        {
            var kept = previous.TryGetValue(service, out var servers);
            if (!kept && await GetServersAsync(service, cancellationToken) is not [Filter])
            {
                continue;
            }

            servers = kept ? servers! : [];
            var result = await commands.RunAsync(
                NetworkSetup,
                ["-setdnsservers", service, .. servers.Count == 0 ? ["Empty"] : servers],
                cancellationToken);
            if (result.ExitCode == 0)
            {
                previous.Remove(service);
            }
            else
            {
                failed.Add(service);
            }
        }

        // The services that no longer exist have nothing to give back.
        foreach (var service in previous.Keys.Except(failed).ToArray())
        {
            previous.Remove(service);
        }
        WriteState(previous);
        if (failed.Count > 0)
        {
            throw new InvalidOperationException(
                $"networksetup could not give back the DNS servers of {string.Join(", ", failed)}.");
        }
    }

    public static IReadOnlyList<string> ParseServices(string listing)
    {
        // The first line is the legend of the asterisk, which marks the disabled services.
        return listing
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Skip(1)
            .Select(line => line.StartsWith('*') ? line[1..] : line)
            .Where(line => line.Length > 0)
            .ToArray();
    }

    // "There aren't any DNS Servers set on Wi-Fi." means the servers come from DHCP. For a disabled
    // service the output starts with "(Please note: <service> is currently disabled)".
    public static IReadOnlyList<string> ParseServers(string output)
    {
        var lines = output
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith(DisabledNote, StringComparison.Ordinal))
            .ToArray();
        return lines.Any(line => line.StartsWith(NoServers, StringComparison.Ordinal))
            ? []
            : lines.Where(line => IPAddress.TryParse(line, out _)).ToArray();
    }

    private async Task<IReadOnlyList<string>> ListServicesAsync(CancellationToken cancellationToken)
    {
        return ParseServices((await RunAsync(["-listallnetworkservices"], cancellationToken)).StandardOutput);
    }

    private async Task<IReadOnlyList<string>> GetServersAsync(string service, CancellationToken cancellationToken)
    {
        return ParseServers((await RunAsync(["-getdnsservers", service], cancellationToken)).StandardOutput);
    }

    private async Task<CommandResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var result = await commands.RunAsync(NetworkSetup, arguments, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"networksetup {string.Join(' ', arguments)} exited with code {result.ExitCode}: {result.StandardError.Trim()}");
        }
        return result;
    }

    private Dictionary<string, List<string>> ReadState()
    {
        try
        {
            return File.Exists(StatePath)
                ? JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(StatePath))
                  ?? new Dictionary<string, List<string>>(StringComparer.Ordinal)
                : new Dictionary<string, List<string>>(StringComparer.Ordinal);
        }
        catch (JsonException ex)
        {
            throw new IOException($"{StatePath} cannot be read.", ex);
        }
    }

    private void WriteState(Dictionary<string, List<string>> previous)
    {
        if (previous.Count == 0)
        {
            if (File.Exists(StatePath))
            {
                File.Delete(StatePath);
            }
            return;
        }
        Directory.CreateDirectory(stateDirectory);
        File.WriteAllText(StatePath, JsonSerializer.Serialize(previous, Indented));
    }
}
