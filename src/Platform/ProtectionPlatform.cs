using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Systemd;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Linux;
using ParentalControl.MacOS;
using ParentalControl.Management;
using ParentalControl.Windows;

namespace ParentalControl.Platform;

// The adapters of the operating system the protection runs on. The analyzer accepts each of them
// only inside the check of its operating system.
public static class ProtectionPlatform
{
    // stateDirectory keeps, next to the status, what the protection changed on the computer.
    public static IServiceCollection AddPlatformServices(
        this IServiceCollection services,
        string stateDirectory)
    {
        services.AddSingleton(DnsCacheFlushers.ForCurrentOS());
        if (OperatingSystem.IsWindows())
        {
            AddWindowsServices(services, stateDirectory);
        }
        else if (OperatingSystem.IsLinux())
        {
            AddLinuxServices(services, stateDirectory);
        }
        else if (OperatingSystem.IsMacOS())
        {
            AddMacServices(services, stateDirectory);
        }
        else
        {
            throw new PlatformNotSupportedException("ParentalControl runs on Windows, Linux and macOS.");
        }
        return services;
    }

    [SupportedOSPlatform("linux")]
    private static void AddLinuxServices(IServiceCollection services, string stateDirectory)
    {
        services.AddSingleton<IUserSessionSource>(_ => new LogindUserSessions());
        services.AddSingleton<ISystemDnsRedirect>(new NftablesDnsRedirect(SystemCommandRunner.Instance, stateDirectory));
        // The table and the browser policies go back at every start of the service; a protection
        // started by hand from a terminal leaves the computer alone.
        if (SystemdHelpers.IsSystemdService())
        {
            services.AddHostedService<DnsRedirectWorker>();
            services.AddSingleton<IBrowserPolicyEnforcer>(provider => new LinuxBrowserPolicies(
                "/",
                Path.Combine(stateDirectory, BrowserPolicyStateFile.FileName),
                provider.GetRequiredService<ILogger<LinuxBrowserPolicies>>()));
            services.AddHostedService<BrowserPolicyMonitor>();
        }
        services.AddSystemd();
    }

    [SupportedOSPlatform("macos")]
    private static void AddMacServices(IServiceCollection services, string stateDirectory)
    {
        services.AddSingleton<IUserSessionSource, MacConsoleSessions>();
        services.AddSingleton<ISystemDnsRedirect>(new NetworkSetupDnsRedirect(SystemCommandRunner.Instance, stateDirectory));
        // As on Linux, a protection started by hand from a terminal leaves the computer alone.
        if (!LaunchdServiceRegistrar.IsRunningAsDaemon())
        {
            return;
        }

        // A new network service, such as a USB adapter or the iPhone, starts with the DNS of DHCP.
        services.AddHostedService(provider => new DnsRedirectWorker(
            provider.GetRequiredService<ILogger<DnsRedirectWorker>>(),
            provider.GetRequiredService<IOptionsMonitor<ProtectionOptions>>(),
            provider.GetRequiredService<ISystemDnsRedirect>())
        {
            RecheckInterval = TimeSpan.FromMinutes(1)
        });
        services.AddSingleton<IBrowserPolicyEnforcer>(provider => new MacBrowserPolicies(
            SystemCommandRunner.Instance,
            stateDirectory,
            MacBrowserPolicies.ApplicationsDirectory,
            provider.GetRequiredService<ILogger<MacBrowserPolicies>>()));
        services.AddHostedService<BrowserPolicyMonitor>();
        // launchd keeps the file it opened for the output: the daemon writes and rotates its own
        // log instead of the console's.
        foreach (var console in services
                     .Where(service => service.ServiceType == typeof(ILoggerProvider) &&
                                       service.ImplementationType == typeof(ConsoleLoggerProvider))
                     .ToArray())
        {
            services.Remove(console);
        }
        services.AddSingleton<ILoggerProvider>(new RotatingFileLoggerProvider(
            Path.Combine(LaunchdServiceRegistrar.LogDirectory, LaunchdServiceRegistrar.LogFileName)));
    }

    [SupportedOSPlatform("windows")]
    private static void AddWindowsServices(IServiceCollection services, string stateDirectory)
    {
        services.AddSingleton<IUserSessionSource, WindowsUserSessions>();
        services.AddSingleton<IUserProfiles>(_ => RegistryUserProfiles.ForThisComputer());
        services.AddSingleton<IBrowserPolicyEnforcer>(provider => new BrowserPolicyManager(
            provider.GetRequiredService<IUserProfiles>(),
            new BrowserPolicyStateFile(Path.Combine(stateDirectory, BrowserPolicyStateFile.FileName)),
            provider.GetRequiredService<ILogger<BrowserPolicyManager>>()));
        services.AddHostedService<BrowserPolicyMonitor>();
        services.AddWindowsService(options => options.ServiceName = InstallationPaths.ServiceName);
    }
}