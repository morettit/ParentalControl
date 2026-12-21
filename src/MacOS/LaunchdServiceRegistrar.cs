using System.Security;
using ParentalControl.Management;
using ParentalControl.Platform;

namespace ParentalControl.MacOS;

// The protection of macOS is a launchd daemon of the system domain, which starts with the computer
// and again when it stops (M16). The daemon writes its own log, service.log, and rotates it
// (RotatingFileLoggerProvider): launchd keeps the file it opened for the output of the daemon, so
// output.log only receives what the runtime writes before the log starts, such as a crash at
// startup. Each start opens it again, so newsyslog can rotate it.
public sealed class LaunchdServiceRegistrar(
    ICommandRunner commands,
    string daemonDirectory = LaunchdServiceRegistrar.DaemonDirectory,
    string logDirectory = LaunchdServiceRegistrar.LogDirectory,
    string newsyslogDirectory = LaunchdServiceRegistrar.NewsyslogDirectory) : IServiceRegistrar
{
    public const string Label = "io.github.morettit.parentalcontrol";
    public const string Launchctl = "/bin/launchctl";
    public const string DaemonDirectory = "/Library/LaunchDaemons";
    public const string LogDirectory = "/Library/Logs/ParentalControl";
    public const string LogFileName = "service.log";
    public const string OutputFileName = "output.log";
    public const string NewsyslogDirectory = "/etc/newsyslog.d";

    // Set by the plist: the protection runs as the daemon (ProtectionPlatform).
    public const string ServiceVariable = "PARENTALCONTROL_SERVICE";
    public const string ServiceVariableValue = "launchd";

    private const UnixFileMode Readable =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    // launchd needs a moment after an unload before it loads the same daemon again.
    private const int BootstrapAttempts = 5;

    public string PlistPath => Path.Combine(daemonDirectory, Label + ".plist");

    public string LogPath => Path.Combine(logDirectory, LogFileName);

    public string OutputPath => Path.Combine(logDirectory, OutputFileName);

    public string NewsyslogPath => Path.Combine(newsyslogDirectory, "parentalcontrol.conf");

    public TimeSpan BootstrapRetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    private static string Target => "system/" + Label;

    public static bool IsRunningAsDaemon()
    {
        return Environment.GetEnvironmentVariable(ServiceVariable) == ServiceVariableValue;
    }

    // The history and the lists are readable by root and the group of their folder only: Umask 23
    // is 027, the decimal value that a property list holds.
    public static string BuildPlist(string executable, string outputPath)
    {
        var directory = executable[..executable.LastIndexOf('/')];
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
                <key>Label</key>
                <string>{Label}</string>
                <key>ProgramArguments</key>
                <array>
                    <string>{SecurityElement.Escape(executable)}</string>
                    <string>--run</string>
                </array>
                <key>WorkingDirectory</key>
                <string>{SecurityElement.Escape(directory)}</string>
                <key>EnvironmentVariables</key>
                <dict>
                    <key>{ServiceVariable}</key>
                    <string>{ServiceVariableValue}</string>
                </dict>
                <key>RunAtLoad</key>
                <true/>
                <key>KeepAlive</key>
                <true/>
                <key>ThrottleInterval</key>
                <integer>5</integer>
                <key>Umask</key>
                <integer>23</integer>
                <key>StandardOutPath</key>
                <string>{SecurityElement.Escape(outputPath)}</string>
                <key>StandardErrorPath</key>
                <string>{SecurityElement.Escape(outputPath)}</string>
            </dict>
            </plist>

            """.ReplaceLineEndings("\n");
    }

    // newsyslog keeps five archives of 1 MB of the output, compressed with bzip2, readable by the
    // administrators like the log.
    public static string BuildNewsyslog(string outputPath)
    {
        return $"""
            # logfilename                          [owner:group]  mode count size(KB) when flags
            {outputPath}  root:admin     640  5     1024     *    J

            """.ReplaceLineEndings("\n");
    }

    public Task<ProtectionInstallation> GetInstallationAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(File.Exists(PlistPath) ? ProtectionInstallation.Service : ProtectionInstallation.None);
    }

    public async Task RegisterAsync(string executable, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(daemonDirectory);
        await WriteReadableAsync(PlistPath, BuildPlist(executable, OutputPath), cancellationToken);
        Directory.CreateDirectory(logDirectory);
        Directory.CreateDirectory(newsyslogDirectory);
        await WriteReadableAsync(NewsyslogPath, BuildNewsyslog(OutputPath), cancellationToken);
    }

    // A daemon that is loaded runs the program of its old plist: it is unloaded first, so that
    // the program just deployed starts with the new one.
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (await IsLoadedAsync(cancellationToken))
        {
            await RunAsync(["bootout", Target], cancellationToken);
        }

        for (var attempt = 1; ; attempt++)
        {
            var result = await commands.RunAsync(Launchctl, ["bootstrap", "system", PlistPath], cancellationToken);
            if (result.ExitCode == 0)
            {
                return;
            }
            if (attempt == BootstrapAttempts)
            {
                throw new InvalidOperationException(
                    $"launchctl bootstrap system {PlistPath} exited with code {result.ExitCode}: {result.StandardError.Trim()}");
            }
            await Task.Delay(BootstrapRetryDelay, cancellationToken);
        }
    }

    // Unloading a daemon that is not loaded fails: there is nothing to stop then.
    public async Task UninstallAsync(CancellationToken cancellationToken = default)
    {
        await commands.RunAsync(Launchctl, ["bootout", Target], cancellationToken);
        foreach (var file in new[] { PlistPath, NewsyslogPath })
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }

    public async Task<bool> IsLoadedAsync(CancellationToken cancellationToken = default)
    {
        return (await commands.RunAsync(Launchctl, ["print", Target], cancellationToken)).ExitCode == 0;
    }

    // Stops the protection for a change that needs it stopped; true when it was running.
    public async Task<bool> StopIfLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (!await IsLoadedAsync(cancellationToken))
        {
            return false;
        }
        await RunAsync(["bootout", Target], cancellationToken);
        return true;
    }

    private async Task RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var result = await commands.RunAsync(Launchctl, arguments, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"launchctl {string.Join(' ', arguments)} exited with code {result.ExitCode}: {result.StandardError.Trim()}");
        }
    }

    private static async Task WriteReadableAsync(string path, string content, CancellationToken cancellationToken)
    {
        await File.WriteAllTextAsync(path, content, cancellationToken);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, Readable);
        }
    }
}
