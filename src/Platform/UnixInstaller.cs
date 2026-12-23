using System.Net;
using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Management;

namespace ParentalControl.Platform;

// --install-service and --uninstall-service on Linux and macOS. Installing copies the program and
// its settings to their folders, puts the parentalcontrol command on the path, registers the
// service, sends the DNS of the computer to the filter and starts the protection, then checks that
// the filter answers. Removing takes every change back: the service, the redirect of the DNS, the
// browser policies and the entries of /etc/hosts. The program stays, as on Windows.
public sealed class UnixInstaller
{
    public const int FailureExitCode = 1;
    public const int AdministratorRequiredExitCode = 5;

    public required InstallationLayout Layout { get; init; }

    public required IServiceRegistrar Registrar { get; init; }

    public required ISystemDnsRedirect Redirect { get; init; }

    public required IDnsProbe Probe { get; init; }

    // What the messages call the service, such as "systemd service" or "launchd daemon".
    public required string ServiceDescription { get; init; }

    // The command that shows the log of the service, for a protection that does not answer.
    public required string LogCommand { get; init; }

    // The settings built into the program, for a source folder without its own.
    public required Func<Stream?> OpenDefaultSettings { get; init; }

    // Copies the program to its folder and the settings to theirs; returns the installed program.
    public Func<string, string, string?, string> Deploy { get; init; } = ApplicationFiles.Deploy;

    public Action<string, string> SecureProgramFolder { get; init; } = ProgramFolder.Secure;

    // Puts the command of the help, parentalcontrol, on the path of the installed program.
    public Action<string> LinkCommand { get; init; } = installed => CommandLink.Create(installed);

    public Func<Task<BrowserPolicyCleanup>> RemoveBrowserPolicies { get; init; } =
        () => Task.FromResult(new BrowserPolicyCleanup(0, []));

    public Func<Task> RemoveHostsEntries { get; init; } = () => Task.CompletedTask;

    // Lets the administrators read the history from the interface (I25): on Linux its folders
    // take their group; on macOS they inherit the group admin of their parent folder.
    public Func<TrackingOptions, Task> ShareHistory { get; init; } = _ => Task.CompletedTask;

    // Anything left for the parents to do after the installation, such as a profile that only
    // System Settings can install on macOS.
    public Func<TextWriter, Task> AfterInstall { get; init; } = _ => Task.CompletedTask;

    // Anything left for the parents to do after the removal, such as a profile that only System
    // Settings can remove on macOS.
    public Func<TextWriter, Task> AfterRemoval { get; init; } = _ => Task.CompletedTask;

    public TextWriter Output { get; init; } = Console.Out;

    public TextWriter Errors { get; init; } = Console.Error;

    // The service needs a few seconds to start .NET and open the filter.
    public TimeSpan ProbeTimeout { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan ProbeInterval { get; init; } = TimeSpan.FromSeconds(1);

    public Func<TimeSpan, Task> Delay { get; init; } = delay => Task.Delay(delay);

    public string SettingsPath => Path.Combine(Layout.SettingsDirectory, InstallationPaths.SettingsFileName);

    public async Task<int> InstallAsync(string executable, bool privileged)
    {
        if (!privileged)
        {
            return await RefuseAsync();
        }

        try
        {
            return await InstallCoreAsync(executable);
        }
        catch (Exception exception) when (IsSystemFailure(exception))
        {
            await Errors.WriteLineAsync(
                $"The installation did not complete: {exception.Message} " +
                "Run --uninstall-service to take back what it changed.");
            return FailureExitCode;
        }
    }

    public async Task<int> UninstallAsync(bool privileged)
    {
        if (!privileged)
        {
            return await RefuseAsync();
        }

        try
        {
            return await UninstallCoreAsync();
        }
        catch (Exception exception) when (IsSystemFailure(exception))
        {
            await Errors.WriteLineAsync($"The removal did not complete: {exception.Message}");
            return FailureExitCode;
        }
    }

    private async Task<int> InstallCoreAsync(string executable)
    {
        var hadSettings = File.Exists(SettingsPath);
        var installed = Deploy(executable, Layout.ApplicationDirectory, Layout.SettingsDirectory);
        SecureProgramFolder(Layout.ApplicationDirectory, installed);
        LinkCommand(installed);
        if (!hadSettings)
        {
            await CreateSettingsAsync();
        }

        var tracking = AppConfiguration.LoadOptions(Layout.SettingsDirectory).Tracking;
        // Before the service starts, so that the files it creates take the group of the folders.
        await ShareHistory(tracking);
        await Registrar.RegisterAsync(installed);
        await Redirect.ApplyAsync(tracking);
        await Registrar.StartAsync();
        if (!await WaitForFilterAsync(tracking.DnsPort))
        {
            await Errors.WriteLineAsync(
                $"The {ServiceDescription} started, but the DNS filter does not answer on 127.0.0.1:{tracking.DnsPort}. " +
                $"See its log with: {LogCommand}");
            return FailureExitCode;
        }

        await Output.WriteLineAsync($"{ServiceDescription} installed and started.");
        await AfterInstall(Output);
        return 0;
    }

    private async Task<int> UninstallCoreAsync()
    {
        await Registrar.UninstallAsync();
        await Redirect.RemoveAsync();
        var cleanup = await RemoveBrowserPolicies();
        if (cleanup.Failed.Count > 0)
        {
            await Errors.WriteLineAsync(
                $"Could not remove these browser policies, which root can delete: {string.Join(", ", cleanup.Failed)}.");
        }
        await RemoveHostsEntries();
        await Output.WriteLineAsync($"{ServiceDescription} removed.");
        await AfterRemoval(Output);
        return 0;
    }

    // A tool that failed or is missing, a file that could not be written.
    private static bool IsSystemFailure(Exception exception)
    {
        return exception is InvalidOperationException or IOException or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception;
    }

    // The settings that came with the program, or those built into it; readable by everyone,
    // writable by root only.
    private async Task CreateSettingsAsync()
    {
        if (!File.Exists(SettingsPath))
        {
            Directory.CreateDirectory(Layout.SettingsDirectory);
            await using var defaults = OpenDefaultSettings()
                ?? throw new InvalidOperationException("The settings built into the program are missing.");
            await using var settings = File.Create(SettingsPath);
            await defaults.CopyToAsync(settings);
        }
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                SettingsPath,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }

    private async Task<bool> WaitForFilterAsync(int port)
    {
        var endpoint = new IPEndPoint(IPAddress.Loopback, port);
        var waited = TimeSpan.Zero;
        while (!await Probe.IsRespondingAsync(endpoint))
        {
            if (waited >= ProbeTimeout)
            {
                return false;
            }
            await Delay(ProbeInterval);
            waited += ProbeInterval;
        }
        return true;
    }

    private async Task<int> RefuseAsync()
    {
        await Errors.WriteLineAsync("Run this command as root, for example with sudo.");
        return AdministratorRequiredExitCode;
    }
}
