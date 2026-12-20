using System.Runtime.Versioning;
using ParentalControl.Configuration;
using ParentalControl.Platform;

namespace ParentalControl.Windows;

// The physical network adapters that are up ask 127.0.0.1 for names, and the firewall lets the
// filter receive the queries and reach its upstream server. Removing gives the adapters back the
// servers of their network.
[SupportedOSPlatform("windows")]
public sealed class WindowsDnsRedirect(IWindowsCommandLine commands) : ISystemDnsRedirect
{
    public WindowsDnsRedirect() : this(WindowsCommandLine.Instance)
    {
    }

    public async Task ApplyAsync(TrackingOptions tracking, CancellationToken cancellationToken = default)
    {
        await RemoveFirewallRulesAsync();
        foreach (var rule in WindowsRegistration.BuildDnsFirewallRules(tracking))
        {
            await commands.RunAsync("netsh.exe", WindowsRegistration.BuildDnsFirewallRuleArguments(
                rule.Name,
                rule.Direction,
                rule.Protocol,
                rule.Endpoints));
        }
        await commands.RunAsync(
            "powershell.exe",
            WindowsCommandLine.PowerShellArguments(WindowsRegistration.BuildConfigureLoopbackDnsScript()));
    }

    public async Task RemoveAsync(CancellationToken cancellationToken = default)
    {
        await commands.RunAsync(
            "powershell.exe",
            WindowsCommandLine.PowerShellArguments(WindowsRegistration.BuildResetLoopbackDnsScript()));
        await RemoveFirewallRulesAsync();
    }

    private async Task RemoveFirewallRulesAsync()
    {
        foreach (var name in WindowsRegistration.DnsFirewallRuleNames)
        {
            await commands.TryRunAsync("netsh.exe", $"advfirewall firewall delete rule name=\"{name}\"");
        }
    }
}
