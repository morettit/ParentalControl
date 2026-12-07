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
            Console.Error.WriteLine("Run this command in an elevated terminal.");
            return 5;
        }

        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine executable path.");
        executable = await DeployToProtectedDirectoryAsync(executable);
        await ProcessRunner.RunAsync("sc.exe",
            $"create \"{ServiceName}\" binPath= \"\\\"{executable}\\\" --run\" start= auto");
        await ProcessRunner.RunAsync("sc.exe",
            $"description \"{ServiceName}\" \"Parental internet protection\"");
        await ProcessRunner.RunAsync("sc.exe",
            $"config \"{ServiceName}\" start= delayed-auto");
        await ProcessRunner.RunAsync("sc.exe",
            $"failure \"{ServiceName}\" reset= 86400 actions= restart/5000/restart/5000/restart/5000");
        await ConfigureLocalDnsFirewallAsync();
        await ConfigureLoopbackDnsAsync();
        await ProcessRunner.RunAsync("sc.exe", $"start \"{ServiceName}\"");
        await VerifyDnsProxyAsync();
        Console.WriteLine("Windows service installed and started.");
        return 0;
    }

    public static async Task<int> UninstallServiceAsync()
    {
        if (!IsAdministrator())
        {
            Console.Error.WriteLine("Run this command in an elevated terminal.");
            return 5;
        }

        await TryRunAsync("sc.exe", $"stop \"{ServiceName}\"");
        await TryRunAsync("sc.exe", $"delete \"{ServiceName}\"");
        await TryRunAsync("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F");
        await ResetLoopbackDnsAsync();
        await RemoveLocalDnsFirewallAsync();
        Console.WriteLine("Windows service removed.");
        return 0;
    }

    public static async Task<int> InstallTaskAsync()
    {
        if (!IsAdministrator())
        {
            Console.Error.WriteLine("Run this command in an elevated terminal.");
            return 5;
        }

        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine executable path.");
        executable = await DeployToProtectedDirectoryAsync(executable);
        await ProcessRunner.RunAsync("schtasks.exe",
            $"/Create /TN \"{TaskName}\" /SC ONSTART /RU SYSTEM /RL HIGHEST " +
            $"/TR \"\\\"{executable}\\\" --run\" /F");
        await ConfigureLocalDnsFirewallAsync();
        await ConfigureLoopbackDnsAsync();
        await TryRunAsync("schtasks.exe", $"/Run /TN \"{TaskName}\"");
        await VerifyDnsProxyAsync();
        Console.WriteLine("Startup task installed.");
        return 0;
    }

    public static async Task<int> UninstallTaskAsync()
    {
        if (!IsAdministrator())
        {
            Console.Error.WriteLine("Run this command in an elevated terminal.");
            return 5;
        }

        await TryRunAsync("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F");
        await ResetLoopbackDnsAsync();
        await RemoveLocalDnsFirewallAsync();
        Console.WriteLine("Startup task removed.");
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
            "advfirewall firewall add rule name=\"ParentalControl-DNS-Inbound-UDP\" " +
            "dir=in action=allow protocol=UDP localip=127.0.0.1 localport=53 " +
            "remoteip=127.0.0.1 profile=any enable=yes");
        await ProcessRunner.RunAsync("netsh.exe",
            "advfirewall firewall add rule name=\"ParentalControl-DNS-Inbound-TCP\" " +
            "dir=in action=allow protocol=TCP localip=127.0.0.1 localport=53 " +
            "remoteip=127.0.0.1 profile=any enable=yes");
        await ProcessRunner.RunAsync("netsh.exe",
            "advfirewall firewall add rule name=\"ParentalControl-DNS-Outbound\" " +
            "dir=out action=allow protocol=UDP remoteip=1.1.1.1 remoteport=53 " +
            "profile=any enable=yes");
        await ProcessRunner.RunAsync("netsh.exe",
            "advfirewall firewall add rule name=\"ParentalControl-DNS-Outbound-TCP\" " +
            "dir=out action=allow protocol=TCP remoteip=1.1.1.1 remoteport=53 " +
            "profile=any enable=yes");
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
        const string script =
            "Get-NetAdapter -Physical -ErrorAction SilentlyContinue " +
            "| Where-Object Status -eq 'Up' " +
            "| Set-DnsClientServerAddress -ServerAddresses '127.0.0.1'";
        await RunPowerShellAsync(script);
    }

    private static async Task ResetLoopbackDnsAsync()
    {
        const string script =
            "Get-NetAdapter -Physical -ErrorAction SilentlyContinue " +
            "| Where-Object Status -eq 'Up' " +
            "| Set-DnsClientServerAddress -ResetServerAddresses";
        await RunPowerShellAsync(script);
    }

    private static async Task VerifyDnsProxyAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(2));
        const string script =
            "$tcp = Get-NetTCPConnection -State Listen -LocalAddress 127.0.0.1 " +
            "-LocalPort 53 -ErrorAction SilentlyContinue; " +
            "$udp = Get-NetUDPEndpoint -LocalAddress 127.0.0.1 " +
            "-LocalPort 53 -ErrorAction SilentlyContinue; " +
            "if (!$tcp -or !$udp) { exit 1 }";
        await RunPowerShellAsync(script);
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
            $"\"{destinationDirectory}\" /inheritance:r " +
            "/grant:r *S-1-5-18:(OI)(CI)(F) " +
            "*S-1-5-32-544:(OI)(CI)(F) " +
            "*S-1-5-32-545:(OI)(CI)(RX)");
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
}
