using System.Security.Principal;

namespace ParentalControl.Windows;

public static class WindowsRegistration
{
    public const string ServiceName = "ParentalControl";
    private const string TaskName = "ParentalControl Startup";

    public static async Task<int> InstallServiceAsync()
    {
        if (!IsAdministrator())
        {
            await Console.Error.WriteLineAsync(
                "Run this command in an elevated terminal.");
            return 5;
        }

        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine executable path.");
        executable = await DeployToProtectedDirectoryAsync(executable);
        await ProcessRunner.RunAsync("sc.exe",
            BuildServiceCreateArguments(executable));
        await ProcessRunner.RunAsync("sc.exe",
            BuildServiceDescriptionArguments());
        await ProcessRunner.RunAsync("sc.exe",
            BuildServiceConfigArguments());
        await ProcessRunner.RunAsync("sc.exe",
            BuildServiceFailureArguments());
        await ConfigureLocalDnsFirewallAsync();
        await ConfigureLoopbackDnsAsync();
        await ProcessRunner.RunAsync("sc.exe", $"start \"{ServiceName}\"");
        await VerifyDnsProxyAsync();
        await Console.Out.WriteLineAsync(
            "Windows service installed and started.");
        return 0;
    }

    public static async Task<int> UninstallServiceAsync()
    {
        if (!IsAdministrator())
        {
            await Console.Error.WriteLineAsync(
                "Run this command in an elevated terminal.");
            return 5;
        }

        await TryRunAsync("sc.exe", $"stop \"{ServiceName}\"");
        await TryRunAsync("sc.exe", $"delete \"{ServiceName}\"");
        await TryRunAsync("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F");
        await ResetLoopbackDnsAsync();
        await RemoveLocalDnsFirewallAsync();
        await Console.Out.WriteLineAsync("Windows service removed.");
        return 0;
    }

    public static async Task<int> InstallTaskAsync()
    {
        if (!IsAdministrator())
        {
            await Console.Error.WriteLineAsync(
                "Run this command in an elevated terminal.");
            return 5;
        }

        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine executable path.");
        executable = await DeployToProtectedDirectoryAsync(executable);
        await ProcessRunner.RunAsync("schtasks.exe",
            BuildTaskCreateArguments(executable));
        await ConfigureLocalDnsFirewallAsync();
        await ConfigureLoopbackDnsAsync();
        await TryRunAsync("schtasks.exe", $"/Run /TN \"{TaskName}\"");
        await VerifyDnsProxyAsync();
        await Console.Out.WriteLineAsync("Startup task installed.");
        return 0;
    }

    public static async Task<int> UninstallTaskAsync()
    {
        if (!IsAdministrator())
        {
            await Console.Error.WriteLineAsync(
                "Run this command in an elevated terminal.");
            return 5;
        }

        await TryRunAsync("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F");
        await ResetLoopbackDnsAsync();
        await RemoveLocalDnsFirewallAsync();
        await Console.Out.WriteLineAsync("Startup task removed.");
        return 0;
    }

    private static async Task ConfigureLocalDnsFirewallAsync()
    {
        await TryRunAsync("netsh.exe",
            "advfirewall firewall delete rule name=\"ParentalControl-DNS-Inbound-UDP\"");
        await TryRunAsync("netsh.exe",
            "advfirewall firewall delete rule name=\"ParentalControl-DNS-Inbound-TCP\"");
        await TryRunAsync("netsh.exe",
            "advfirewall firewall delete rule name=\"ParentalControl-DNS-Outbound\"");
        await TryRunAsync("netsh.exe",
            "advfirewall firewall delete rule name=\"ParentalControl-DNS-Outbound-TCP\"");

        await ProcessRunner.RunAsync("netsh.exe",
            BuildDnsFirewallRuleArguments(
                "ParentalControl-DNS-Inbound-UDP",
                "in",
                "UDP",
                "localip=127.0.0.1 localport=53 remoteip=127.0.0.1"));
        await ProcessRunner.RunAsync("netsh.exe",
            BuildDnsFirewallRuleArguments(
                "ParentalControl-DNS-Inbound-TCP",
                "in",
                "TCP",
                "localip=127.0.0.1 localport=53 remoteip=127.0.0.1"));
        await ProcessRunner.RunAsync("netsh.exe",
            BuildDnsFirewallRuleArguments(
                "ParentalControl-DNS-Outbound",
                "out",
                "UDP",
                "remoteip=1.1.1.1 remoteport=53"));
        await ProcessRunner.RunAsync("netsh.exe",
            BuildDnsFirewallRuleArguments(
                "ParentalControl-DNS-Outbound-TCP",
                "out",
                "TCP",
                "remoteip=1.1.1.1 remoteport=53"));
    }

    private static async Task RemoveLocalDnsFirewallAsync()
    {
        foreach (var name in new[]
        {
            "ParentalControl-DNS-Inbound-UDP",
            "ParentalControl-DNS-Inbound-TCP",
            "ParentalControl-DNS-Outbound",
            "ParentalControl-DNS-Outbound-TCP"
        })
        {
            await TryRunAsync("netsh.exe",
                $"advfirewall firewall delete rule name=\"{name}\"");
        }
    }

    private static async Task ConfigureLoopbackDnsAsync()
    {
        await RunPowerShellAsync(BuildConfigureLoopbackDnsScript());
    }

    private static async Task ResetLoopbackDnsAsync()
    {
        await RunPowerShellAsync(BuildResetLoopbackDnsScript());
    }

    private static async Task VerifyDnsProxyAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(2));
        await RunPowerShellAsync(BuildVerifyDnsProxyScript());
    }

    private static async Task RunPowerShellAsync(string script)
    {
        var bytes = System.Text.Encoding.Unicode.GetBytes(script);
        var encoded = Convert.ToBase64String(bytes);
        await ProcessRunner.RunAsync(
            "powershell.exe",
            $"-NoProfile -NonInteractive -EncodedCommand {encoded}");
    }

    public static async Task<string> DeployToProtectedDirectoryAsync(
        string executablePath)
    {
        var sourceDirectory = Path.GetFullPath(
            Path.GetDirectoryName(executablePath)
            ?? AppContext.BaseDirectory);
        var programFiles = Environment.GetFolderPath(
            Environment.SpecialFolder.ProgramFiles);
        var destinationDirectory = Path.Combine(
            programFiles,
            "ParentalControl");
        Directory.CreateDirectory(destinationDirectory);

        await Task.Run(() =>
        {
            foreach (var sourceFile in Directory.GetFiles(
                         sourceDirectory,
                         "*",
                         SearchOption.AllDirectories))
            {
                var relativePath = Path.GetRelativePath(
                    sourceDirectory,
                    sourceFile);
                var destinationFile = Path.Combine(
                    destinationDirectory,
                    relativePath);
                Directory.CreateDirectory(
                    Path.GetDirectoryName(destinationFile)!);
                File.Copy(sourceFile, destinationFile, overwrite: true);
            }
        });

        var protectedExecutable = Path.Combine(
            destinationDirectory,
            Path.GetFileName(executablePath));
        if (!File.Exists(protectedExecutable))
        {
            throw new InvalidOperationException(
                "Protected executable deployment failed.");
        }

        var protectedAppSettings = Path.Combine(
            destinationDirectory,
            "appsettings.json");
        if (!File.Exists(protectedAppSettings))
        {
            using var stream = typeof(WindowsRegistration).Assembly
                .GetManifestResourceStream("ParentalControl.appsettings.json");
            if (stream is null)
            {
                throw new InvalidOperationException(
                    "The embedded appsettings.json resource is missing.");
            }
            using var output = File.Create(protectedAppSettings);
            await stream.CopyToAsync(output);
        }

        await ProcessRunner.TryRunAsync(
            "icacls.exe",
            BuildAclArguments(destinationDirectory));
        return protectedExecutable;
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity)
            .IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static async Task TryRunAsync(string fileName, string arguments)
    {
        try
        {
            await ProcessRunner.RunAsync(fileName, arguments);
        }
        catch (InvalidOperationException)
        {
            // The resource may already be absent.
        }
    }

    public static string BuildServiceCreateArguments(string executable)
    {
        return $"create \"{ServiceName}\" binPath= \"\\\"{executable}\\\" --run\" start= auto";
    }

    public static string BuildServiceDescriptionArguments()
    {
        return $"description \"{ServiceName}\" \"Parental internet protection\"";
    }

    public static string BuildServiceConfigArguments()
    {
        return $"config \"{ServiceName}\" start= delayed-auto";
    }

    public static string BuildServiceFailureArguments()
    {
        return $"failure \"{ServiceName}\" reset= 86400 actions= restart/5000/restart/5000/restart/5000";
    }

    public static string BuildTaskCreateArguments(string executable)
    {
        return $"/Create /TN \"{TaskName}\" /SC ONSTART /RU SYSTEM /RL HIGHEST " +
               $"/TR \"\\\"{executable}\\\" --run\" /F";
    }

    public static string BuildDnsFirewallRuleArguments(
        string name,
        string direction,
        string protocol,
        string endpoints)
    {
        return $"advfirewall firewall add rule name=\"{name}\" dir={direction} " +
               $"action=allow protocol={protocol} {endpoints} profile=any enable=yes";
    }

    public static string BuildConfigureLoopbackDnsScript()
    {
        return "Get-NetAdapter -Physical -ErrorAction SilentlyContinue " +
               "| Where-Object Status -eq 'Up' " +
               "| Set-DnsClientServerAddress -ServerAddresses '127.0.0.1'";
    }

    public static string BuildResetLoopbackDnsScript()
    {
        return "Get-NetAdapter -Physical -ErrorAction SilentlyContinue " +
               "| Where-Object Status -eq 'Up' " +
               "| Set-DnsClientServerAddress -ResetServerAddresses";
    }

    public static string BuildVerifyDnsProxyScript()
    {
        return "$tcp = Get-NetTCPConnection -State Listen -LocalAddress 127.0.0.1 " +
               "-LocalPort 53 -ErrorAction SilentlyContinue; " +
               "$udp = Get-NetUDPEndpoint -LocalAddress 127.0.0.1 " +
               "-LocalPort 53 -ErrorAction SilentlyContinue; " +
               "if (!$tcp -or !$udp) { exit 1 }";
    }

    public static string BuildAclArguments(string destinationDirectory)
    {
        return $"\"{destinationDirectory}\" /inheritance:r " +
               "/grant:r *S-1-5-18:(OI)(CI)(F) " +
               "*S-1-5-32-544:(OI)(CI)(F) " +
               "*S-1-5-32-545:(OI)(CI)(RX)";
    }
}
