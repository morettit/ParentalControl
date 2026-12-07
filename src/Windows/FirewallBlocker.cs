using Microsoft.Extensions.Logging;

using ParentalControl.Networking;

namespace ParentalControl.Windows;

public sealed class FirewallBlocker(ILogger<FirewallBlocker> logger)
{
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
            var name = RulePrefix + address.AddressFamily + "-" + address;
            var arguments =
                $"advfirewall firewall add rule name=\"{name}\" dir=out " +
                $"action=block remoteip={address} profile=any enable=yes";
            await ProcessRunner.RunAsync("netsh", arguments);
            ruleNames.Add(name);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
        await File.WriteAllLinesAsync(StatePath, ruleNames);
        logger.LogInformation("Created outbound firewall blocks for {Count} resolved IP addresses.",
            addresses.Count);
    }

    public async Task RemoveAsync()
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
}
