using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;

namespace ParentalControl.Windows;

[SupportedOSPlatform("windows")]
public static class WindowsRegistration
{
    public const string ServiceName = InstallationPaths.ServiceName;
    private const string TaskName = InstallationPaths.TaskName;

    public static IReadOnlyList<string> DnsFirewallRuleNames { get; } =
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

    public static Task<int> InstallServiceAsync()
    {
        return InstallAsync(new WindowsServiceRegistrar(), "Windows service installed and started.");
    }

    public static Task<int> UninstallServiceAsync()
    {
        return UninstallAsync(new WindowsServiceRegistrar(), "Windows service removed.");
    }

    public static Task<int> InstallTaskAsync()
    {
        return InstallAsync(new WindowsStartupTaskRegistrar(), "Startup task installed.");
    }

    public static Task<int> UninstallTaskAsync()
    {
        return UninstallAsync(new WindowsStartupTaskRegistrar(), "Startup task removed.");
    }

    // The application goes to the protected directory, the protection is registered, the adapters
    // are sent to the filter, and only then the protection starts and is checked.
    private static async Task<int> InstallAsync(IServiceRegistrar registrar, string done)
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
        await registrar.RegisterAsync(executable);
        await new WindowsDnsRedirect().ApplyAsync(LoadTrackingOptions(executable));
        await registrar.StartAsync();
        await VerifyDnsProxyAsync();
        await Console.Out.WriteLineAsync(done);
        return 0;
    }

    private static async Task<int> UninstallAsync(IServiceRegistrar registrar, string done)
    {
        if (!IsAdministrator())
        {
            await Console.Error.WriteLineAsync(
                "Run this command in an elevated terminal.");
            return 5;
        }

        await registrar.UninstallAsync();
        WaitForProtectionToExit();
        await new WindowsDnsRedirect().RemoveAsync();
        await RemoveBrowserPoliciesAsync();
        await Console.Out.WriteLineAsync(done);
        return 0;
    }

    // The protection still running would put the browser policies back right after the
    // cleanup, so its process must have ended first. It runs as ParentalControl.exe, the name
    // the release executables are installed under, or under the name of this executable.
    private static void WaitForProtectionToExit()
    {
        var names = new[]
            {
                Path.GetFileNameWithoutExtension(TaskSchedulerService.CliExecutableName),
                Path.GetFileNameWithoutExtension(Environment.ProcessPath)
            }
            .Where(name => !string.IsNullOrEmpty(name))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var process in names.SelectMany(Process.GetProcessesByName))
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

    private static async Task VerifyDnsProxyAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(2));
        await ProcessRunner.RunAsync(
            "powershell.exe",
            WindowsCommandLine.PowerShellArguments(BuildVerifyDnsProxyScript()));
    }

    public static async Task<string> DeployToProtectedDirectoryAsync(
        string executablePath)
    {
        var destinationDirectory = InstallationPaths.ProtectedDirectory;
        Directory.CreateDirectory(destinationDirectory);

        var protectedExecutable = await Task.Run(() =>
            ApplicationFiles.Deploy(executablePath, destinationDirectory));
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
