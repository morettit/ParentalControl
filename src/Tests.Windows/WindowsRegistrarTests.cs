using System.Text;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Windows;

namespace ParentalControl.Tests;

// The contracts of the platform on Windows (M2): the same commands, in the same order, that the
// installation and the removal have always given to sc.exe, schtasks.exe, netsh and PowerShell.
public sealed class WindowsRegistrarTests
{
    private const string Executable = @"C:\Program Files\ParentalControl\ParentalControl.exe";

    [Fact]
    public async Task ServiceRegistrar_CreatesConfiguresAndStartsTheService()
    {
        var commands = new RecordingCommandLine();
        var registrar = new WindowsServiceRegistrar(commands);

        await registrar.RegisterAsync(Executable);
        await registrar.StartAsync();

        Assert.Equal(
            [
                "run sc.exe " + WindowsRegistration.BuildServiceCreateArguments(Executable),
                "run sc.exe " + WindowsRegistration.BuildServiceDescriptionArguments(),
                "run sc.exe " + WindowsRegistration.BuildServiceConfigArguments(),
                "run sc.exe " + WindowsRegistration.BuildServiceFailureArguments(),
                "run sc.exe start \"ParentalControl\""
            ],
            commands.Calls);
    }

    // Removing the service also removes a startup task left by an older version.
    [Fact]
    public async Task ServiceRegistrar_RemovesTheServiceAndAnyStartupTask()
    {
        var commands = new RecordingCommandLine();

        await new WindowsServiceRegistrar(commands).UninstallAsync();

        Assert.Equal(
            [
                "try sc.exe stop \"ParentalControl\"",
                "try sc.exe delete \"ParentalControl\"",
                "try schtasks.exe /End /TN \"ParentalControl Startup\"",
                "try schtasks.exe /Delete /TN \"ParentalControl Startup\" /F"
            ],
            commands.Calls);
    }

    [Fact]
    public async Task TaskRegistrar_CreatesRunsAndRemovesTheTask()
    {
        var commands = new RecordingCommandLine();
        var registrar = new WindowsStartupTaskRegistrar(commands);

        await registrar.RegisterAsync(Executable);
        await registrar.StartAsync();
        await registrar.UninstallAsync();

        Assert.Equal(
            [
                "run schtasks.exe " + WindowsRegistration.BuildTaskCreateArguments(Executable),
                "try schtasks.exe /Run /TN \"ParentalControl Startup\"",
                "try schtasks.exe /End /TN \"ParentalControl Startup\"",
                "try schtasks.exe /Delete /TN \"ParentalControl Startup\" /F"
            ],
            commands.Calls);
    }

    // sc.exe answers 1060 for a service that does not exist, schtasks 1 for a missing task.
    [Theory]
    [InlineData(0, 1, ProtectionInstallation.Service)]
    [InlineData(1060, 0, ProtectionInstallation.Task)]
    [InlineData(1060, 1, ProtectionInstallation.None)]
    public async Task Registrars_FindTheServiceBeforeTheTask(int service, int task, ProtectionInstallation expected)
    {
        var commands = new RecordingCommandLine()
            .Answering("sc.exe query \"ParentalControl\"", service)
            .Answering("schtasks.exe /Query /TN \"ParentalControl Startup\"", task);

        Assert.Equal(expected, await new WindowsServiceRegistrar(commands).GetInstallationAsync());
        Assert.Equal(expected, await new WindowsStartupTaskRegistrar(commands).GetInstallationAsync());
    }

    [Fact]
    public async Task DnsRedirect_OpensTheFirewallThenSendsTheAdaptersToTheFilter()
    {
        var commands = new RecordingCommandLine();
        var tracking = new TrackingOptions { DnsPort = 53, UpstreamDns = "9.9.9.9" };

        await new WindowsDnsRedirect(commands).ApplyAsync(tracking);

        var expected = WindowsRegistration.DnsFirewallRuleNames
            .Select(name => $"try netsh.exe advfirewall firewall delete rule name=\"{name}\"")
            .Concat(WindowsRegistration.BuildDnsFirewallRules(tracking).Select(rule =>
                "run netsh.exe " + WindowsRegistration.BuildDnsFirewallRuleArguments(
                    rule.Name, rule.Direction, rule.Protocol, rule.Endpoints)))
            .Append("run powershell.exe " + WindowsRegistration.BuildConfigureLoopbackDnsScript());
        Assert.Equal(expected, commands.Calls);
    }

    [Fact]
    public async Task DnsRedirect_GivesTheAdaptersBackTheirServersThenClosesTheFirewall()
    {
        var commands = new RecordingCommandLine();

        await new WindowsDnsRedirect(commands).RemoveAsync();

        var expected = WindowsRegistration.DnsFirewallRuleNames
            .Select(name => $"try netsh.exe advfirewall firewall delete rule name=\"{name}\"")
            .Prepend("run powershell.exe " + WindowsRegistration.BuildResetLoopbackDnsScript());
        Assert.Equal(expected, commands.Calls);
    }

    [Fact]
    public void PowerShellArguments_CarryTheScriptUnchanged()
    {
        const string script = "Get-NetAdapter | Where-Object Name -eq 'Wi-Fi \"casa\"'";

        var arguments = WindowsCommandLine.PowerShellArguments(script);

        Assert.StartsWith("-NoProfile -NonInteractive -EncodedCommand ", arguments, StringComparison.Ordinal);
        Assert.Equal(script, Encoding.Unicode.GetString(Convert.FromBase64String(arguments.Split(' ')[^1])));
    }

    // Records each command line as "run tool arguments" or "try tool arguments"; the scripts for
    // PowerShell are recorded decoded.
    private sealed class RecordingCommandLine : IWindowsCommandLine
    {
        private readonly Dictionary<string, int> _exitCodes = new(StringComparer.Ordinal);

        public List<string> Calls { get; } = [];

        public RecordingCommandLine Answering(string commandLine, int exitCode)
        {
            _exitCodes[commandLine] = exitCode;
            return this;
        }

        public Task<string> RunAsync(string tool, string arguments)
        {
            Calls.Add($"run {tool} {Decode(tool, arguments)}");
            return Task.FromResult("");
        }

        public Task TryRunAsync(string tool, string arguments)
        {
            Calls.Add($"try {tool} {Decode(tool, arguments)}");
            return Task.CompletedTask;
        }

        public Task<int> ExitCodeAsync(string tool, string arguments, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_exitCodes.GetValueOrDefault($"{tool} {arguments}", 1));
        }

        private static string Decode(string tool, string arguments)
        {
            return tool == "powershell.exe"
                ? Encoding.Unicode.GetString(Convert.FromBase64String(arguments.Split(' ')[^1]))
                : arguments;
        }
    }
}
