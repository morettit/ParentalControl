using System.Runtime.Versioning;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Application;
using ParentalControl.Management;
using ParentalControl.Platform;

namespace ParentalControl.Linux;

// The commands of the CLI that change the computer on Linux, with the real system tools.
[SupportedOSPlatform("linux")]
public static class LinuxRegistration
{
    public static async Task<int> InstallServiceAsync()
    {
        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine executable path.");
        // `dotnet ParentalControl.dll` would install the dotnet host instead of the protection.
        if (Path.GetFileNameWithoutExtension(executable) == "dotnet")
        {
            await Console.Error.WriteLineAsync("Install from the ParentalControl executable of a release.");
            return UnixInstaller.FailureExitCode;
        }
        return await CreateInstaller().InstallAsync(executable, Environment.IsPrivilegedProcess);
    }

    public static Task<int> UninstallServiceAsync()
    {
        return CreateInstaller().UninstallAsync(Environment.IsPrivilegedProcess);
    }

    // Runs a change of the database with the protection stopped: on Linux a running protection
    // does not lock its database as on Windows, so a repair would race with it.
    public static async Task<int> WhileStoppedAsync(Func<Task<int>> operation)
    {
        if (!Environment.IsPrivilegedProcess)
        {
            return await operation();
        }

        var unit = new SystemdServiceRegistrar(SystemCommandRunner.Instance);
        var stopped = await unit.StopIfActiveAsync();
        try
        {
            return await operation();
        }
        finally
        {
            if (stopped)
            {
                await unit.StartAsync();
            }
        }
    }

    private static UnixInstaller CreateInstaller()
    {
        var layout = InstallationLayout.Linux;
        return new UnixInstaller
        {
            Layout = layout,
            Registrar = new SystemdServiceRegistrar(SystemCommandRunner.Instance),
            Redirect = new NftablesDnsRedirect(SystemCommandRunner.Instance, layout.StateDirectory),
            Probe = new DnsProbe(TimeSpan.FromSeconds(2)),
            ServiceDescription = "systemd service",
            LogCommand = "journalctl -u " + SystemdServiceRegistrar.UnitName,
            OpenDefaultSettings = () => typeof(LinuxRegistration).Assembly
                .GetManifestResourceStream("ParentalControl.appsettings.json"),
            RemoveBrowserPolicies = () => Task.FromResult(new LinuxBrowserPolicies(
                "/",
                Path.Combine(layout.StateDirectory, BrowserPolicyStateFile.FileName),
                NullLogger<LinuxBrowserPolicies>.Instance).RemoveAll()),
            RemoveHostsEntries = () => HostsBlocker.RemoveAsync(),
            ShareHistory = tracking => new HistoryAccess(SystemCommandRunner.Instance, layout.StateDirectory)
                .ShareAsync(tracking)
        };
    }
}
