using System.Runtime.Versioning;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Management;
using ParentalControl.Platform;

namespace ParentalControl.MacOS;

// The commands of the CLI that change the computer on macOS, with the real system tools.
[SupportedOSPlatform("macos")]
public static class MacRegistration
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

    // Runs a change of the database with the protection stopped, as on Linux.
    public static async Task<int> WhileStoppedAsync(Func<Task<int>> operation)
    {
        if (!Environment.IsPrivilegedProcess)
        {
            return await operation();
        }

        var daemon = new LaunchdServiceRegistrar(SystemCommandRunner.Instance);
        var stopped = await daemon.StopIfLoadedAsync();
        try
        {
            return await operation();
        }
        finally
        {
            if (stopped)
            {
                await daemon.StartAsync();
            }
        }
    }

    private static UnixInstaller CreateInstaller()
    {
        var layout = InstallationLayout.MacOS;
        var daemon = new LaunchdServiceRegistrar(SystemCommandRunner.Instance);
        var policies = new MacBrowserPolicies(
            SystemCommandRunner.Instance,
            layout.StateDirectory,
            MacBrowserPolicies.ApplicationsDirectory,
            NullLogger<MacBrowserPolicies>.Instance);
        return new UnixInstaller
        {
            Layout = layout,
            Registrar = daemon,
            Redirect = new NetworkSetupDnsRedirect(SystemCommandRunner.Instance, layout.StateDirectory),
            Probe = new DnsProbe(TimeSpan.FromSeconds(2)),
            ServiceDescription = "launchd daemon",
            LogCommand = $"tail -n 50 {daemon.LogPath} {daemon.OutputPath}",
            OpenDefaultSettings = () => typeof(MacRegistration).Assembly
                .GetManifestResourceStream("ParentalControl.appsettings.json"),
            // The history and the lists live in subfolders, private to root and the admin group.
            SecureProgramFolder = ProgramFolder.SecureFiles,
            RemoveBrowserPolicies = () => policies.RemoveAllAsync(),
            RemoveHostsEntries = () => HostsBlocker.RemoveAsync(),
            AfterInstall = output => policies.WriteInstallNoteAsync(output),
            AfterRemoval = output => policies.WriteRemovalNoteAsync(output)
        };
    }
}
