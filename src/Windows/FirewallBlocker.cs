using System.Runtime.Versioning;
using ParentalControl.Management;

namespace ParentalControl.Windows;

// IP-based firewall blocking was abandoned because shared CDN addresses also blocked
// unrelated sites. This class only removes the rules created by older versions.
[SupportedOSPlatform("windows")]
public static class FirewallBlocker
{
    private const string RulePrefix = "ParentalControl-";
    private static readonly string StatePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "ParentalControl",
        "firewall-rules.txt");

    public static async Task RemoveAsync()
    {
        if (File.Exists(StatePath))
        {
            foreach (var name in FilterManagedRuleNames(
                         await File.ReadAllLinesAsync(StatePath)))
            {
                await ProcessRunner.TryRunAsync(
                    "netsh.exe",
                    $"advfirewall firewall delete rule name=\"{name}\"");
            }

            File.Delete(StatePath);
        }

        // Legacy versions had no state file. Delete only rules with this app's exact prefix.
        await ProcessRunner.TryRunAsync(
            "netsh.exe",
            "advfirewall firewall delete rule name=\"ParentalControl-*\"");
    }

    public static IReadOnlyCollection<string> FilterManagedRuleNames(
        IEnumerable<string> names)
    {
        return names
            .Where(name =>
                name.StartsWith(RulePrefix, StringComparison.Ordinal) &&
                !name.Contains('"'))
            .ToArray();
    }
}
