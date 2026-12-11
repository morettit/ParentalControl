using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Management;

namespace ParentalControl.Windows;

public static class WindowsRegistration
{
    public const string ServiceName = InstallationPaths.ServiceName;
    private const string TaskName = InstallationPaths.TaskName;
    private static readonly string[] DnsFirewallRuleNames =
    [
        "ParentalControl-DNS-Inbound-UDP",
        "ParentalControl-DNS-Inbound-TCP",
        "ParentalControl-DNS-Outbound",
        "ParentalControl-DNS-Outbound-TCP"
    ];

    public sealed record DnsFirewallRule(
        string Name,
        string Direction,
        string Protocol,
        string Endpoints);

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
        await ConfigureLocalDnsFirewallAsync(LoadTrackingOptions(executable));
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

        await ProcessRunner.TryRunAsync("sc.exe", $"stop \"{ServiceName}\"");
        await ProcessRunner.TryRunAsync("sc.exe", $"delete \"{ServiceName}\"");
        await ProcessRunner.TryRunAsync("schtasks.exe", $"/End /TN \"{TaskName}\"");
        await ProcessRunner.TryRunAsync("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F");
        WaitForProtectionToExit();
        await ResetLoopbackDnsAsync();
        await RemoveLocalDnsFirewallAsync();
        await RemoveBrowserPoliciesAsync();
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
        await ConfigureLocalDnsFirewallAsync(LoadTrackingOptions(executable));
        await ConfigureLoopbackDnsAsync();
        await ProcessRunner.TryRunAsync("schtasks.exe", $"/Run /TN \"{TaskName}\"");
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

        await ProcessRunner.TryRunAsync("schtasks.exe", $"/End /TN \"{TaskName}\"");
        await ProcessRunner.TryRunAsync("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F");
        WaitForProtectionToExit();
        await ResetLoopbackDnsAsync();
        await RemoveLocalDnsFirewallAsync();
        await RemoveBrowserPoliciesAsync();
        await Console.Out.WriteLineAsync("Startup task removed.");
        return 0;
    }

    // The protection still running would put the browser policies back right after the
    // cleanup, so its process must have ended first.
    private static void WaitForProtectionToExit()
    {
        var name = Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? "ParentalControl";
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                if (process.Id == Environment.ProcessId)
                {
                    continue;
                }

                try
                {
                    process.WaitForExit(TimeSpan.FromSeconds(30));
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    // Already gone, or not ours to wait for.
                }
            }
        }
    }

    // The policies live in the profiles of the filtered accounts: the profile of a signed-in
    // account is changed directly, the others are loaded for the time of the cleanup.
    private static async Task RemoveBrowserPoliciesAsync()
    {
        var stateFile = new BrowserPolicyStateFile(Path.Combine(
            InstallationPaths.ProtectedDirectory,
            BrowserPolicyStateFile.FileName));
        if (!File.Exists(stateFile.Path))
        {
            return;
        }

        var manager = new BrowserPolicyManager(
            RegistryUserProfiles.ForThisComputer(),
            stateFile,
            NullLogger<BrowserPolicyManager>.Instance);
        var cleanup = manager.RemoveAll(OpenProfileForCleanup);
        await Console.Out.WriteLineAsync($"Browser policies removed for {cleanup.Cleaned} accounts.");
        if (cleanup.Failed.Count > 0)
        {
            await Console.Error.WriteLineAsync(
                "Could not remove the browser policies of these accounts, which an administrator can " +
                $@"delete from HKEY_USERS\<SID>\Software\Policies: {string.Join(", ", cleanup.Failed)}.");
        }
    }

    private static IUserProfileRegistry? OpenProfileForCleanup(string sid)
    {
        if (RegistryUserProfiles.ForThisComputer().Open(sid) is { } signedIn)
        {
            return signedIn;
        }

        using var profileList = Registry.LocalMachine.OpenSubKey(
            $@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{sid}");
        if (profileList?.GetValue("ProfileImagePath") is not string profilePath)
        {
            return null;
        }

        var hive = Path.Combine(Environment.ExpandEnvironmentVariables(profilePath), "NTUSER.DAT");
        if (!File.Exists(hive))
        {
            return null;
        }

        // Loading another account's profile requires the backup and restore privileges, which an
        // elevated administrator holds but has to turn on.
        ProcessPrivileges.TryEnable(ProcessPrivileges.Backup, ProcessPrivileges.Restore);
        var mountName = "ParentalControl-" + sid;
        var loaded = RegLoadKey(HkeyUsers, mountName, hive);
        if (loaded != 0)
        {
            throw new Win32Exception(loaded);
        }

        return new RegistryUserProfile(
            Registry.Users,
            mountName,
            sid,
            BrowserPolicies.CreateKeySecurity(sid),
            privileged: true,
            () => RegUnLoadKey(HkeyUsers, mountName));
    }

    private static TrackingOptions LoadTrackingOptions(string executable)
    {
        return AppConfiguration.LoadOptions(
            Path.GetDirectoryName(executable) ?? AppContext.BaseDirectory).Tracking;
    }

    private static async Task ConfigureLocalDnsFirewallAsync(TrackingOptions tracking)
    {
        await RemoveLocalDnsFirewallAsync();
        foreach (var rule in BuildDnsFirewallRules(tracking))
        {
            await ProcessRunner.RunAsync("netsh.exe",
                BuildDnsFirewallRuleArguments(
                    rule.Name,
                    rule.Direction,
                    rule.Protocol,
                    rule.Endpoints));
        }
    }

    private static async Task RemoveLocalDnsFirewallAsync()
    {
        foreach (var name in DnsFirewallRuleNames)
        {
            await ProcessRunner.TryRunAsync("netsh.exe",
                $"advfirewall firewall delete rule name=\"{name}\"");
        }
    }

    public static IReadOnlyList<DnsFirewallRule> BuildDnsFirewallRules(
        TrackingOptions tracking)
    {
        var local = $"localip=127.0.0.1 localport={tracking.DnsPort} remoteip=127.0.0.1";
        var rules = new List<DnsFirewallRule>
        {
            new(DnsFirewallRuleNames[0], "in", "UDP", local),
            new(DnsFirewallRuleNames[1], "in", "TCP", local)
        };

        if (DnsEndpointParser.TryParse(tracking.UpstreamDns, out var upstream))
        {
            var remote = $"remoteip={upstream.Address} remoteport={upstream.Port}";
            rules.Add(new(DnsFirewallRuleNames[2], "out", "UDP", remote));
            rules.Add(new(DnsFirewallRuleNames[3], "out", "TCP", remote));
        }
        return rules;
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
        var destinationDirectory = InstallationPaths.ProtectedDirectory;
        Directory.CreateDirectory(destinationDirectory);

        await Task.Run(() => CopyApplicationFiles(sourceDirectory, destinationDirectory));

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
            InstallationPaths.SettingsFileName);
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

    // An existing settings file is never replaced: once installed it is the configuration
    // edited from the UI, so reinstalling or updating must not restore the copy shipped next
    // to the executable, which only seeds the first installation. Files produced at runtime
    // next to the settings (service status, settings backups) are never deployed.
    public static void CopyApplicationFiles(
        string sourceDirectory,
        string destinationDirectory)
    {
        var destinationRoot = Path.GetFullPath(destinationDirectory);
        var installedSettings = Path.Combine(
            destinationRoot,
            InstallationPaths.SettingsFileName);
        foreach (var sourceFile in Directory.GetFiles(
                     sourceDirectory,
                     "*",
                     SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(sourceDirectory, sourceFile);
            var destinationFile = Path.Combine(destinationRoot, relativePath);
            if (IsRuntimeFile(relativePath) ||
                (string.Equals(destinationFile, installedSettings, StringComparison.OrdinalIgnoreCase) &&
                 File.Exists(destinationFile)))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationFile)!);
            File.Copy(sourceFile, destinationFile, overwrite: true);
        }
    }

    public static bool IsRuntimeFile(string relativePath)
    {
        if (!string.IsNullOrEmpty(Path.GetDirectoryName(relativePath)))
        {
            return false;
        }

        var name = Path.GetFileName(relativePath);
        return name.StartsWith(InstallationPaths.StatusFileName, StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith(BrowserPolicyStateFile.FileName, StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith(InstallationPaths.SettingsFileName + ".", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity)
            .IsInRole(WindowsBuiltInRole.Administrator);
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

    private static readonly IntPtr HkeyUsers = new(unchecked((int)0x80000003));

    [DllImport("advapi32.dll", EntryPoint = "RegLoadKeyW", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int RegLoadKey(IntPtr key, string subKey, string file);

    [DllImport("advapi32.dll", EntryPoint = "RegUnLoadKeyW", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int RegUnLoadKey(IntPtr key, string subKey);
}
