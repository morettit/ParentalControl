using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ParentalControl.Application;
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
        else if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            // The users at the computer cannot be read here yet: every block applies to everyone.
            services.AddSingleton<IUserSessionSource, NoUserSessions>();
            if (OperatingSystem.IsLinux())
            {
                services.AddSystemd();
            }
        }
        else
        {
            throw new PlatformNotSupportedException("ParentalControl runs on Windows, Linux and macOS.");
        }
        return services;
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