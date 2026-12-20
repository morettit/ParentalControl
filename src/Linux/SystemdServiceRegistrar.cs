using ParentalControl.Management;
using ParentalControl.Platform;

namespace ParentalControl.Linux;

// The protection of Linux is a systemd unit that starts with the computer and starts again when
// it stops. A package brings its own unit in /usr/lib/systemd/system; an installation from the
// archive writes one in /etc/systemd/system for the program it deployed.
public sealed class SystemdServiceRegistrar(
    ICommandRunner commands,
    string localUnitDirectory = SystemdServiceRegistrar.LocalUnitDirectory,
    string packagedUnitDirectory = SystemdServiceRegistrar.PackagedUnitDirectory) : IServiceRegistrar
{
    public const string UnitName = "parentalcontrol.service";
    public const string Systemctl = "/usr/bin/systemctl";
    public const string LocalUnitDirectory = "/etc/systemd/system";
    public const string PackagedUnitDirectory = "/usr/lib/systemd/system";

    public string LocalUnit => Path.Combine(localUnitDirectory, UnitName);

    public string PackagedUnit => Path.Combine(packagedUnitDirectory, UnitName);

    // The unit of packaging/linux/parentalcontrol.service, for the given program, with the line
    // endings of Linux whatever the line endings of this source file.
    public static string BuildUnit(string executable)
    {
        // A path of Linux, also when the tests build the unit on Windows.
        var directory = executable[..executable.LastIndexOf('/')];
        return $"""
            [Unit]
            Description=ParentalControl: DNS filter and category blocks
            Documentation=https://github.com/morettit/ParentalControl
            Wants=network-online.target
            After=network-online.target

            [Service]
            Type=notify
            ExecStart="{executable}" --run
            WorkingDirectory={directory}
            Restart=always
            RestartSec=5
            # The history is readable by root and the group of its folder only.
            UMask=0027
            # /etc stays writable for /etc/hosts and the browser policies; /usr and /boot are read-only.
            ProtectSystem=true
            ProtectHome=yes
            PrivateTmp=yes
            NoNewPrivileges=yes
            ConfigurationDirectory=parentalcontrol
            StateDirectory=parentalcontrol
            CacheDirectory=parentalcontrol
            RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6 AF_NETLINK
            LockPersonality=yes

            [Install]
            WantedBy=multi-user.target

            """.ReplaceLineEndings("\n");
    }

    public async Task<ProtectionInstallation> GetInstallationAsync(CancellationToken cancellationToken = default)
    {
        var enabled = await commands.RunAsync(Systemctl, ["is-enabled", "--quiet", UnitName], cancellationToken);
        return enabled.ExitCode == 0 ? ProtectionInstallation.Service : ProtectionInstallation.None;
    }

    public async Task RegisterAsync(string executable, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(PackagedUnit))
        {
            Directory.CreateDirectory(localUnitDirectory);
            await File.WriteAllTextAsync(LocalUnit, BuildUnit(executable), cancellationToken);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    LocalUnit,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            }
        }
        await RunAsync(["daemon-reload"], cancellationToken);
    }

    // A unit that was running is started again, so that it runs the program just deployed.
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        var wasActive = await IsActiveAsync(cancellationToken);
        await RunAsync(["enable", "--now", UnitName], cancellationToken);
        if (wasActive)
        {
            await RunAsync(["restart", UnitName], cancellationToken);
        }
    }

    // Disabling a unit that does not exist fails: there is nothing to stop then.
    public async Task UninstallAsync(CancellationToken cancellationToken = default)
    {
        await commands.RunAsync(Systemctl, ["disable", "--now", UnitName], cancellationToken);
        if (File.Exists(LocalUnit))
        {
            File.Delete(LocalUnit);
            await RunAsync(["daemon-reload"], cancellationToken);
        }
    }

    public async Task<bool> IsActiveAsync(CancellationToken cancellationToken = default)
    {
        return (await commands.RunAsync(Systemctl, ["is-active", "--quiet", UnitName], cancellationToken)).ExitCode == 0;
    }

    // Stops the protection for a change that needs it stopped; true when it was running.
    public async Task<bool> StopIfActiveAsync(CancellationToken cancellationToken = default)
    {
        if (!await IsActiveAsync(cancellationToken))
        {
            return false;
        }
        await RunAsync(["stop", UnitName], cancellationToken);
        return true;
    }

    private async Task RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var result = await commands.RunAsync(Systemctl, arguments, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"systemctl {string.Join(' ', arguments)} exited with code {result.ExitCode}: {result.StandardError.Trim()}");
        }
    }
}
