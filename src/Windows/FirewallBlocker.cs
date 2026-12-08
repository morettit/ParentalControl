using Microsoft.Extensions.Logging;
using System.Net;
using ParentalControl.Networking;

namespace ParentalControl.Windows;

public sealed class FirewallBlocker(ILogger<FirewallBlocker> logger)
{
    private static readonly Action<ILogger, int, Exception?> FirewallRulesCreatedLog =
        LoggerMessage.Define<int>(
            LogLevel.Information,
            new EventId(1, "FirewallRulesCreated"),
            "Created outbound firewall blocks for {Count} resolved IP addresses.");

    private const string RulePrefix = "ParentalControl-";
    private static readonly string StatePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "ParentalControl",
        "firewall-rules.txt");

    public async Task ApplyAsync(IReadOnlyCollection<string> domains)
    {
        await RemoveAsync();

        var addresses = await DomainResolver.ResolveAsync(domains);
        var ruleNames = new List<string>();
        foreach (var address in addresses)
        {
            var name = BuildRuleName(address);
            var arguments = BuildRuleArguments(name, address);
            await ProcessRunner.RunAsync("netsh", arguments);
            ruleNames.Add(name);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
        await File.WriteAllLinesAsync(StatePath, ruleNames);
        FirewallRulesCreatedLog(logger, addresses.Count, null);
    }

    public static async Task RemoveAsync()
    {
        if (File.Exists(StatePath))
        {
            foreach (var name in await File.ReadAllLinesAsync(StatePath))
            {
                if (name.StartsWith(RulePrefix, StringComparison.Ordinal))
                {
                    await TryDeleteRuleAsync(name);
                }
            }

            File.Delete(StatePath);
        }

        await TryDeleteLegacyRulesAsync();
    }

    private static async Task TryDeleteRuleAsync(string name)
    {
        await ProcessRunner.TryRunAsync(
            "netsh",
            $"advfirewall firewall delete rule name=\"{name}\"");
    }

    private static async Task TryDeleteLegacyRulesAsync()
    {
        // Legacy versions had no state file. Delete only rules with this app's exact prefix.
        await ProcessRunner.TryRunAsync(
            "netsh",
            "advfirewall firewall delete rule name=\"ParentalControl-*\"");
    }

    public static string BuildRuleName(IPAddress address)
    {
        return RulePrefix + address.AddressFamily + "-" + address;
    }

    public static string BuildRuleArguments(
        string name,
        IPAddress address)
    {
        return $"advfirewall firewall add rule name=\"{name}\" dir=out " +
               $"action=block remoteip={address} profile=any enable=yes";
    }

    public static IReadOnlyCollection<string> FilterManagedRuleNames(
        IEnumerable<string> names)
    {
        return names
            .Where(name =>
                name.StartsWith(RulePrefix, StringComparison.Ordinal))
            .ToArray();
    }
}
