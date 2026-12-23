using ParentalControl.Management;

namespace ParentalControl.UI;

// The protection of Linux and macOS is a service of systemd or launchd. The interface reads
// whether it is installed without any right, and installs or removes it through the CLI next
// to it, which an administrator authorizes.
public sealed class UnixProtectionInstaller(
    IElevatedCli cli,
    ICommandRunner commands,
    bool macOS,
    Func<string, bool>? fileExists = null) : ITaskSchedulerService
{
    // The names of SystemdServiceRegistrar and LaunchdServiceRegistrar, which belong to the CLI.
    public const string SystemdUnit = "parentalcontrol.service";
    public const string Systemctl = "/usr/bin/systemctl";
    public const string LaunchdPlist = "/Library/LaunchDaemons/io.github.morettit.parentalcontrol.plist";

    private readonly Func<string, bool> _fileExists = fileExists ?? File.Exists;

    public async Task<ProtectionInstallation> GetInstallationAsync(CancellationToken cancellationToken = default)
    {
        if (macOS)
        {
            return _fileExists(LaunchdPlist) ? ProtectionInstallation.Service : ProtectionInstallation.None;
        }

        var enabled = await commands.RunAsync(Systemctl, ["is-enabled", "--quiet", SystemdUnit], cancellationToken);
        return enabled.ExitCode == 0 ? ProtectionInstallation.Service : ProtectionInstallation.None;
    }

    public Task InstallAsync(CancellationToken cancellationToken = default)
    {
        return RunCliAsync("--install-service", cancellationToken);
    }

    public Task RemoveAsync(CancellationToken cancellationToken = default)
    {
        return RunCliAsync("--uninstall-service", cancellationToken);
    }

    // The view model then reads the state again: a failure carries what the CLI wrote, and a
    // cancelled authentication is said as such, as for the maintenance of the history.
    private async Task RunCliAsync(string command, CancellationToken cancellationToken)
    {
        var result = await cli.RunAsync([command], cancellationToken)
                     ?? throw new AuthenticationCancelledException();
        if (result.ExitCode != 0)
        {
            throw CliCommandException.From(command, result);
        }
    }
}
